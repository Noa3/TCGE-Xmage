// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using System.Text.Json;
using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

public sealed partial class MagicRules
{
    private bool TryValidateCastingSacrificeSnapshot(MatchSnapshot.SnapshotState state, out string? error)
    {
        if (!TryReadSpellPaymentCounters(state.ModuleCounters, out var spells, out error)) return false;
        foreach (var (question, spell) in spells)
        {
            var source = state.Cards.FirstOrDefault(card => card.Id == spell.Card.Value);
            var definition = source is null ? null : _pool.Find(source.DefinitionId);
            var known = definition is not null && MagicCastingSacrificeCosts.Knows(definition);
            if (!known && spell.SacrificeCard is null && spell.SecondSacrificeCard is null) continue;
            if (definition is null || !known || source is null || source.Zone != ZoneId.Stack || source.Controller != spell.Payer
                || spell.Origin != ZoneId.Of(ZoneKind.Hand, spell.Payer)
                || _pool.SpellEntryOf(definition.Id) is not ActivatedAbility registered || !MagicCastingSacrificeCosts.Supports(definition, registered))
                return InvalidCastingSacrificeSnapshot(out error);
            var selected = CastingSacrifices(spell);
            if (selected.Count != registered.Costs.OfType<SacrificeCost>().Single().Count || selected.Contains(spell.Card)
                || selected.Distinct().Count() != selected.Count) return InvalidCastingSacrificeSnapshot(out error);
            if (!spell.SacrificeUnavailable && selected.Any(id => state.Cards.FirstOrDefault(card => card.Id == id.Value) is not { } victim
                || victim.Zone != ZoneId.Battlefield || victim.Controller != spell.Payer
                || !HasSnapshotSacrificeType(definition, victim)))
                return InvalidCastingSacrificeSnapshot(out error);
            var entries = state.Stack.Where(entry => entry.Id == spell.Entry.Value).ToArray();
            var payments = state.PendingPayments.Where(payment => payment.DecisionId == question.Value).ToArray();
            var requests = state.PendingDecisions.Where(request => request.Id == question.Value).ToArray();
            if (entries.Length != 1 || payments.Length != 1 || requests.Length != 1
                || entries[0].Kind != StackItemKind.Spell || entries[0].Countered || entries[0].SourceCard != spell.Card.Value || entries[0].Controller != spell.Payer
                || payments[0].Player != spell.Payer.Value || payments[0].Amount != spell.Cost.TotalRequired || payments[0].ResolutionId != entries[0].Ability
                || requests[0].Player != spell.Payer || requests[0].Kind != DecisionKind.PayMana.ToString()) return InvalidCastingSacrificeSnapshot(out error);
            try
            {
                var resolution = ResolutionSerializer.DeserializeResolution(entries[0].ResolutionJson, JsonSerializerOptions.Default);
                if (resolution is null || resolution.Id.Value != entries[0].Ability || resolution.Source != spell.Card || resolution.Controller != spell.Payer
                    || !SpellRestrictionRecipe.HasPrintedTargets(registered, resolution.Targets, resolution.StackTargets, resolution.PlayerTargets)
                    || resolution.ChosenModes is not { Count: 0 }
                    || ParseCardAbility(entries[0].AbilityJson) is not ActivatedAbility saved || !MagicCastingSacrificeCosts.Supports(definition, saved)) return InvalidCastingSacrificeSnapshot(out error);
            }
            catch (JsonException) { return InvalidCastingSacrificeSnapshot(out error); }
        }
        foreach (var payment in state.PendingPayments)
        {
            var entry = state.Stack.FirstOrDefault(item => item.Ability == payment.ResolutionId);
            var source = entry is null ? null : state.Cards.FirstOrDefault(card => card.Id == entry.SourceCard);
            var definition = source is null ? null : _pool.Find(source.DefinitionId);
            if (definition is not null && MagicCastingSacrificeCosts.Knows(definition)
                && (!spells.TryGetValue(new DecisionId(payment.DecisionId), out var spell) || spell.SacrificeCard is null)) return InvalidCastingSacrificeSnapshot(out error);
        }
        error = null; return true;
    }
    private bool HasSnapshotSacrificeType(CardDefinition source, MatchSnapshot.SnapshotCard victim)
    {
        var definition = _pool.Find(victim.DefinitionId) ?? _pool.RuntimeTokenDefinitionOf(victim.DefinitionId);
        return MagicCastingSacrificeCosts.AcceptsTypes(source,
            victim.IsFaceDown ? [MagicCardTypes.Creature] : definition?.Types ?? []);
    }
    private static bool InvalidCastingSacrificeSnapshot(out string? error)
    {
        error = "The snapshot contains an invalid additional casting sacrifice cost."; return false;
    }
}
