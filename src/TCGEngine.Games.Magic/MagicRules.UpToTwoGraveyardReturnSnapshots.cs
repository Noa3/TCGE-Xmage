// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using System.Text.Json;
using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

public sealed partial class MagicRules
{
    private static string UpToTwoGraveyardReturnPaymentKey(long entry) =>
        FormattableString.Invariant($"magic.up-to-two-graveyard-return-payment:{entry}");

    private void CaptureUpToTwoGraveyardReturnPayments(MatchState state, IDictionary<string, long> counters)
    {
        foreach (var entry in state.Stack.Where(entry => UpToTwoGraveyardReturnRecipe.IsProgram(entry.Resolution.Ability)))
            CaptureFixedSpellPayment(entry, counters, UpToTwoGraveyardReturnPaymentKey(entry.Id.Value));
    }

    private bool TryValidateUpToTwoGraveyardReturnSnapshot(MatchSnapshot.SnapshotState state, out string? error)
    {
        error = "The Magic snapshot contains an invalid graveyard return announcement or continuation.";
        var questions = state.PendingDecisions.Where(q => q.AbilityId?.StartsWith(
            CommanderGraveyardReturnReplacementPrefix, StringComparison.Ordinal) == true).ToArray();
        var found = false;
        try
        {
            foreach (var saved in state.Stack)
            {
                var source = state.Cards.FirstOrDefault(card => card.Id == saved.SourceCard);
                var definition = source is null ? null : _pool.Find(source.DefinitionId);
                var ability = ParseCardAbility(saved.AbilityJson);
                if (!UpToTwoGraveyardReturnRecipe.Knows(definition?.Name)
                    && (ability is null || !UpToTwoGraveyardReturnRecipe.IsProgram(ability))) continue;
                if (definition is null || source is not { Zone.Kind: ZoneKind.Stack, IsFaceDown: false }
                    || source.Controller != saved.Controller || saved.Kind != StackItemKind.Spell
                    || !UpToTwoGraveyardReturnRecipe.Accept(_pool, definition)
                    || !ReferenceEquals(_pool.SpellEntryOf(definition.Id), ability)
                    || ability?.Targets is not [GraveyardHandReturnTargets spec]) return false;
                var plain = ResolutionSerializer.DeserializeResolution(saved.ResolutionJson, JsonSerializerOptions.Default);
                if (plain is not { Id.Value: > 0, Source.Value: > 0, ChosenModes.Count: 0 } || plain.Id.Value != saved.Ability
                    || plain.Source.Value != saved.SourceCard || plain.Controller != saved.Controller
                    || !spec.HasTargetShape(plain.Targets, plain.StackTargets, plain.PlayerTargets)
                    || !HasValidFixedSpellPayment(state, saved, definition, UpToTwoGraveyardReturnPaymentKey(saved.Id))
                    || !plain.Targets.All(target => SavedGraveyardTargetOrderMatches(state, target))) return false;
                // Old, illegal target incarnations are valid save data; the locks still need every announced slot.
                for (var slot = 0; slot <= plain.Targets.Count; slot++)
                    if (state.ModuleCounters.ContainsKey(AuraTargetLockKey(plain.Id, slot)) != (slot < plain.Targets.Count))
                        return false;
                if (plain.SuspendedDecisionId is not { } suspended) continue;
                if (Commander is null || found || saved.Countered || !ReferenceEquals(saved, state.Stack.LastOrDefault())
                    || questions is not [var q] || state.PendingDecisions.Count != 1 || q.Id != suspended
                    || q.Player != saved.Controller || q.Prompt != CommanderHandReplacementPrompt || q.Kind != nameof(DecisionKind.YesNo)
                    || q.MinSelections != 1 || q.MaxSelections != 1 || q.RequiresOrdering || q.MoveToZone is not null || q.TapOnArrival
                    || state.PendingPayments.Count != 0
                    || !state.Players.Any(player => player.Id == q.Player.Value && !player.HasLost)) return false;
                var graveyard = ZoneId.Of(ZoneKind.Graveyard, q.Player);
                var ownedCards = state.Cards.Where(card => !card.IsToken && card.Owner == q.Player && card.Zone == graveyard)
                    .ToLookup(card => card.Id);
                CardDefinition? OwnedDefinition(CardInstanceId id) => ownedCards[id.Value].Take(2).ToArray() is [var card]
                    ? _pool.Find(card.DefinitionId) : null;
                var recipients = plain.Targets.Where((id, slot) =>
                    state.ModuleCounters[AuraTargetLockKey(plain.Id, slot)] == state.ModuleCounters.GetValueOrDefault(AuraIncarnationKey(id))
                    && spec.MatchesDefinition(OwnedDefinition(id))).ToArray();
                if (UpToTwoGraveyardReturnRecipe.IncludesSameName(ability))
                {
                    var piles = state.Zones.Where(pile => new ZoneId(pile.Kind, pile.Owner, pile.Slot) == graveyard).ToArray();
                    if (piles is not [var pile]) return false;
                    recipients = SameNameGraveyardReturnGroup(recipients, pile.Order.Select(id => new CardInstanceId(id)),
                        id => OwnedDefinition(id)?.Name).ToArray();
                    if (!recipients.All(id => SavedGraveyardTargetOrderMatches(state, id))) return false;
                }
                var target = recipients.FirstOrDefault(id => state.ModuleCounters.GetValueOrDefault(CommanderSourceCounterKey(id)) == 1);
                if (!target.IsValid || !TryReadCommanderReturnCounters(state.ModuleCounters, out _, out var moves, out _, out _))
                    return false;
                var resolution = new AbilityResolution(plain.Id, ability!, plain.Source, plain.Controller, plain.Targets);
                resolution.SuspendForDecision(new DecisionId(suspended));
                var entry = new StackEntry(new StackItemId(saved.Id), plain.Source, plain.Id, saved.Description, saved.Controller, resolution);
                if (q.AbilityId != CommanderBattlefieldReplacementKey(entry, target, moves.GetValueOrDefault(target), source.Owner)
                    || q.OptionsJson is null || JsonSerializer.Deserialize<DecisionOption[]>(q.OptionsJson) is not { } options
                    || !options.SequenceEqual(CommanderBattlefieldOptions(entry, target))) return false;
                found = true;
            }
        }
        catch (JsonException) { return false; }
        if (!found && questions.Length != 0) return false;
        error = null;
        return true;
    }

    private static bool SavedGraveyardTargetOrderMatches(MatchSnapshot.SnapshotState state, CardInstanceId target)
    {
        var cards = state.Cards.Where(card => card.Id == target.Value).ToArray();
        var positions = state.Zones.SelectMany(zone => zone.Order.Where(id => id == target.Value).Select(_ => zone)).ToArray();
        // If the physical card has left the graveyard (or the game), the original target may still be
        // announced. A graveyard record, however, must match exactly one ordered placement and vice versa.
        return cards is [{ Zone.Kind: ZoneKind.Graveyard } card]
            ? positions is [var pile] && card.Zone == new ZoneId(pile.Kind, pile.Owner, pile.Slot)
            : cards.Length <= 1 && positions.All(pile => pile.Kind != ZoneKind.Graveyard);
    }
}
