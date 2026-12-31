// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using System.Globalization;
using System.Text.Json;
using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

internal static class DelayedUpkeepDraw
{
    internal const string Kind = "magic.next-upkeep-draw";
    internal const string Counter = "magic.next-upkeep-draw.count";
    internal const string OrderCounter = "magic.next-upkeep-draw.order-question";
    private const string Prefix = Kind + ":";
    internal static bool IsTagged(DelayedEffect effect) => effect.Kind == Kind || effect.Detail?.StartsWith(Prefix, StringComparison.Ordinal) == true;
    internal static DelayedEffect Create(MatchState state, PlayerId controller, CardInstanceId source, int amount)
    {
        if (source.Value <= 0 || controller.Value < 0 || amount <= 0) throw new InvalidOperationException("A delayed draw requires its captured spell source and controller.");
        return new DelayedEffect(nameof(MagicPhase.Upkeep), checked(state.TurnNumber + 1), Kind, amount,
            FormattableString.Invariant($"{Prefix}{source.Value}:{controller.Value}:{state.TurnNumber}"));
    }
    internal static bool TryRead(DelayedEffect effect, int owner, out CardInstanceId source, out int created)
    {
        source = default; created = 0;
        if (effect.Kind != Kind || effect.Step != nameof(MagicPhase.Upkeep) || effect.Amount != 1
            || effect.Detail is null || !effect.Detail.StartsWith(Prefix, StringComparison.Ordinal)) return false;
        var parts = effect.Detail[Prefix.Length..].Split(':');
        if (parts.Length != 3 || !long.TryParse(parts[0], NumberStyles.None, CultureInfo.InvariantCulture, out var id) || id <= 0
            || !int.TryParse(parts[1], NumberStyles.None, CultureInfo.InvariantCulture, out var controller) || controller != owner || controller < 0
            || !int.TryParse(parts[2], NumberStyles.None, CultureInfo.InvariantCulture, out created) || created < 0
            || effect.OnTurnNumber != (long)created + 1
            || effect.Detail != FormattableString.Invariant($"{Prefix}{id}:{controller}:{created}")) return false;
        source = new CardInstanceId(id); return true;
    }
}

public sealed partial class MagicRules
{
    private void CollectDelayedDrawTriggers(MatchState state, IEffectRuntime runtime, string phase)
    {
        if (phase != nameof(MagicPhase.Upkeep)) return;
        foreach (var player in state.Players)
        {
            if (player.HasLost) { player.Delayed.RemoveAll(DelayedUpkeepDraw.IsTagged); continue; }
            foreach (var effect in player.Delayed.Where(effect => effect.Kind == DelayedUpkeepDraw.Kind && effect.OnTurnNumber == state.TurnNumber).ToArray())
            {
                // The record is the delayed trigger a resolving draw instruction created (CR 603.7a); its program is the same draw
                // whichever card created it (a cantrip, a mode of a charm, a target player's draw). Asking the source card for a
                // registered program of its own threw for every card but the cantrips.
                if (!DelayedUpkeepDraw.TryRead(effect, player.Id.Value, out var source, out _)
                    || state.Cards.TryGet(source) is null)
                    throw new InvalidOperationException("A delayed draw no longer has its registered source program.");
                var ability = _pool.FindRegisteredStackAbility(state.Cards.GetDefinition(source).Id + NextUpkeepCantripRecipe.TriggerSuffix,
                    NextUpkeepCantripRecipe.DrawText) as TriggeredAbility ?? NextUpkeepCantripRecipe.Trigger(state.Cards.GetDefinition(source));
                player.Delayed.Remove(effect);
                _waitingTriggers.Add(new TriggerEngine.Pending {
                    Id = FormattableString.Invariant($"{ability.Trigger}:{source}:{_triggers.NextSequence++}"),
                    Ability = ability, Source = source, Controller = player.Id, Reason = "the beginning of the next turn's upkeep" });
                runtime.Log($"{player.Id} has a waiting trigger: {ability.Name}");
            }
        }
    }

