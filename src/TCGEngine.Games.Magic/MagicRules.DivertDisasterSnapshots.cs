// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using System.Text.Json;
using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

public sealed partial class MagicRules
{
    private bool TryValidateSuspendedCounterPaymentSnapshot(MatchSnapshot.SnapshotState state, out string? error)
    {
        error = null;
        var questions = state.PendingDecisions.Where(q => IsDivertPayment(q.AbilityId) || IsRestrictedTaxPayment(q.AbilityId)).ToArray();
        var hasRestrictedQuestion = questions.Any(q => IsRestrictedTaxPayment(q.AbilityId));
        var restricted = hasRestrictedQuestion;
        var found = false;
        try
        {
            foreach (var entry in state.Stack)
            {
                if (ParseCardAbility(entry.AbilityJson) is not { } ability || !UsesSuspendedCounterPayment(ability)) continue;
                var tax = SpellRestrictionRecipe.RestrictedCounterTaxOf(ability);
                restricted = tax is not null;
                var amount = tax?.Amount ?? 2;
                var prompt = ((UnlessPaymentEffect)ability.Effects[0]).PaymentPrompt(amount);
                var plain = ResolutionSerializer.DeserializeResolution(entry.ResolutionJson, JsonSerializerOptions.Default);
                if (plain is not { Targets.Count: 0, PlayerTargets.Count: 0, StackTargets: [{ Value: > 0 }], ChosenModes.Count: 0 }
                    || plain.Id.Value != entry.Ability || plain.Source.Value != entry.SourceCard || plain.Controller != entry.Controller
                    || entry.Kind != StackItemKind.Spell || plain.StackTargets[0].Value == entry.Id)
                    return InvalidCounterPaymentSnapshot(restricted, out error);
                var source = state.Cards.SingleOrDefault(card => card.Id == entry.SourceCard);
                if (tax is not null && (entry.SourceCard <= 0 || entry.Ability <= 0
                    || state.Stack.Count(item => item.Id == entry.Id || item.Ability == entry.Ability) != 1
                    || (source is null ? plain.SuspendedDecisionId is null || !state.Players.Any(player => player.Id == entry.Controller.Value && player.HasLost)
                        : source.IsFaceDown || source.Controller != entry.Controller || !HasUniqueSavedPhysicalSpell(state, entry, source)
                            || _pool.Find(source.DefinitionId) is not { } printed || !SpellRestrictionRecipe.Accept(_pool, printed)
                            || !ReferenceEquals(_pool.SpellEntryOf(printed.Id), ability))))
                    return InvalidCounterPaymentSnapshot(restricted, out error);
                if (plain.SuspendedDecisionId is not { } decision)
                {
                    if (state.PendingPayments.Any(p => p.ResolutionId == entry.Ability) && ReferenceEquals(entry, state.Stack.LastOrDefault())
                        && state.PendingDecisions.Any(q => q.Prompt == prompt))
                        return InvalidCounterPaymentSnapshot(restricted, out error);
                    continue;
                }

                var targets = state.Stack.Where(item => item.Id == plain.StackTargets[0].Value).ToArray();
                if (found || !ReferenceEquals(entry, state.Stack.LastOrDefault()) || entry.Countered
                    || decision <= 0 || decision >= state.NextDecisionId || questions is not [var q] || q.Id != decision
                    || state.PendingDecisions.Count != 1 || q.AbilityId != CounterPaymentKey(ability, entry.Ability)
                    || q.Kind != nameof(DecisionKind.PayMana) || q.Prompt != prompt || q.MinSelections != 1 || q.MaxSelections != 1
                    || q.RequiresOrdering || q.MoveToZone is not null || q.TapOnArrival || q.OptionsJson is null
                    || state.PendingPayments is not [var payment] || payment.DecisionId != decision
                    || payment.ResolutionId != entry.Ability || payment.Player != q.Player.Value || payment.Amount != amount
                    || payment.Description != prompt || state.PaymentAnswers.Any(answer => answer.DecisionId == decision)
                    || targets is not [{ Kind: StackItemKind.Spell, Countered: false } target] || target.Controller != q.Player
                    || tax is not null && !tax.Accepts(SavedCounterTargetTypes(state, target)))
                    return InvalidCounterPaymentSnapshot(restricted, out error);

                if (tax is null && (source is null ? !state.Players.Any(player => player.Id == entry.Controller.Value && player.HasLost)
                    : source.Zone.Kind != ZoneKind.Stack || _pool.Find(source.DefinitionId) is not { } definition
                        || !DivertDisasterRecipe.CreatesLander(definition)))
                    return InvalidCounterPaymentSnapshot(restricted, out error);
                if (!HasValidFixedSpellPaymentOptions(state, q, new MagicMana.ManaCost(amount, []), q.AbilityId))
                    return InvalidCounterPaymentSnapshot(restricted, out error);
                found = true;
            }
        }
        catch (Exception exception) when (exception is JsonException or ArgumentException or InvalidOperationException)
        { return InvalidCounterPaymentSnapshot(restricted, out error); }
        return found || questions.Length == 0 || InvalidCounterPaymentSnapshot(hasRestrictedQuestion, out error);
    }

    private IReadOnlyList<string>? SavedCounterTargetTypes(MatchSnapshot.SnapshotState state, MatchSnapshot.SnapshotStackEntry entry)
    {
        var ability = ParseCardAbility(entry.AbilityJson);
        if (entry.SourceCard == 0 && IsChannelCopyProgram(ability)) return ChannelCopyTypes;
        if (state.Cards.SingleOrDefault(card => card.Id == entry.SourceCard) is not { } source
            || !HasUniqueSavedPhysicalSpell(state, entry, source)) return null;
        if (source.IsFaceDown) return [MagicCardTypes.Creature];
        return ability is MagicSplitSpellAbility split ? split.Definition.Types : _pool.Find(source.DefinitionId)?.Types;
    }

    private static bool InvalidCounterPaymentSnapshot(bool restricted, out string? error)
    {
        error = restricted ? "The Magic snapshot contains an invalid restricted counterspell payment binding."
            : "The Magic snapshot contains an invalid Divert Disaster payment binding.";
        return false;
    }
}
