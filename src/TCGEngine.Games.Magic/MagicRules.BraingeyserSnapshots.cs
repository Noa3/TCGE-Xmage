// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using System.Text.Json;
using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

public sealed partial class MagicRules
{
    private const string BraingeyserSnapshotPrefix = "magic.braingeyser:";
    private static string BraingeyserSnapshotKey(long entry, string field) =>
        FormattableString.Invariant($"{BraingeyserSnapshotPrefix}{entry}:{field}");

    private void CaptureBraingeyserSnapshots(MatchState state, IDictionary<string, long> counters)
    {
        foreach (var entry in state.Stack)
        {
            if (!BraingeyserRecipe.TryGetDrawCount(entry, out var x)) continue;
            var id = entry.Id.Value;
            var spellId = entry.Resolution.Ability.Id;
            // A parked draw can outlive its source card after concession. Preserve Alpha's old wire shape.
            if (spellId != BraingeyserRecipe.AlphaSpellId)
                counters[BraingeyserSnapshotKey(id, "printing:" + spellId)] = 1;
            counters[BraingeyserSnapshotKey(id, "x")] = x;
            counters[BraingeyserSnapshotKey(id, "target")] = entry.Resolution.PlayerTargets[0].Value;
            CaptureFixedSpellPayment(entry, counters, BraingeyserSnapshotKey(id, "payment"));
            counters[BraingeyserSnapshotKey(id, "generic")] = _unpaidSpells.Values
                .Where(payment => payment.Entry == entry.Id).Select(payment => payment.Cost.Value).DefaultIfEmpty(-1).First();
            var suspended = entry.Resolution.SuspendedDecision;
            counters[BraingeyserSnapshotKey(id, "draw")] = suspended?.Value ?? 0;
            if (suspended is { } decision && state.FindPendingDecision(decision) is { } request
                && TryReadCommanderDrawReplacement(entry, request, out _, out _, out _, out var remaining, out _))
                counters[BraingeyserSnapshotKey(id, "remaining")] = remaining;
        }
    }

    private bool TryValidateBraingeyserSnapshots(MatchSnapshot.SnapshotState state, out string? error)
    {
        var keys = state.ModuleCounters.Keys.Where(key => key.StartsWith(BraingeyserSnapshotPrefix, StringComparison.Ordinal))
            .ToHashSet(StringComparer.Ordinal);
        try
        {
            foreach (var saved in state.Stack)
            {
                var ability = ParseCardAbility(saved.AbilityJson);
                var sources = state.Cards.Where(card => card.Id == saved.SourceCard).Take(2).ToArray();
                var id = saved.Id;
                var printing = BraingeyserRecipe.PrintingForSpellId(ability?.Id);
                // A cardless copy (CR 707.10) is not cast or paid; TryValidateCopiedChannelStack checks it.
                if (saved is { Kind: StackItemKind.Spell, SourceCard: 0 } && saved.Description.StartsWith("Copy of ", StringComparison.Ordinal)) continue;
                if (printing is null && sources.All(card => !BraingeyserRecipe.IsKnownPrinting(card.DefinitionId))) continue;
                bool Matches(string field, long value) => keys.Remove(BraingeyserSnapshotKey(id, field))
                    && state.ModuleCounters[BraingeyserSnapshotKey(id, field)] == value;
                var plain = ResolutionSerializer.DeserializeResolution(saved.ResolutionJson, JsonSerializerOptions.Default);
                var genericKey = BraingeyserSnapshotKey(id, "generic");
                var generic = state.ModuleCounters.GetValueOrDefault(genericKey, -2);
                if (saved.Kind != StackItemKind.Spell || saved.Id <= 0 || saved.Ability <= 0 || saved.SourceCard <= 0
                    || state.Stack.Count(entry => entry.Id == saved.Id || entry.Ability == saved.Ability || entry.SourceCard == saved.SourceCard) != 1
                    || printing is null || !BraingeyserRecipe.IsProgram(ability) || _pool.Find(printing) is not { } sourceDefinition
                    || !BraingeyserRecipe.Accept(_pool, sourceDefinition) || !ReferenceEquals(ability, _pool.SpellEntryOf(sourceDefinition.Id))
                    || (printing != BraingeyserRecipe.AlphaPrinting && !Matches("printing:" + ability!.Id, 1))
                    || plain is not { Targets.Count: 0, StackTargets.Count: 0, PlayerTargets: [var target], EventController: null, TriggerObject: null }
                    || plain.Id.Value != saved.Ability || plain.Source.Value != saved.SourceCard || plain.Controller != saved.Controller
                    || !state.Players.Any(player => player.Id == target.Value) || !XValue.TryRead(plain.ChosenModes, out var x)
                    || saved.Description != XValue.StackLabel(sourceDefinition.Name, x)
                    || !Matches("x", x) || !Matches("target", target.Value) || !Matches("draw", plain.SuspendedDecisionId ?? 0)
                    || generic < -1 || generic > x || !keys.Remove(genericKey) || !keys.Remove(BraingeyserSnapshotKey(id, "payment"))
                    || !HasValidFixedSpellPayment(state, saved, sourceDefinition, BraingeyserSnapshotKey(id, "payment"), (int)generic))
                    return InvalidBraingeyserSnapshot(out error);

                var physical = sources is [{ IsToken: false, IsFaceDown: false } card] && card.DefinitionId == sourceDefinition.Id
                    && card.Controller == saved.Controller && SavedPhysicalSpellPlacementMatches(state, card);
                var questionPrefix = FormattableString.Invariant($"{CommanderDrawReplacementPrefix}{saved.Ability}:");
                if (plain.SuspendedDecisionId is not { } question)
                {
                    if (!physical || state.PendingDecisions.Any(request => request.AbilityId?.StartsWith(questionPrefix, StringComparison.Ordinal) == true))
                        return InvalidBraingeyserSnapshot(out error);
                    continue;
                }
                var remainingKey = BraingeyserSnapshotKey(id, "remaining");
                if (generic != -1 || !ReferenceEquals(saved, state.Stack.LastOrDefault()) || saved.Countered
                    || !keys.Remove(remainingKey) || !ValidBoundCommanderDrawSnapshot(state, saved, ability!, plain, target, question,
                        state.ModuleCounters[remainingKey], physical, sources))
                    return InvalidBraingeyserSnapshot(out error);
            }
        }
        catch (JsonException) { return InvalidBraingeyserSnapshot(out error); }
        error = null;
        return keys.Count == 0 || InvalidBraingeyserSnapshot(out error);
    }

