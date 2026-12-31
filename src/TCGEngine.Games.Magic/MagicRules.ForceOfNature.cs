// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using System.Text.Json;
using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

public sealed partial class MagicRules
{
    private sealed record ColoredUpkeep(string Name, string Prefix, string Counter, MagicMana.ManaCost Price)
    {
        public string Key(long resolutionId) => FormattableString.Invariant($"{Prefix}{resolutionId}");
        public bool IsQuestion(string? key) => key?.StartsWith(Prefix, StringComparison.Ordinal) == true;
    }

    // Keep Force of Nature's existing snapshot keys and fixed payment shape.
    private static readonly ColoredUpkeep ForceUpkeep = new("Force of Nature",
        "magic.force-of-nature.upkeep:", "magic.force-of-nature.upkeep-question", ForceOfNatureRecipe.UpkeepPrice);
    private static readonly ColoredUpkeep PhantasmalUpkeep = new("Phantasmal Forces",
        "magic.phantasmal-forces.upkeep:", "magic.phantasmal-forces.upkeep-question", PhantasmalForcesRecipe.UpkeepPrice);

    private static ColoredUpkeep? ColoredUpkeepFor(ICardAbility? ability) => ForceOfNatureRecipe.IsUpkeep(ability) ? ForceUpkeep
        : PhantasmalForcesRecipe.IsUpkeep(ability) ? PhantasmalUpkeep : null;

    private static string? ColoredUpkeepPrinting(ICardAbility? ability) => ForceOfNatureRecipe.UpkeepSource(ability)
        ?? PhantasmalForcesRecipe.UpkeepSource(ability);

    private static bool IsColoredUpkeepPayment(string? key) => ForceUpkeep.IsQuestion(key) || PhantasmalUpkeep.IsQuestion(key);

    private static void BindColoredUpkeepPayment(EffectContext context, DecisionId decision, ColoredUpkeep upkeep)
    {
        context.Resolution.SuspendForDecision(decision);
        var question = context.State.RemovePendingDecision(decision)!;
        context.State.AddPendingDecision(new DecisionRequest(question.Id, question.Player, question.Kind,
            question.Prompt, question.Options, 1, 1, upkeep.Key(context.Resolution.Id.Value)));
    }

    private bool TryGetColoredUpkeepPayment(MatchState state, DecisionRequest request, IEffectRuntime runtime, out OpenPayment open)
    {
        open = null!;
        if (state.Stack.LastOrDefault() is not { Kind: StackItemKind.TriggeredAbility, Countered: false } entry
            || ColoredUpkeepFor(entry.Resolution.Ability) is not { } upkeep || !entry.SourceCard.IsValid
            || entry.SourceCard != entry.Resolution.Source || entry.Controller != entry.Resolution.Controller
            || entry.Resolution.SuspendedDecision != request.Id || request.Player != entry.Controller
            || (state.Cards.TryGet(entry.SourceCard) is { } card && card.DefinitionId != ColoredUpkeepPrinting(entry.Resolution.Ability))
            || request.AbilityId != upkeep.Key(entry.Resolution.Id.Value)
            || request.Kind != DecisionKind.PayMana || request.MinSelections != 1 || request.MaxSelections != 1
            || request.RequiresOrdering || request.MoveToZone is not null || request.TapOnArrival
            || state.PaymentAnswer(request.Id) is not null || entry.Resolution.Targets.Count != 0
            || entry.Resolution.PlayerTargets.Count != 0 || entry.Resolution.StackTargets.Count != 0
            || entry.Resolution.ChosenModes.Count != 0 || !state.PendingPayments.TryGetValue(request.Id, out var pending)
            || pending.Player != request.Player || pending.ResolutionId != entry.Resolution.Id.Value
            || pending.Amount != upkeep.Price.TotalRequired) return false;
        var effect = (UnlessPaymentEffect)entry.Resolution.Ability.Effects[0];
        if (request.Prompt != effect.PaymentPrompt(pending.Amount) || pending.Description != request.Prompt) return false;
        open = new OpenPayment(request.Player, pending.Amount, effect.FreshCopy(),
            new EffectContext(state, entry.Controller, entry.Resolution, runtime), entry.Resolution.Id.Value, entry, []);
        return true;
    }

    private void CompleteDepartedColoredUpkeepPayment(MatchState state, IEffectRuntime runtime)
    {
        var concluded = IsMatchConcluded(state);
        foreach (var request in state.PendingDecisions.Where(q => IsColoredUpkeepPayment(q.AbilityId)
            && (concluded || state.Player(q.Player).HasLost)).ToArray())
        {
            if (!TryGetColoredUpkeepPayment(state, request, runtime, out var open)) continue;
            state.TakePayment(request.Id);
            state.RemovePendingDecision(request.Id);
            state.RemoveFromStack(open.Entry.Id);
            _counterSources.Remove(CounterSourceStackKey(open.Entry.Resolution.Id));
            // Final concession ends the game without resolving the parked ability.
            if (!concluded) CompleteResolution(state, open.Entry, runtime);
        }
    }

    private void DealForceUpkeepDamage(EffectContext context)
    {
        var observed = ObservedDamageSource(context.State, context.Resolution);
        var source = context.Resolution.Source;
        var controller = new PlayerId(observed.Controller);
        // The damage recipient is the trigger's controller; lifelink follows the original source.
        using var lifelink = BeginDamageLifelinkBatch(context.State, context.Runtime,
            (source, observed.Lifelink ? controller : (PlayerId?)null));
        context.Runtime.DealDamageToPlayer(new PlayerDamage(source, controller, context.Controller, 8));
        lifelink.Flush();
    }

