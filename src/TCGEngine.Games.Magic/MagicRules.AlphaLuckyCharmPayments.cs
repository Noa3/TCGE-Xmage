// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using System.Text.Json;
using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

public sealed partial class MagicRules
{
    private const string CharmPaymentPrefix = "magic.alpha-lucky-charm.payment:";
    private const string CharmPaymentCounter = "magic.alpha-lucky-charm.question";
    private static readonly MagicMana.ManaCost CharmPrice = new(1, []);

    private static string CharmPaymentKey(long resolution) => FormattableString.Invariant($"{CharmPaymentPrefix}{resolution}");
    private static bool IsCharmPayment(string? key) => key?.StartsWith(CharmPaymentPrefix, StringComparison.Ordinal) == true;

    // Both programs offer exactly one generic mana for one life. Keep existing wire keys.
    private static string? OptionalOneManaLifeTriggerSource(ICardAbility ability) =>
        AlphaLuckyCharmRecipe.TriggerSource(ability) ?? SoulNetRecipe.TriggerSource(ability);

    private static DecisionOption[] CharmPaymentOptions(MatchState state, PlayerId payer) =>
        MagicPayment.Options(MagicMana.PaymentOptions(state, payer, CharmPrice)).Select(option =>
            option.Id == DecisionOptions.Decline ? new DecisionOption(option.Id, "Decline to pay") : option).ToArray();

    // The registered trigger has a single instruction and no preceding effects, so there is no
    // private instruction graph to save. Resume from its bound question and a fresh effect copy.
    private static void BindCharmPayment(EffectContext ctx, DecisionId id)
    {
        ctx.Resolution.SuspendForDecision(id);
        var question = ctx.State.RemovePendingDecision(id)!;
        ctx.State.AddPendingDecision(new DecisionRequest(id, question.Player, question.Kind, question.Prompt,
            CharmPaymentOptions(ctx.State, question.Player), 1, 1, CharmPaymentKey(ctx.Resolution.Id.Value)));
    }

    private bool TryGetCharmPayment(MatchState state, DecisionRequest request, IEffectRuntime runtime, out OpenPayment open)
    {
        open = null!;
        if (state.Stack.LastOrDefault() is not { Kind: StackItemKind.TriggeredAbility, Countered: false } entry
            || OptionalOneManaLifeTriggerSource(entry.Resolution.Ability) is not { } source
            || entry.SourceCard != entry.Resolution.Source || !entry.SourceCard.IsValid
            || (state.Cards.TryGet(entry.SourceCard) is { } card ? card.DefinitionId != source
                : !_departedEntryManaSources.ContainsKey(FixedEntryManaSourceKey(entry.SourceCard.Value, source, entry.Controller)))
            || entry.Controller != entry.Resolution.Controller || request.Player != entry.Controller
            || entry.Resolution.SuspendedDecision != request.Id || request.AbilityId != CharmPaymentKey(entry.Resolution.Id.Value)
            || request is not { Kind: DecisionKind.PayMana, MinSelections: 1, MaxSelections: 1, RequiresOrdering: false, MoveToZone: null, TapOnArrival: false }
            || !state.PendingPayments.TryGetValue(request.Id, out var payment) || payment.Player != request.Player
            || payment.ResolutionId != entry.Resolution.Id.Value || payment.Amount != CharmPrice.TotalRequired
            || state.PaymentAnswer(request.Id) is not null) return false;
        var effect = (UnlessPaymentEffect)entry.Resolution.Ability.Effects[0];
        if (request.Prompt != effect.PaymentPrompt(payment.Amount) || payment.Description != request.Prompt) return false;
        open = new OpenPayment(request.Player, payment.Amount, effect.FreshCopy(),
            new EffectContext(state, entry.Controller, entry.Resolution, runtime), entry.Resolution.Id.Value, entry, []);
        return true;
    }

    private void CompleteDepartedCharmPayment(MatchState state, IEffectRuntime runtime)
    {
        var concluded = IsMatchConcluded(state);
        foreach (var request in state.PendingDecisions.Where(q => IsCharmPayment(q.AbilityId)
            && (concluded || state.Player(q.Player).HasLost)).ToArray())
        {
            if (!TryGetCharmPayment(state, request, runtime, out var open)) continue;
            state.TakePayment(request.Id);
            state.RemovePendingDecision(request.Id);
            state.RemoveFromStack(open.Entry.Id);
            // No branch gets paid by a departing controller, and a finished match does not resolve it.
            if (!concluded) CompleteResolution(state, open.Entry, runtime);
        }
    }

