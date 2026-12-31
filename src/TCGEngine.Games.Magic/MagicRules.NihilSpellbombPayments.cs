// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using System.Text.Json;
using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

public sealed partial class MagicRules
{
    private const string SpellbombPaymentCounter = "magic.spellbomb-draw-payment.question";

    private void CollectSpellbombGraveyardTrigger(MatchState state, CardInstanceId source, IEffectRuntime runtime)
    {
        // The zone hook runs before battlefield properties, including control, are retired.
        var card = state.Cards.Get(source);
        if (card.IsFaceDown) return;
        var definition = state.Cards.GetDefinition(source);
        if (definition.Name != NihilSpellbombRecipe.Name || !NihilSpellbombRecipe.Accept(_pool, definition)) return;
        var ability = _pool.GetTriggeredAbilities(definition).Single(a => NihilSpellbombRecipe.SupportsDraw(definition, a));
        var sequence = _triggers.NextSequence++;
        _waitingTriggers.Add(new TriggerEngine.Pending
        {
            Id = $"{ability.Trigger}:{source}:{sequence}", Ability = ability, Source = source, Controller = card.Controller,
            Reason = "Nihil Spellbomb moved from the battlefield to a graveyard.",
        });
        runtime.Log($"{card.Controller} has a waiting trigger: {ability.Name}");
    }

    private bool IsRegisteredSpellbombDraw(TriggeredAbility ability, string? physicalDefinitionId)
    {
        var id = NihilSpellbombRecipe.DrawDefinitionId(ability);
        return id is not null && (physicalDefinitionId is null || physicalDefinitionId == id)
            && _pool.Find(id) is { } definition && NihilSpellbombRecipe.Accept(_pool, definition)
            && NihilSpellbombRecipe.SupportsDraw(definition, ability);
    }

    private static bool IsSuspendedSpellbombDraw(StackEntry? entry) => entry is { Kind: StackItemKind.TriggeredAbility, Countered: false }
        && entry.Resolution.Ability is TriggeredAbility { Effects: [SpellbombDrawPaymentEffect] }
        && entry.Resolution.SuspendedDecision is not null;

    private static bool IsCommanderSpellbombDrawProgram(StackEntry entry) => IsSuspendedSpellbombDraw(entry)
        && entry.SourceCard == entry.Resolution.Source && entry.Controller == entry.Resolution.Controller
        && entry.Resolution.Targets.Count == 0 && entry.Resolution.PlayerTargets.Count == 0
        && entry.Resolution.StackTargets.Count == 0 && entry.Resolution.ChosenModes.Count == 0;

    // Keep the original payment ID when the draw is parked. Its answer records a paid
    // instruction, not another pending mana question.
    private bool IsPaidSpellbombDraw(MatchState state, StackEntry entry) =>
        IsCommanderSpellbombDrawProgram(entry) && entry.Resolution.Ability is TriggeredAbility ability
        && IsRegisteredSpellbombDraw(ability, state.Cards.TryGet(entry.SourceCard)?.DefinitionId)
        && entry.Resolution.SuspendedDecision is { } payment && state.PaymentAnswer(payment) == true
        && state.FindPendingDecision(payment) is null && !state.PendingPayments.ContainsKey(payment);

    private bool TryGetSpellbombPayment(MatchState state, DecisionRequest request, out StackEntry entry)
    {
        entry = state.Stack.LastOrDefault()!;
        return IsSuspendedSpellbombDraw(entry) && entry.Resolution.Ability is TriggeredAbility ability
            && IsRegisteredSpellbombDraw(ability, state.Cards.TryGet(entry.SourceCard)?.DefinitionId)
            && entry.SourceCard == entry.Resolution.Source && entry.Controller == entry.Resolution.Controller
            && entry.Resolution.Targets.Count == 0 && entry.Resolution.PlayerTargets.Count == 0
            && entry.Resolution.StackTargets.Count == 0 && entry.Resolution.ChosenModes.Count == 0
            && entry.Resolution.SuspendedDecision == request.Id && request.Player == entry.Controller
            && request.AbilityId == SpellbombDrawPaymentEffect.Key(entry.Resolution.Id.Value)
            && request.Kind == DecisionKind.PayMana && request.MinSelections == 1 && request.MaxSelections == 1
            && request.Prompt == SpellbombDrawPaymentEffect.Prompt && !request.RequiresOrdering
            && request.MoveToZone is null && !request.TapOnArrival
            && state.TryGetPlayer(request.Player, out var payer) && !payer.HasLost && state.PaymentAnswer(request.Id) is null
            && state.PendingPayments.TryGetValue(request.Id, out var pending) && pending.Player == request.Player
            && pending.Amount == 1 && pending.ResolutionId == entry.Resolution.Id.Value
            && pending.Description == SpellbombDrawPaymentEffect.Prompt;
    }