    private bool ValidBoundCommanderDrawSnapshot(MatchSnapshot.SnapshotState state, MatchSnapshot.SnapshotStackEntry saved,
        ICardAbility ability, ResolutionSerializer.PlainResolution plain, PlayerId target, long question, long expectedRemaining,
        bool physical, MatchSnapshot.SnapshotCard[] sources)
    {
        var survivors = state.Players.Where(player => !player.HasLost).Select(player => new PlayerId(player.Id)).ToArray();
        if (Commander is null || question <= 0 || question >= state.NextDecisionId || state.PendingPayments.Count != 0
            || state.PendingDecisions is not [var pending] || pending.Id != question || pending.Player != target
            || !survivors.Contains(target) || MatchResolver.Resolve(state.Players.Count, survivors, Seating, Teams).Concluded
            || pending.Kind != nameof(DecisionKind.YesNo) || pending.Prompt != CommanderHandReplacementPrompt
            || pending.MinSelections != 1 || pending.MaxSelections != 1 || pending.RequiresOrdering
            || pending.MoveToZone is not null || pending.TapOnArrival || pending.OptionsJson is null
            || JsonSerializer.Deserialize<DecisionOption[]>(pending.OptionsJson) is not { } options) return false;

        var decision = new DecisionId(question);
        var resolution = new AbilityResolution(plain.Id, ability, plain.Source, plain.Controller, plain.Targets,
            plain.ChosenModes, plain.StackTargets, plain.PlayerTargets);
        resolution.SuspendForDecision(decision);
        var entry = new StackEntry(new StackItemId(saved.Id), plain.Source, plain.Id, saved.Description, saved.Controller, resolution, saved.Kind);
        var request = new DecisionRequest(decision, target, DecisionKind.YesNo, pending.Prompt, options, 1, 1, pending.AbilityId);
        if (!TryReadCommanderDrawReplacement(entry, request, out var top, out var move, out var owner, out var remaining, out _)
            || remaining != expectedRemaining || !options.SequenceEqual(CommanderDrawReplacementOptions(top))
            || !(physical ? sources[0].Owner == owner : sources.Length == 0 && owner == saved.Controller
                && state.Players.Any(player => player.Id == owner.Value && player.HasLost)
                && state.Zones.All(zone => !zone.Order.Contains(saved.SourceCard)))
            || state.ModuleCounters.GetValueOrDefault(CommanderSourceCounterKey(top)) != 1
            || state.ModuleCounters.GetValueOrDefault(CommanderReturnStateKey(top, "move")) != move) return false;

        var library = ZoneId.Of(ZoneKind.Library, target);
        return state.Zones.Where(zone => new ZoneId(zone.Kind, zone.Owner, zone.Slot) == library).Take(2).ToArray() is [var pile]
            && pile.Order.FirstOrDefault() == top.Value && state.Zones.Sum(zone => zone.Order.Count(id => id == top.Value)) == 1
            && state.Cards.Where(card => card.Id == top.Value).Take(2).ToArray() is [{ IsToken: false } commander]
            && commander.Owner == target && commander.Zone == library;
    }

    private static bool InvalidBraingeyserSnapshot(out string? error)
    {
        error = "The Magic snapshot contains an invalid Braingeyser announcement, payment or draw continuation.";
        return false;
    }
}