    private static void CaptureColoredUpkeepPayment(MatchState state, IDictionary<string, long> counters)
    {
        if (state.Stack.LastOrDefault() is { } top && ColoredUpkeepFor(top.Resolution.Ability) is { } upkeep
            && top.Resolution.SuspendedDecision is { } decision)
            counters[upkeep.Counter] = decision.Value;
    }

    private bool TryValidateColoredUpkeepPayment(MatchSnapshot.SnapshotState state, out string? error) =>
        TryValidateColoredUpkeepPayment(state, ForceUpkeep, out error)
        && TryValidateColoredUpkeepPayment(state, PhantasmalUpkeep, out error);

    private bool TryValidateColoredUpkeepPayment(MatchSnapshot.SnapshotState state, ColoredUpkeep upkeep, out string? error)
    {
        error = null;
        var bound = state.ModuleCounters.GetValueOrDefault(upkeep.Counter);
        var questions = state.PendingDecisions.Where(q => upkeep.IsQuestion(q.AbilityId) || bound > 0 && q.Id == bound).ToArray();
        var found = false;
        try
        {
            foreach (var entry in state.Stack)
            {
                if (ParseCardAbility(entry.AbilityJson) is not { } ability || ColoredUpkeepFor(ability) != upkeep) continue;
                var plain = ResolutionSerializer.DeserializeResolution(entry.ResolutionJson, JsonSerializerOptions.Default);
                var cards = state.Cards.Where(c => c.Id == entry.SourceCard).ToArray();
                if (plain is not { Targets.Count: 0, PlayerTargets.Count: 0, StackTargets.Count: 0, ChosenModes.Count: 0 }
                    || plain.Id.Value != entry.Ability || plain.Source.Value != entry.SourceCard || plain.Controller != entry.Controller
                    || entry.Kind != StackItemKind.TriggeredAbility || entry.SourceCard <= 0 || cards.Length > 1
                    || cards is [var card] && card.DefinitionId != ColoredUpkeepPrinting(ability))
                    return InvalidColoredUpkeepPayment(upkeep, out error);
                if (plain.SuspendedDecisionId is not { } decision)
                {
                    if (state.PendingPayments.Any(p => p.ResolutionId == entry.Ability)) return InvalidColoredUpkeepPayment(upkeep, out error);
                    continue;
                }
                var effect = (UnlessPaymentEffect)ability.Effects[0];
                var amount = upkeep.Price.TotalRequired;
                var prompt = effect.PaymentPrompt(amount);
                if (found || !ReferenceEquals(entry, state.Stack.LastOrDefault()) || entry.Countered
                    || decision <= 0 || decision >= state.NextDecisionId || bound != decision
                    || questions is not [var q] || q.Id != decision || q.Player != entry.Controller
                    || state.PendingDecisions.Count != 1 || q.AbilityId != upkeep.Key(entry.Ability)
                    || q.Kind != nameof(DecisionKind.PayMana) || q.Prompt != prompt || q.MinSelections != 1 || q.MaxSelections != 1
                    || q.RequiresOrdering || q.MoveToZone is not null || q.TapOnArrival || q.OptionsJson is null
                    || state.PendingPayments is not [var payment] || payment.DecisionId != decision
                    || payment.ResolutionId != entry.Ability || payment.Player != q.Player.Value || payment.Amount != amount
                    || payment.Description != prompt || state.PaymentAnswers.Any(answer => answer.DecisionId == decision))
                    return InvalidColoredUpkeepPayment(upkeep, out error);

                var savedPayer = state.Players.SingleOrDefault(player => player.Id == q.Player.Value && !player.HasLost);
                if (savedPayer?.Resources is not { } resources) return InvalidColoredUpkeepPayment(upkeep, out error);
                var survivors = state.Players.Where(player => !player.HasLost).Select(player => new PlayerId(player.Id)).ToArray();
                if (MatchResolver.Resolve(state.Players.Count, survivors, Seating, Teams).Concluded)
                    return InvalidColoredUpkeepPayment(upkeep, out error);
                var projected = new MatchState();
                var payer = projected.RegisterPlayer(q.Player, savedPayer.DisplayName, savedPayer.StartingLife);
                foreach (var (key, value) in resources) payer.Resources.Set(key, value);
                var expected = MagicPayment.Options(MagicMana.PaymentOptions(projected, q.Player, upkeep.Price));
                if (JsonSerializer.Deserialize<DecisionOption[]>(q.OptionsJson) is not { } options || !options.SequenceEqual(expected))
                    return InvalidColoredUpkeepPayment(upkeep, out error);
                found = true;
            }
        }
        catch (Exception exception) when (exception is JsonException or ArgumentException or InvalidOperationException)
        { return InvalidColoredUpkeepPayment(upkeep, out error); }
        return found || bound == 0 && questions.Length == 0 || InvalidColoredUpkeepPayment(upkeep, out error);
    }

    private static bool InvalidColoredUpkeepPayment(ColoredUpkeep upkeep, out string? error)
    {
        error = $"The Magic snapshot contains an invalid {upkeep.Name} upkeep payment.";
        return false;
    }
}