    private bool ApplySpellbombPayment(MatchState state, DecisionRequest request, DecisionAnswer answer, IEffectRuntime runtime)
    {
        if (!TryGetSpellbombPayment(state, request, out var entry) || answer.SelectedOptionIds is not [var selected]) return false;
        var paid = selected != DecisionOptions.Decline;
        if (paid)
        {
            var cost = SpellbombDrawPaymentEffect.Cost;
            var payment = MagicMana.PaymentOptions(state, request.Player, cost).SingleOrDefault(p => MagicPayment.PaymentId(p) == selected);
            if (payment is null) return false;
            MagicMana.Pay(state, request.Player, cost, payment, runtime);
        }
        state.TakePayment(request.Id);
        state.RemovePendingDecision(request.Id);
        state.RecordPaymentAnswer(request.Id, paid);
        state.PopStack();
        runtime.Emit(new DecisionMadeEvent(request.Id, request.Player, request.Kind.ToString()));
        ExecuteResolutionEffects(paid ? [new DrawCardsEffect(1)] : [],
            new EffectContext(state, entry.Controller, entry.Resolution, runtime), entry);
        return true;
    }

    private void CompleteDepartedSpellbombPayment(MatchState state, IEffectRuntime runtime)
    {
        var top = state.Stack.LastOrDefault();
        if (top is null || !IsSuspendedSpellbombDraw(top) || !state.Player(top.Controller).HasLost
            || top.Resolution.SuspendedDecision is not { } id || state.FindPendingDecision(id) is not { } request
            || request.Player != top.Controller || request.AbilityId != SpellbombDrawPaymentEffect.Key(top.Resolution.Id.Value)) return;
        // A departed player cannot pay; the resolving trigger ends without a synthetic answer or draw.
        state.TakePayment(id);
        state.RemovePendingDecision(id);
        state.PopStack();
        CompleteResolution(state, top, runtime);
    }

    private static void CaptureSpellbombPaymentQuestion(MatchState state, IDictionary<string, long> counters)
    {
        var top = state.Stack.LastOrDefault();
        if (IsSuspendedSpellbombDraw(top) && top!.Resolution.SuspendedDecision is { } decision)
            counters[SpellbombPaymentCounter] = decision.Value;
    }

    private bool TryValidateSpellbombPaymentSnapshot(MatchSnapshot.SnapshotState state, out string? error)
    {
        error = null;
        var bound = state.ModuleCounters.GetValueOrDefault(SpellbombPaymentCounter);
        if (bound < 0 || state.PendingDecisions.Any(q => q is null)) return InvalidSpellbombPaymentSnapshot(out error);
        var questions = state.PendingDecisions.Where(q => bound > 0 && q.Id == bound
            || SpellbombDrawPaymentEffect.IsQuestion(q.AbilityId) || q.Prompt == SpellbombDrawPaymentEffect.Prompt).ToArray();
        try
        {
            var top = state.Stack.LastOrDefault();
            var entries = new HashSet<long>();
            var suspended = false;
            foreach (var saved in state.Stack)
            {
                if (ParseCardAbility(saved.AbilityJson) is not TriggeredAbility { Effects: [SpellbombDrawPaymentEffect] } ability) continue;
                var physical = state.Cards.Where(c => c.Id == saved.SourceCard).ToArray();
                var plain = ResolutionSerializer.DeserializeResolution(saved.ResolutionJson, JsonSerializerOptions.Default);
                if (physical.Length > 1 || !IsRegisteredSpellbombDraw(ability, physical.SingleOrDefault()?.DefinitionId)
                    || saved.Kind != StackItemKind.TriggeredAbility || plain is null || plain.Id.Value <= 0
                    || plain.Id.Value != saved.Ability || !entries.Add(saved.Ability) || saved.SourceCard <= 0
                    || plain.Source.Value != saved.SourceCard || plain.Controller != saved.Controller
                    || plain.Targets is not { Count: 0 } || plain.PlayerTargets is not { Count: 0 }
                    || plain.StackTargets is not { Count: 0 } || plain.ChosenModes is not { Count: 0 })
                    return InvalidSpellbombPaymentSnapshot(out error);
                if (plain.SuspendedDecisionId is null)
                {
                    // A queued trigger has no payment ID. It also cannot own an already open draw choice.
                    var drawKey = FormattableString.Invariant($"{CommanderDrawReplacementPrefix}{saved.Ability}:");
                    if (state.PendingDecisions.Any(q => q.AbilityId?.StartsWith(drawKey, StringComparison.Ordinal) == true))
                        return InvalidSpellbombPaymentSnapshot(out error);
                    continue;
                }
                if (!ReferenceEquals(saved, top) || saved.Countered || bound <= 0 || plain.SuspendedDecisionId != bound
                    || state.NextDecisionId <= bound || state.PendingDecisions.Count != 1)
                    return InvalidSpellbombPaymentSnapshot(out error);
                var answers = state.PaymentAnswers.Where(a => a is not null && a.DecisionId == bound).ToArray();
                if (answers is [{ Paid: true }])
                {
                    if (questions.Length != 0 || !IsSavedPaidSpellbombDraw(state, saved, ability, plain, bound))
                        return InvalidSpellbombPaymentSnapshot(out error);
                    suspended = true;
                    continue;
                }
                if (questions is not [var q]
                    || q.Id != bound || q.Player != saved.Controller || q.AbilityId != SpellbombDrawPaymentEffect.Key(saved.Ability)
                    || q.Kind != nameof(DecisionKind.PayMana) || q.Prompt != SpellbombDrawPaymentEffect.Prompt
                    || q.MinSelections != 1 || q.MaxSelections != 1 || q.RequiresOrdering || q.MoveToZone is not null || q.TapOnArrival
                    || q.OptionsJson is null || state.PendingPayments is not [var pending] || pending is null
                    || pending.DecisionId != bound || pending.Player != q.Player.Value || pending.Amount != 1
                    || pending.ResolutionId != saved.Ability || pending.Description != SpellbombDrawPaymentEffect.Prompt
                    || state.PaymentAnswers.Any(a => a is null || a.DecisionId == bound))
                    return InvalidSpellbombPaymentSnapshot(out error);
                var payers = state.Players.Where(player => player.Id == q.Player.Value && !player.HasLost).ToArray();
                if (payers is not [var payer] || payer.Resources is null) return InvalidSpellbombPaymentSnapshot(out error);
                var projected = new MatchState();
                var projection = projected.RegisterPlayer(q.Player, payer.DisplayName, payer.StartingLife);
                foreach (var (key, amount) in payer.Resources) projection.Resources.Set(key, amount);
                var options = JsonSerializer.Deserialize<DecisionOption[]>(q.OptionsJson);
                if (options is null || !options.SequenceEqual(SpellbombDrawPaymentEffect.Options(projected, q.Player)))
                    return InvalidSpellbombPaymentSnapshot(out error);
                suspended = true;
            }
            if (!suspended && (bound != 0 || questions.Length != 0 || state.PendingPayments.Any(p => p is not null
                && (entries.Contains(p.ResolutionId) || p.Description == SpellbombDrawPaymentEffect.Prompt))))
                return InvalidSpellbombPaymentSnapshot(out error);
        }
        catch (Exception exception) when (exception is JsonException or ArgumentException)
        {
            return InvalidSpellbombPaymentSnapshot(out error);
        }
        return true;
    }

