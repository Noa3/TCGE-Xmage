// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using System.Text.Json;
using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

public sealed partial class MagicRules
{
    private const string EntryLandPaymentQuestion = "magic.entry-land-payment.question";

    private static bool IsEntryLandPaymentQuestion(string? key) =>
        key?.StartsWith(EntryLandPaymentEffect.Prefix, StringComparison.Ordinal) == true;

    private bool TryGetEntryLandPayment(MatchState state, DecisionRequest request, IEffectRuntime runtime, out OpenPayment open)
    {
        open = null!;
        var entry = state.Stack.LastOrDefault();
        if (entry is not { Kind: StackItemKind.TriggeredAbility, Countered: false }
            || entry.Resolution.Ability is not TriggeredAbility { Effects: [EntryLandPaymentEffect] } ability
            || entry.SourceCard != entry.Resolution.Source || entry.Controller != entry.Resolution.Controller
            || entry.Resolution.SuspendedDecision != request.Id || request.Player != entry.Controller
            || request.AbilityId != EntryLandPaymentEffect.Key(entry.Resolution.Id.Value)
            || request.Kind != DecisionKind.PayMana || request.MinSelections != 1 || request.MaxSelections != 1
            || request.Prompt != EntryLandPaymentEffect.Prompt || request.RequiresOrdering || request.MoveToZone is not null || request.TapOnArrival
            || !state.TryGetPlayer(request.Player, out var payer) || payer.HasLost || state.PaymentAnswer(request.Id) is not null
            || !state.PendingPayments.TryGetValue(request.Id, out var pending) || pending.Player != request.Player
            || pending.Amount != 1 || pending.ResolutionId != entry.Resolution.Id.Value || pending.Description != EntryLandPaymentEffect.Prompt
            || !_counterSources.TryGetValue(CounterSourceStackKey(entry.Resolution.Id), out var binding) || binding.Source != entry.SourceCard.Value)
            return false;
        var source = state.Cards.TryGet(entry.SourceCard);
        if (source is not null && !EntryPaymentLandRecipe.Supports(state.Cards.GetDefinition(source.Id), ability)) return false;
        var original = source is { Zone.Kind: ZoneKind.Battlefield } && IncarnationOf(source.Id) == binding.Incarnation;
        var effect = new UnlessPaymentEffect(new UnlessPaymentCondition(PaymentPayer.ThatPlayer, new StaticValue(1)),
            new DeclineEntryLandPaymentEffect(original));
        open = new OpenPayment(request.Player, 1, effect, new EffectContext(state, entry.Controller, entry.Resolution, runtime),
            entry.Resolution.Id.Value, entry, []);
        return true;
    }

    private sealed class DeclineEntryLandPaymentEffect(bool original) : EffectComponent
    {
        public override string Id => "sacrifice-original-entry-land";
        public override string Describe() => "sacrifice the original entering land";
        public override void Resolve(EffectContext context)
        {
            if (original && context.State.Cards.TryGet(context.Resolution.Source) is { Zone.Kind: ZoneKind.Battlefield } source
                && source.Controller == context.Controller)
                Sacrifices.One(context.Runtime, source.Id);
        }
    }

    private static void CaptureEntryLandPaymentQuestion(MatchState state, IDictionary<string, long> counters)
    {
        if (state.Stack.LastOrDefault()?.Resolution is { Ability.Effects: [EntryLandPaymentEffect], SuspendedDecision: { } decision })
            counters[EntryLandPaymentQuestion] = decision.Value;
    }

