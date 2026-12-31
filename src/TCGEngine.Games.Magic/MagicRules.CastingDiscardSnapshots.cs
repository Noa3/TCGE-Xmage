// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using System.Text.Json;
using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

public sealed partial class MagicRules
{
    private bool TryValidateCastingDiscardSnapshot(MatchSnapshot.SnapshotState state, out string? error)
    {
        if (!TryReadSpellPaymentCounters(state.ModuleCounters, out var spells, out error)) return false;
        foreach (var (question, spell) in spells)
        {
            var source = state.Cards.FirstOrDefault(card => card.Id == spell.Card.Value);
            var definition = source is null ? null : _pool.Find(source.DefinitionId);
            var known = definition is not null && MagicCastingDiscardCosts.Knows(definition.Name);
            if (!known && spell.DiscardCard is null && spell.SecondDiscardCard is null) continue;
            // Escape, jump-start and the other own card costs name their cards in the spell's choices; those cards are checked
            // again as the payment is answered (SpellDiscardPaymentError), so the snapshot only has to hold them.
            if (!known && OwnCardCostSnapshot(state, spell)) continue;
            if (definition is null || !known || source is null || source.Zone != ZoneId.Stack || source.Controller != spell.Payer
                || spell.Origin != ZoneId.Of(ZoneKind.Hand, spell.Payer)
                || _pool.SpellEntryOf(definition.Id) is not ActivatedAbility registered || !MagicCastingDiscardCosts.Supports(definition, registered))
                return InvalidCastingDiscardSnapshot(out error);
            var selected = CastingDiscards(spell);
            if (selected.Count != registered.Costs.OfType<DiscardCost>().Single().Count || selected.Contains(spell.Card)
                || selected.Distinct().Count() != selected.Count) return InvalidCastingDiscardSnapshot(out error);
            var costCards = selected.Select(id => state.Cards.FirstOrDefault(card => card.Id == id.Value)).ToArray();
            var entries = state.Stack.Where(entry => entry.Id == spell.Entry.Value).ToArray();
            var payments = state.PendingPayments.Where(payment => payment.DecisionId == question.Value).ToArray();
            var requests = state.PendingDecisions.Where(request => request.Id == question.Value).ToArray();
            if (!spell.DiscardUnavailable && costCards.Any(card => card is null || card.Zone != ZoneId.Of(ZoneKind.Hand, spell.Payer) || card.Controller != spell.Payer)
                || entries.Length != 1 || payments.Length != 1 || requests.Length != 1
                || entries[0].Kind != StackItemKind.Spell || entries[0].Countered || entries[0].SourceCard != spell.Card.Value || entries[0].Controller != spell.Payer
                || payments[0].Player != spell.Payer.Value || payments[0].Amount != spell.Cost.TotalRequired || payments[0].ResolutionId != entries[0].Ability
                || requests[0].Player != spell.Payer || requests[0].Kind != DecisionKind.PayMana.ToString())
                return InvalidCastingDiscardSnapshot(out error);
            try
            {
                var resolution = ResolutionSerializer.DeserializeResolution(entries[0].ResolutionJson, JsonSerializerOptions.Default);
                if (resolution is null || resolution.Id.Value != entries[0].Ability || resolution.Source != spell.Card || resolution.Controller != spell.Payer
                    || resolution.Targets is not { Count: 0 } || resolution.StackTargets is not { Count: 0 } || resolution.PlayerTargets is not { Count: 0 }
                    || resolution.ChosenModes is not { Count: 0 }
                    || ParseCardAbility(entries[0].AbilityJson) is not ActivatedAbility saved || !MagicCastingDiscardCosts.Supports(definition, saved))
                    return InvalidCastingDiscardSnapshot(out error);
            }
            catch (JsonException) { return InvalidCastingDiscardSnapshot(out error); }
        }
        // A deleted complete ledger must not turn a still-unpaid cost into a free or stranded cast.
        foreach (var payment in state.PendingPayments)
        {
            var entry = state.Stack.FirstOrDefault(item => item.Ability == payment.ResolutionId);
            var source = entry is null ? null : state.Cards.FirstOrDefault(card => card.Id == entry.SourceCard);
            var definition = source is null ? null : _pool.Find(source.DefinitionId);
            if (definition is not null && MagicCastingDiscardCosts.Knows(definition.Name)
                && (!spells.TryGetValue(new DecisionId(payment.DecisionId), out var spell) || spell.DiscardCard is null))
                return InvalidCastingDiscardSnapshot(out error);
        }
        error = null; return true;
    }
    private static bool OwnCardCostSnapshot(MatchSnapshot.SnapshotState state, UnpaidSpellCost spell)
    {
        if (state.Stack.FirstOrDefault(entry => entry.Id == spell.Entry.Value) is not { } entry || entry.SourceCard != spell.Card.Value)
            return false;
        try
        {
            return ResolutionSerializer.DeserializeResolution(entry.ResolutionJson, JsonSerializerOptions.Default) is { } resolution
                && resolution.Source == spell.Card && IsOwnCardCostChoice(resolution.ChosenModes);
        }
        catch (JsonException) { return false; }
    }

    private static bool InvalidCastingDiscardSnapshot(out string? error)
    {
        error = "The snapshot contains an invalid additional casting discard cost."; return false;
    }
}