    private static void CaptureCharmPayment(MatchState state, IDictionary<string, long> counters)
    {
        if (state.Stack.LastOrDefault() is { } top && OptionalOneManaLifeTriggerSource(top.Resolution.Ability) is not null
            && top.Resolution.SuspendedDecision is { } decision)
            counters[CharmPaymentCounter] = decision.Value;
    }

    private bool TryValidateCharmTriggers(MatchSnapshot.SnapshotState state, IReadOnlyList<TriggerEngine.Pending> waiting)
    {
        bool ValidSource(string printing, long card, PlayerId controller) => card > 0 && card < state.NextCardId
            && _pool.Find(printing) is { } definition
            && (SoulNetRecipe.HasPrintingPrefix(printing) ? SoulNetRecipe.Accept(_pool, definition) : AlphaLuckyCharmRecipe.Accept(_pool, definition))
            && state.Players.Any(player => player.Id == controller.Value && !player.HasLost)
            && state.TurnOrder.Contains(controller.Value)
            && (HasSavedEntrySource(state, card, printing) || HasSavedEntryDeparture(state, card, printing, controller))
            && SavedTriggerSourcePlacementMatches(state, card);

        if (waiting.Any(pending => OptionalOneManaLifeTriggerSource(pending.Ability) is { } printing
            && (!ValidSource(printing, pending.Source.Value, pending.Controller) || pending.TargetDecisionId is not null
                || pending.Targets.Count != 0 || pending.EventSubjects.Count != 0 || pending.EventController is not null))) return false;

        var hasBinding = state.ModuleCounters.TryGetValue(CharmPaymentCounter, out var bound);
        var questions = state.PendingDecisions.Where(q => IsCharmPayment(q.AbilityId) || hasBinding && q.Id == bound).ToArray();
        var found = false;
        try
        {
            foreach (var entry in state.Stack)
            {
                if (ParseCardAbility(entry.AbilityJson) is not { } ability || OptionalOneManaLifeTriggerSource(ability) is not { } printing)
                    continue;
                var plain = ResolutionSerializer.DeserializeResolution(entry.ResolutionJson, JsonSerializerOptions.Default);
                if (plain is not { Targets.Count: 0, PlayerTargets.Count: 0, StackTargets.Count: 0, ChosenModes.Count: 0, EventController: null }
                    || plain.Id.Value != entry.Ability || plain.Source.Value != entry.SourceCard || plain.Controller != entry.Controller
                    || entry.Kind != StackItemKind.TriggeredAbility || !ValidSource(printing, entry.SourceCard, entry.Controller)) return false;
                if (plain.SuspendedDecisionId is not { } decision)
                {
                    if (state.PendingPayments.Any(p => p.ResolutionId == entry.Ability)) return false;
                    continue;
                }
                var prompt = ((UnlessPaymentEffect)ability.Effects[0]).PaymentPrompt(CharmPrice.TotalRequired);
                if (found || !ReferenceEquals(entry, state.Stack.LastOrDefault()) || entry.Countered
                    || decision <= 0 || decision >= state.NextDecisionId || !hasBinding || bound != decision
                    || questions is not [var q] || state.PendingDecisions.Count != 1 || q.Id != decision || q.Player != entry.Controller
                    || q.AbilityId != CharmPaymentKey(entry.Ability) || q.Kind != nameof(DecisionKind.PayMana) || q.Prompt != prompt
                    || q.MinSelections != 1 || q.MaxSelections != 1 || q.RequiresOrdering || q.MoveToZone is not null || q.TapOnArrival
                    || state.PendingPayments is not [var payment] || payment.DecisionId != decision || payment.Player != q.Player.Value
                    || payment.ResolutionId != entry.Ability || payment.Amount != CharmPrice.TotalRequired || payment.Description != prompt
                    || state.PaymentAnswers.Any(answer => answer.DecisionId == decision)) return false;

                var savedPayer = state.Players.Single(player => player.Id == q.Player.Value);
                var survivors = state.Players.Where(player => !player.HasLost).Select(player => new PlayerId(player.Id)).ToArray();
                if (savedPayer.Resources is not { } resources || q.OptionsJson is null
                    || MatchResolver.Resolve(state.Players.Count, survivors, Seating, Teams).Concluded) return false;
                var projected = new MatchState();
                var payer = projected.RegisterPlayer(q.Player, savedPayer.DisplayName, savedPayer.StartingLife);
                foreach (var (key, value) in resources) payer.Resources.Set(key, value);
                if (JsonSerializer.Deserialize<DecisionOption[]>(q.OptionsJson) is not { } options
                    || !options.SequenceEqual(CharmPaymentOptions(projected, q.Player))) return false;
                found = true;
            }
        }
        catch (Exception ex) when (ex is JsonException or ArgumentException or InvalidOperationException) { return false; }
        return found || !hasBinding && questions.Length == 0;
    }
}
