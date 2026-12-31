// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using System.Text.Json;
using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

public sealed partial class MagicRules
{
    internal static long? StackSpellManaValue(MatchState state, StackEntry entry)
    {
        if (entry.Kind != StackItemKind.Spell || entry.Countered) return null;
        if (IsCopiedChannel(entry)) return 2; // A spell copy retains Channel's {G}{G} mana cost.
        if (state.Cards.TryGet(entry.SourceCard) is not { Zone.Kind: ZoneKind.Stack } card) return null;
        if (card.IsFaceDown) return 0;
        if (CurrentSplitFace(state, card.Id) is { } face) return MagicPermanentManaValue.OfPrinted(face.PrintedManaCost);

        var definition = state.Cards.GetDefinition(card.Id);
        var baseValue = MagicPermanentManaValue.OfDefinition(definition);
        if (!RequiresX(definition)) return baseValue;
        // CR 202.3e: use announced X for each symbol, not the amount actually paid after cost changes.
        return XValue.TryRead(entry.Resolution.ChosenModes, out var x)
            ? baseValue + (long)x * VariableEntryCreatureRecipe.XSymbols(definition) : null;
    }

    private static bool SpellBlastTargetMatches(MatchState state, IReadOnlyList<StackItemId>? targets, IReadOnlyList<string>? modes) =>
        targets is [var target] && XValue.TryRead(modes, out var x)
        && state.Stack.FirstOrDefault(entry => entry.Id == target) is { } spell && StackSpellManaValue(state, spell) == x;

    private IEnumerable<LegalAction> SpellBlastOffers(MatchState state, PlayerId player, CardInstanceId source)
    {
        foreach (var target in state.Stack)
        {
            if (StackSpellManaValue(state, target) is not { } x || x is < 0 or > int.MaxValue)
                continue;
            // The chosen spell fixes the only legal X. Do not enumerate the player's entire mana pool.
            var play = new PlayCardAction { Card = source, Player = player, StackTargets = [target.Id], ChosenModes = [XValue.Choice((int)x)] };
            if (Validate(state, play).Accepted)
                yield return new LegalAction(play, FormattableString.Invariant($"Spell Blast (X = {x})"), SpellBlastRecipe.Name);
        }
    }

    private const string SpellBlastSnapshotPrefix = "magic.spell-blast:";
    private static string SpellBlastKey(long stack, string field) => FormattableString.Invariant($"{SpellBlastSnapshotPrefix}{stack}:{field}");

    private void CaptureSpellBlastSnapshots(MatchState state, IDictionary<string, long> counters)
    {
        foreach (var entry in state.Stack)
        {
            var resolution = entry.Resolution;
            if (!SpellBlastRecipe.IsProgram(resolution.Ability) || resolution.StackTargets is not [var target]
                || !XValue.TryRead(resolution.ChosenModes, out var x)) continue;
            counters[SpellBlastKey(entry.Id.Value, "x")] = x;
            counters[SpellBlastKey(entry.Id.Value, "target")] = target.Value;
            CaptureFixedSpellPayment(entry, counters, SpellBlastKey(entry.Id.Value, "payment"));
            counters[SpellBlastKey(entry.Id.Value, "generic")] = _unpaidSpells.Values
                .Where(payment => payment.Entry == entry.Id).Select(payment => payment.Cost.Value).DefaultIfEmpty(-1).Single();
        }
    }

    private bool TryValidateSpellBlastSnapshots(MatchSnapshot.SnapshotState state, out string? error)
    {
        error = "The Magic snapshot contains an invalid Spell Blast announcement or payment.";
        var keys = state.ModuleCounters.Keys.Where(key => key.StartsWith(SpellBlastSnapshotPrefix, StringComparison.Ordinal)).ToHashSet(StringComparer.Ordinal);
        var physical = state.Cards.Where(card => card.Zone.Kind == ZoneKind.Stack && _pool.Find(card.DefinitionId) is { } def
            && SpellBlastRecipe.Matches(def)).Select(card => card.Id).ToHashSet();
        try
        {
            foreach (var saved in state.Stack)
            {
                var program = ParseCardAbility(saved.AbilityJson);
                if (!SpellBlastRecipe.IsProgram(program) && !physical.Contains(saved.SourceCard)) continue;
                string Key(string field) => SpellBlastKey(saved.Id, field);
                bool Matches(string field, long value) => keys.Remove(Key(field)) && state.ModuleCounters[Key(field)] == value;
                var generic = state.ModuleCounters.GetValueOrDefault(Key("generic"), -2);
                if (saved.Kind != StackItemKind.Spell || saved.Id <= 0 || saved.Id >= state.ModuleCounters.GetValueOrDefault(StackCounter)
                    || saved.Ability <= 0 || saved.Ability >= state.ModuleCounters.GetValueOrDefault(AbilityCounter)
                    || state.Stack.Count(entry => entry.Id == saved.Id || entry.Ability == saved.Ability || entry.SourceCard == saved.SourceCard) != 1
                    || state.Cards.Where(card => card.Id == saved.SourceCard).ToArray() is not [{ IsFaceDown: false, IsToken: false } card]
                    || card.Controller != saved.Controller || !SavedPhysicalSpellPlacementMatches(state, card)
                    || _pool.Find(card.DefinitionId) is not { } definition || !SpellBlastRecipe.Accept(_pool, definition)
                    || !ReferenceEquals(program, _pool.SpellEntryOf(definition.Id))
                    || ResolutionSerializer.DeserializeResolution(saved.ResolutionJson, JsonSerializerOptions.Default) is not
                        { Targets.Count: 0, PlayerTargets.Count: 0, StackTargets: [{ Value: > 0 } target], SuspendedDecisionId: null,
                            EventController: null, TriggerObject: null } plain
                    || plain.Id.Value != saved.Ability || plain.Source.Value != saved.SourceCard || plain.Controller != saved.Controller
                    || target.Value == saved.Id || target.Value >= state.ModuleCounters.GetValueOrDefault(StackCounter)
                    || !XValue.TryRead(plain.ChosenModes, out var x) || saved.Description != XValue.StackLabel(definition.Name, x)
                    || !Matches("x", x) || !Matches("target", target.Value) || generic < -1 || generic > x
                    || !keys.Remove(Key("generic")) || !keys.Remove(Key("payment"))
                    || !HasValidFixedSpellPayment(state, saved, definition, Key("payment"), (int)generic)
                    || !physical.Remove(saved.SourceCard)) return false;
            }
        }
        catch (JsonException) { return false; }
        if (keys.Count != 0 || physical.Count != 0) return false;
        error = null;
        return true;
    }
}