    private bool TryValidateDelayedDrawSnapshot(MatchSnapshot.SnapshotState state, out string? error)
    {
        error = null;
        if (!TryReadEntryTriggerCounters(state.ModuleCounters, out _, out var waiting, out error)) return false;
        var delayedWaiting = waiting.Where(pending => pending.Ability.Id.EndsWith(NextUpkeepCantripRecipe.TriggerSuffix, StringComparison.Ordinal)).ToArray();
        foreach (var pending in delayedWaiting)
        {
            // Waiting triggers have left the future records but are not stack objects yet.
            // Bind this third serialized form before Core mutates the restore destination.
            var sources = state.Cards.Where(card => card.Id == pending.Source.Value).ToArray();
            if (sources.Length != 1 || _pool.Find(sources[0].DefinitionId) is not { } definition
                || !NextUpkeepCantripRecipe.IsDelayedTrigger(definition, pending.Ability)
                || pending.Targets.Count != 0 || pending.EventSubjects.Count != 0 || pending.TargetDecisionId is not null
                || !state.Players.Any(player => player.Id == pending.Controller.Value && !player.HasLost)
                || !state.TurnOrder.Contains(pending.Controller.Value))
            { error = "The snapshot contains an inconsistent waiting delayed-draw trigger."; return false; }
        }
        if (!TryValidateWaitingTriggerOrder(state, waiting, delayedWaiting.Length != 0, DelayedUpkeepDraw.OrderCounter, out error)) return false;
        if (state.Players.Any(player => player.Delayed is null))
        { error = "The snapshot contains a null delayed-effect list."; return false; }
        var records = state.Players.SelectMany(player => player.Delayed.Where(DelayedUpkeepDraw.IsTagged).Select(effect => (Player: player, Effect: effect))).ToArray();
        state.ModuleCounters.TryGetValue(DelayedUpkeepDraw.Counter, out var count);
        if (count < 0 || count != records.Length) { error = "The snapshot contains inconsistent delayed-draw records."; return false; }
        foreach (var (player, effect) in records)
        {
            if (!DelayedUpkeepDraw.TryRead(effect, player.Id, out var source, out var created)
                || created > state.TurnNumber || effect.OnTurnNumber < state.TurnNumber
                || effect.OnTurnNumber == state.TurnNumber && state.Phase != nameof(MagicPhase.Untap)
                || state.Cards.FirstOrDefault(card => card.Id == source.Value) is not { } card
                || _pool.Find(card.DefinitionId) is not { } definition
                || _pool.FindRegisteredStackAbility(definition.Id + NextUpkeepCantripRecipe.TriggerSuffix, NextUpkeepCantripRecipe.DrawText) is not TriggeredAbility)
            { error = "The snapshot contains invalid captured delayed-draw data."; return false; }
        }
        foreach (var entry in state.Stack)
        {
            if (ParseCardAbility(entry.AbilityJson) is not TriggeredAbility ability || !ability.Id.EndsWith(NextUpkeepCantripRecipe.TriggerSuffix, StringComparison.Ordinal)) continue;
            try
            {
                var plain = ResolutionSerializer.DeserializeResolution(entry.ResolutionJson, JsonSerializerOptions.Default);
                var source = state.Cards.FirstOrDefault(card => card.Id == entry.SourceCard);
                var definition = source is null ? null : _pool.Find(source.DefinitionId);
                if (entry.Kind != StackItemKind.TriggeredAbility || definition is null || !NextUpkeepCantripRecipe.IsDelayedTrigger(definition, ability)
                    || plain is null || plain.Id.Value != entry.Ability || plain.Source.Value != entry.SourceCard || plain.Controller != entry.Controller
                    || plain.Targets is not { Count: 0 } || plain.StackTargets is not { Count: 0 } || plain.PlayerTargets is not { Count: 0 }
                    || plain.ChosenModes is not { Count: 0 } || plain.SuspendedDecisionId is not null)
                { error = "The snapshot contains an inconsistent delayed-draw stack object."; return false; }
            }
            catch (JsonException) { error = "The snapshot contains unreadable delayed-draw stack data."; return false; }
        }
        return true;
    }