    private bool IsSavedPaidSpellbombDraw(MatchSnapshot.SnapshotState state, MatchSnapshot.SnapshotStackEntry saved,
        TriggeredAbility ability, ResolutionSerializer.PlainResolution plain, long payment)
    {
        var q = state.PendingDecisions[0];
        if (Commander is null || q.Player != saved.Controller || q.Id <= payment || state.NextDecisionId <= q.Id
            || q.Kind != nameof(DecisionKind.YesNo) || q.Prompt != CommanderHandReplacementPrompt
            || q.MinSelections != 1 || q.MaxSelections != 1 || q.RequiresOrdering || q.MoveToZone is not null || q.TapOnArrival
            || q.OptionsJson is null || state.PendingPayments.Count != 0
            || !state.Players.Any(p => p.Id == q.Player.Value && !p.HasLost) || !state.TurnOrder.Contains(q.Player.Value))
            return false;
        var resolution = new AbilityResolution(plain.Id, ability, plain.Source, plain.Controller, plain.Targets,
            plain.ChosenModes, plain.StackTargets, plain.PlayerTargets);
        resolution.SuspendForDecision(new DecisionId(payment));
        var entry = new StackEntry(new StackItemId(saved.Id), plain.Source, plain.Id, saved.Description,
            saved.Controller, resolution, saved.Kind);
        var options = JsonSerializer.Deserialize<DecisionOption[]>(q.OptionsJson);
        if (options is null) return false;
        var request = new DecisionRequest(new DecisionId(q.Id), q.Player, DecisionKind.YesNo, q.Prompt,
            options, q.MinSelections, q.MaxSelections, q.AbilityId);
        // The live continuation reads one canonical library; another slot or an ambiguous row cannot stand in for it.
        var library = ZoneId.Of(ZoneKind.Library, q.Player);
        var libraryRows = state.Zones.Where(z => new ZoneId(z.Kind, z.Owner, z.Slot) == library).Take(2).ToArray();
        return TryReadCommanderDrawReplacement(entry, request, out var card, out var move, out _, out _, out _)
            && options.SequenceEqual(CommanderDrawReplacementOptions(card))
            && state.ModuleCounters.GetValueOrDefault(CommanderSourceCounterKey(card)) == 1
            && state.ModuleCounters.GetValueOrDefault(CommanderReturnStateKey(card, "move")) == move
            && libraryRows is [var zone] && zone.Order?.FirstOrDefault() == card.Value
            && state.Cards.Any(c => c.Id == card.Value && c.Owner == q.Player && c.Zone == library);
    }

    private static bool InvalidSpellbombPaymentSnapshot(out string? error)
    {
        error = "The Magic snapshot contains an invalid Nihil Spellbomb payment binding.";
        return false;
    }
}
