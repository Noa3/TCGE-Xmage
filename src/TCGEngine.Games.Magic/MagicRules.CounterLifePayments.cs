// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

public sealed partial class MagicRules
{
    private const string CounterLifePaymentPrefix = "magic.counter-life-payment:";
    private const string RestrictedTaxPaymentPrefix = "magic.restricted-tax-payment:";
    private static bool IsBoundCounterPayment(string? key) => IsDivertPayment(key)
        || IsRestrictedTaxPayment(key)
        || key?.StartsWith(CounterLifePaymentPrefix, StringComparison.Ordinal) == true;
    private static bool IsDivertPayment(string? key) =>
        key?.StartsWith(DivertDisasterRecipe.PaymentPrefix, StringComparison.Ordinal) == true;
    private static bool IsRestrictedTaxPayment(string? key) => key?.StartsWith(RestrictedTaxPaymentPrefix, StringComparison.Ordinal) == true;

    private static bool UsesSuspendedCounterPayment(ICardAbility ability) => DivertDisasterRecipe.IsProgram(ability)
        || SpellRestrictionRecipe.RestrictedCounterTaxOf(ability) is not null;

    private static string CounterPaymentKey(AbilityResolution resolution) => CounterPaymentKey(resolution.Ability, resolution.Id.Value);
    private static string CounterPaymentKey(ICardAbility ability, long resolution) =>
        (DivertDisasterRecipe.IsProgram(ability) ? DivertDisasterRecipe.PaymentPrefix
            : SpellRestrictionRecipe.RestrictedCounterTaxOf(ability) is not null ? RestrictedTaxPaymentPrefix : CounterLifePaymentPrefix) + resolution;

    private static bool IsCounterLifePaymentProgram(ICardAbility ability) => ability.Targets is [StackTargetSpec]
        && ability.Effects is [UnlessPaymentEffect {
            Condition: { Payer: PaymentPayer.TargetController, Amount: StaticValue { Value: 4 } },
            Inner: CounterTargetSpellEffect { Slot: 0 }, WhenPaid: null }, ChangeLifeEffect { Value: StaticValue { Value: 4 }, Who: null }];

    private bool TryGetOpenPayment(MatchState state, DecisionId question, IEffectRuntime runtime, out OpenPayment open)
    {
        if (_openPayments.TryGetValue(question, out open!)) return true;
        open = null!;
        var request = state.FindPendingDecision(question);
        if (request is not null && IsColoredUpkeepPayment(request.AbilityId))
            return TryGetColoredUpkeepPayment(state, request, runtime, out open);
        if (request is not null && IsCharmPayment(request.AbilityId))
            return TryGetCharmPayment(state, request, runtime, out open);
        if (request is not null && IsEntryLandPaymentQuestion(request.AbilityId))
            return TryGetEntryLandPayment(state, request, runtime, out open);
        var divert = IsDivertPayment(request?.AbilityId);
        var restricted = IsRestrictedTaxPayment(request?.AbilityId);
        var entry = state.Stack.LastOrDefault();
        var tax = restricted ? SpellRestrictionRecipe.RestrictedCounterTaxOf(entry?.Resolution.Ability) : null;
        if (request is not { Kind: DecisionKind.PayMana, MinSelections: 1, MaxSelections: 1 }
            || restricted && tax is null
            || !state.PendingPayments.TryGetValue(question, out var pending) || pending.Amount != (tax?.Amount ?? (divert ? 2 : 4))
            || request.Player != pending.Player || state.PaymentAnswer(question) is not null) return false;
        if (entry is not { Kind: StackItemKind.Spell, Countered: false }
            || pending.ResolutionId != entry.Resolution.Id.Value || request.AbilityId != CounterPaymentKey(entry.Resolution)
            || entry.SourceCard != entry.Resolution.Source || entry.Controller != entry.Resolution.Controller
            || entry.Resolution.Targets.Count != 0 || entry.Resolution.PlayerTargets.Count != 0
            || entry.Resolution.StackTargets.Count != 1
            || !(divert || restricted ? UsesSuspendedCounterPayment(entry.Resolution.Ability) && entry.Resolution.SuspendedDecision == question
                && entry.Resolution.ChosenModes.Count == 0 : IsCounterLifePaymentProgram(entry.Resolution.Ability))) return false;
        var target = state.Stack.FirstOrDefault(item => item.Id == entry.Resolution.StackTargets[0]);
        if (!state.TryGetPlayer(pending.Player, out var payer)
            || (target is null ? !payer.HasLost : target.Kind != StackItemKind.Spell || target.Controller != pending.Player
                || (divert || restricted) && (target.Id == entry.Id || target.Countered)
                || tax is not null && !payer.HasLost && !tax.Accepts(StackSpellTypes(state, target)))) return false;
        var template = (UnlessPaymentEffect)entry.Resolution.Ability.Effects[0];
        var casterLeft = state.Player(entry.Controller).HasLost;
        var effect = new UnlessPaymentEffect(new UnlessPaymentCondition(template.Condition.Payer, template.Condition.Amount),
            template.Inner, casterLeft ? null : template.WhenPaid);
        open = new OpenPayment(pending.Player, pending.Amount, effect, new EffectContext(state, entry.Controller, entry.Resolution, runtime),
            entry.Resolution.Id.Value, entry, casterLeft || divert || restricted ? [] : [entry.Resolution.Ability.Effects[1]]);
        return true;
    }

    private void CompleteDepartedCounterPayments(MatchState state, IEffectRuntime runtime)
    {
        foreach (var request in state.PendingDecisions.Where(request =>
            IsBoundCounterPayment(request.AbilityId)
            && state.Player(request.Player).HasLost).ToArray())
        {
            if (!TryGetOpenPayment(state, request.Id, runtime, out var open)) continue;
            // CR 800.4f: the departed player cannot pay; do not invent an answer or a decision event.
            state.TakePayment(request.Id);
            state.RemovePendingDecision(request.Id);
            state.RemoveFromStack(open.Entry.Id);
            ExecuteResolutionEffects(new IEffect[] { open.Effect.Inner }.Concat(open.Remaining), open.Context, open.Entry);
        }
    }

    private static void BindCounterPayment(EffectContext context, DecisionId question)
    {
        if (UsesSuspendedCounterPayment(context.Resolution.Ability)) context.Resolution.SuspendForDecision(question);
        var request = context.State.RemovePendingDecision(question)!;
        context.State.AddPendingDecision(new DecisionRequest(request.Id, request.Player, request.Kind, request.Prompt,
            request.Options, request.MinSelections, request.MaxSelections, CounterPaymentKey(context.Resolution)) {
            RequiresOrdering = request.RequiresOrdering, MoveToZone = request.MoveToZone, TapOnArrival = request.TapOnArrival,
        });
    }
}