    private bool TryValidateEntryLandPaymentSnapshot(MatchSnapshot.SnapshotState state, out string? error)
    {
        error = null;
        var bound = state.ModuleCounters.GetValueOrDefault(EntryLandPaymentQuestion);
        if (bound < 0 || state.PendingDecisions.Any(q => q is null)) return InvalidEntryLandPaymentSnapshot(out error);
        var questions = state.PendingDecisions.Where(q => bound > 0 && q.Id == bound
            || IsEntryLandPaymentQuestion(q.AbilityId) || q.Prompt == EntryLandPaymentEffect.Prompt).ToArray();
        // The counter-source validator already checked every registered stack source, incarnation and resolution binding.
        try
        {
            var top = state.Stack.LastOrDefault();
            var entries = state.Stack.Where(entry => ParseCardAbility(entry.AbilityJson) is TriggeredAbility { Effects: [EntryLandPaymentEffect] }).ToArray();
            var suspended = entries.Select(entry => (Entry: entry, Decision: ResolutionSerializer.DeserializeResolution(
                    entry.ResolutionJson, JsonSerializerOptions.Default)?.SuspendedDecisionId))
                .Where(entry => entry.Decision.HasValue).ToArray();
            if (suspended.Length == 0)
                return bound == 0 && questions.Length == 0 && !state.PendingPayments.Any(payment => payment is not null
                    && entries.Any(entry => entry.Ability == payment.ResolutionId)) || InvalidEntryLandPaymentSnapshot(out error);
            if (suspended is not [(var entry, var decision)] || !ReferenceEquals(entry, top) || entry.Countered
                || bound <= 0 || decision != bound || state.NextDecisionId <= bound
                || questions is not [var q] || state.PendingDecisions.Count != 1 || q.Id != bound
                || q.Player != entry.Controller || q.AbilityId != EntryLandPaymentEffect.Key(entry.Ability)
                || q.Kind != nameof(DecisionKind.PayMana) || q.Prompt != EntryLandPaymentEffect.Prompt
                || q.MinSelections != 1 || q.MaxSelections != 1 || q.RequiresOrdering || q.MoveToZone is not null || q.TapOnArrival
                || q.OptionsJson is null || state.PendingPayments is not [var payment] || payment is null
                || payment.DecisionId != bound || payment.Player != q.Player.Value || payment.Amount != 1
                || payment.ResolutionId != entry.Ability || payment.Description != EntryLandPaymentEffect.Prompt
                || state.PaymentAnswers.Any(answer => answer is null || answer.DecisionId == bound))
                return InvalidEntryLandPaymentSnapshot(out error);
            var players = state.Players.Where(player => player.Id == q.Player.Value && !player.HasLost).ToArray();
            if (players is not [var saved] || saved.Resources is null) return InvalidEntryLandPaymentSnapshot(out error);
            var projected = new MatchState();
            var payer = projected.RegisterPlayer(q.Player, saved.DisplayName, saved.StartingLife);
            foreach (var (key, amount) in saved.Resources) payer.Resources.Set(key, amount);
            var options = JsonSerializer.Deserialize<DecisionOption[]>(q.OptionsJson);
            if (options is null || !options.SequenceEqual(EntryLandPaymentEffect.Options(projected, q.Player)))
                return InvalidEntryLandPaymentSnapshot(out error);
        }
        catch (Exception exception) when (exception is JsonException or ArgumentException)
        { return InvalidEntryLandPaymentSnapshot(out error); }
        return true;
    }

    private static bool InvalidEntryLandPaymentSnapshot(out string? error)
    {
        error = "The Magic snapshot contains an invalid entry-land payment binding.";
        return false;
    }

    private void CompleteDepartedEntryLandPayment(MatchState state, IEffectRuntime runtime)
    {
        // A resolving ability continues. Its departed payer cannot pay or sacrifice; no answer is invented.
        if (state.Stack.LastOrDefault() is not { Kind: StackItemKind.TriggeredAbility, Countered: false } entry
            || entry.Resolution.Ability.Effects is not [EntryLandPaymentEffect]
            || !state.Player(entry.Controller).HasLost || entry.Resolution.SuspendedDecision is not { } id
            || state.FindPendingDecision(id) is not { Kind: DecisionKind.PayMana } question || question.Player != entry.Controller
            || question.AbilityId != EntryLandPaymentEffect.Key(entry.Resolution.Id.Value)) return;
        state.RemovePendingDecision(id);
        state.TakePayment(id);
        state.PopStack();
        CompleteResolution(state, entry, runtime);
    }
}
