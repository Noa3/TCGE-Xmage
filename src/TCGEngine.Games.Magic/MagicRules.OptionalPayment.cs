// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

public sealed partial class MagicRules
{
    private static bool TryGetOptionalPayment(MatchState state, DecisionRequest request, out StackEntry entry, out OptionalPaymentEffect effect)
    {
        entry = state.Stack.LastOrDefault()!;
        effect = null!;
        if (entry is not { Kind: StackItemKind.TriggeredAbility or StackItemKind.ActivatedAbility, Countered: false }
            || entry.Resolution.Ability.Effects is not [OptionalPaymentEffect payment, ..]) return false;
        effect = payment;
        return entry.Resolution.SuspendedDecision == request.Id && request.Player == payment.PayerOf(entry.Resolution)
            && entry.Resolution.Controller == entry.Controller
            && request.AbilityId == OptionalPaymentEffect.Key(entry.Resolution.Id.Value)
            && request.Kind == DecisionKind.PayMana && request.MinSelections == 1 && request.MaxSelections == 1
            && request.Prompt == payment.PromptFor(state, entry.SourceCard) && !request.RequiresOrdering && request.MoveToZone is null && !request.TapOnArrival
            && state.TryGetPlayer(request.Player, out var payer) && !payer.HasLost && state.PaymentAnswer(request.Id) is null
            && state.PendingPayments.TryGetValue(request.Id, out var pending) && pending.Player == request.Player
            && pending.Amount == payment.CostFor(state, entry.SourceCard).TotalRequired && pending.ResolutionId == entry.Resolution.Id.Value
            && pending.Description == payment.PromptFor(state, entry.SourceCard);
    }

    private bool ApplyOptionalPayment(MatchState state, DecisionRequest request, DecisionAnswer answer, IEffectRuntime runtime)
    {
        if (!TryGetOptionalPayment(state, request, out var entry, out var effect) || answer.SelectedOptionIds is not [var selected]) return false;
        var paid = selected != DecisionOptions.Decline;
        if (paid)
        {
            // A hybrid payment is paid by whichever split the chosen pool payment fits (OptionalPaymentEffect.PayableCosts).
            if (effect.PaidWith(state, request.Player, entry.SourceCard, selected,
                effect.CapAtEventAmount ? EventAmount.Of(entry.Resolution) : null) is not { } match) return false;
            MagicMana.Pay(state, request.Player, match.Cost, match.Payment, runtime);
            // The announced X rides on the resolution so the paid instructions read it (CR 601.2b).
            if (effect.VariableX && !effect.Hybrid)
                entry.Resolution.AnnounceChosenMode(
                    FormattableString.Invariant($"x:{match.Cost.Value - effect.Cost.Value}"));
        }
        state.TakePayment(request.Id);
        state.RemovePendingDecision(request.Id);
        state.RecordPaymentAnswer(request.Id, paid);
        state.PopStack();
        runtime.Emit(new DecisionMadeEvent(request.Id, request.Player, request.Kind.ToString()));
        if (!paid) runtime.Log($"{request.Player} does not pay {effect.CostText}.");
        // A paid echo is settled for this controller (CR 702.30a).
        if (paid && Echo.IsEcho(entry.Resolution.Ability)) Echo.Settle(state, entry.SourceCard);
        // ExecuteResolutionEffects completes the resolution (or parks it again for a later question).
        // Trailing instructions after the payment (Recover's exile) run behind its inner effects.
        var remaining = entry.Resolution.Ability.Effects.Skip(1);
        ExecuteResolutionEffects((paid != effect.Unless ? effect.Inner : []).Concat(remaining), new EffectContext(state, entry.Controller, entry.Resolution, runtime), entry);
        return true;
    }

    private void CompleteDepartedOptionalPayment(MatchState state, IEffectRuntime runtime)
    {
        var top = state.Stack.LastOrDefault();
        if (top is not { Kind: StackItemKind.TriggeredAbility or StackItemKind.ActivatedAbility }
            || top.Resolution.Ability.Effects is not [OptionalPaymentEffect, ..] || !state.Player(top.Controller).HasLost
            || top.Resolution.SuspendedDecision is not { } id || state.FindPendingDecision(id) is not { } request
            || request.AbilityId != OptionalPaymentEffect.Key(top.Resolution.Id.Value)) return;
        // A departed player cannot pay; the resolving ability ends without a synthetic answer.
        // Trailing instructions still run as declined (Recover's exile).
        state.TakePayment(id);
        state.RemovePendingDecision(id);
        state.PopStack();
        if (top.Resolution.Ability.Effects.Count == 1)
            CompleteResolution(state, top, runtime);
        else
            ExecuteResolutionEffects(top.Resolution.Ability.Effects.Skip(1), new EffectContext(state, top.Controller, top.Resolution, runtime), top);
    }
}