    private bool TryValidateWaitingTriggerOrder(MatchSnapshot.SnapshotState state, IReadOnlyList<TriggerEngine.Pending> waiting,
        bool hasFamilyTrigger, string orderCounter, out string? error)
    {
        error = orderCounter == DelayedUpkeepDraw.OrderCounter
            ? "The snapshot contains an inconsistent waiting delayed-draw trigger-order question."
            : "The snapshot contains an inconsistent waiting Basilisk trigger-order question.";
        var hasBinding = state.ModuleCounters.TryGetValue(orderCounter, out var bound);
        if (bound < 0 || bound > 0 && !hasFamilyTrigger) return false;
        if (!hasFamilyTrigger) { error = null; return true; }
        var questions = state.PendingDecisions.Where(question => bound > 0 && question.Id == bound || question.AbilityId == EntryTriggerOrderAbility
            || question.Prompt == EntryTriggerOrderPrompt || question.Prompt == BeginningStepTriggerOrderPrompt).ToArray();
        if (questions.Length == 0 && bound == 0) { error = null; return true; }
        if (questions.Length != 1 || state.PendingDecisions.Count != 1) return false;
        var question = questions[0];
        // Legacy saves lack this additive counter but still need their complete registered question.
        if (question.Id <= 0 || hasBinding && question.Id != bound
            || question.AbilityId != EntryTriggerOrderAbility || question.Kind != nameof(DecisionKind.OrderCards)
            || !question.RequiresOrdering || question.MoveToZone is not null || question.TapOnArrival || question.OptionsJson is null) return false;
        // A live order question exists only after the complete waiting batch passed automatic placement checks.
        foreach (var pending in waiting)
        {
            var sources = state.Cards.Where(card => card.Id == pending.Source.Value).ToArray();
            if (sources.Length > 1 || !IsSupportedAutomaticTrigger(pending, sources.SingleOrDefault()?.DefinitionId, snapshot: state)
                || !state.Players.Any(player => player.Id == pending.Controller.Value && !player.HasLost)
                || !state.TurnOrder.Contains(pending.Controller.Value)) return false;
        }
        var first = state.TurnOrder.SkipWhile(player => player != state.ActivePlayer.Value)
            .Concat(state.TurnOrder.TakeWhile(player => player != state.ActivePlayer.Value))
            .FirstOrDefault(player => waiting.Any(pending => pending.Controller.Value == player), -1);
        var batch = waiting.Where(pending => pending.Controller == question.Player).ToArray();
        if (first != question.Player.Value || batch.Length < 2 || batch.Any(pending => pending.PlacementOrder.HasValue)
            || question.Prompt != TriggerOrderPrompt(batch)
            || question.MinSelections != batch.Length || question.MaxSelections != batch.Length) return false;
        try
        {
            var options = JsonSerializer.Deserialize<DecisionOption[]>(question.OptionsJson);
            if (options is null || options.Length != batch.Length || options.Any(option => option is null)
                || options.Select(option => option.Id).Distinct(StringComparer.Ordinal).Count() != batch.Length
                || options.Any(option => !option.Enabled || option.Amount != 0 || option.Group is not null
                    || !batch.Any(pending => pending.Id == option.Id && pending.Source == option.Card && pending.Ability.Name == option.Label))) return false;
        }
        catch (JsonException) { return false; }
        error = null; return true;
    }

    private bool TryValidateSavedTriggerOrder(MatchSnapshot.SnapshotState state, IReadOnlyList<TriggerEngine.Pending> waiting,
        bool hasBoundTriggers, string orderCounter, string orderError, out string? error)
    {
        if (!TryValidateWaitingTriggerOrder(state, waiting, hasBoundTriggers, orderCounter, out error))
        {
            error = orderError;
            return false;
        }
        return true;
    }
}
