// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using System.Text.Json;
using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

public sealed partial class MagicRules
{
    private const string BlackViseUpkeepPrefix = "magic.black-vise.upkeep-trigger:";
    private const string BlackViseOrderCounter = "magic.black-vise.upkeep-order";
    private const string BlackViseUpkeepSnapshotError = "The Magic snapshot contains an invalid Black Vise upkeep trigger.";

    private static string ViseWaitingKey(TriggerEngine.Pending pending) => FormattableString.Invariant(
        $"{BlackViseUpkeepPrefix}waiting:{pending.Id}:{pending.Controller.Value}:{pending.EventController?.Player.Value}");

    private static string ViseStackedKey(long stackId, long abilityId, long source, PlayerId controller, EventController? recipient) =>
        FormattableString.Invariant($"{BlackViseUpkeepPrefix}stack:{stackId}:{abilityId}:{source}:{controller.Value}:{recipient?.Player.Value}");

    private void CaptureBlackViseUpkeep(MatchState state, IDictionary<string, long> counters)
    {
        // Bind the historical recipient separately from the editable trigger row and from the
        // artifact's current entry choice. The latter can disappear or change before resolution.
        var hasWaiting = false;
        for (var index = 0; index < _waitingTriggers.Count; index++)
        {
            var pending = _waitingTriggers[index];
            if (!BlackViseRecipe.IsTrigger(pending.Ability)) continue;
            counters[ViseWaitingKey(pending)] = index;
            hasWaiting = true;
        }
        if (hasWaiting)
            counters[BlackViseOrderCounter] = state.PendingDecisions.FirstOrDefault(question => question.AbilityId == EntryTriggerOrderAbility)?.Id.Value ?? 0;

        for (var index = 0; index < state.Stack.Count; index++)
        {
            var entry = state.Stack[index];
            if (!BlackViseRecipe.IsTrigger(entry.Resolution.Ability)) continue;
            counters[ViseStackedKey(entry.Id.Value, entry.Ability.Value, entry.SourceCard.Value, entry.Controller, entry.Resolution.EventController)] = index;
        }
    }

    private bool TryValidateBlackViseUpkeep(MatchSnapshot.SnapshotState state, IReadOnlyList<TriggerEngine.Pending> waiting, out string? error)
    {
        error = BlackViseUpkeepSnapshotError;
        var unmatched = state.ModuleCounters.Keys.Where(key => key.StartsWith(BlackViseUpkeepPrefix, StringComparison.Ordinal))
            .ToHashSet(StringComparer.Ordinal);
        bool Consume(string key, int index) => unmatched.Remove(key) && state.ModuleCounters[key] == index;
        bool Valid(TriggeredAbility ability, long source, PlayerId controller, EventController? recipient) =>
            source > 0 && source < state.NextCardId
            && BlackViseRecipe.TriggerSource(ability) is { } definitionId
            && _pool.Find(definitionId) is { } definition && BlackViseRecipe.Supports(definition, ability)
            && (HasSavedEntrySource(state, source, definitionId)
                || HasSavedEntryDeparture(state, source, definitionId, controller) && !state.Zones.Any(zone => zone.Order.Contains(source)))
            && state.TurnOrder.Contains(controller.Value)
            && state.Players.Count(player => player.Id == controller.Value && !player.HasLost) == 1
            && BlackViseRecipe.ValidRecipient(recipient) && state.Players.Count(player => player.Id == recipient!.Player.Value) == 1;

        var hasWaiting = false;
        for (var index = 0; index < waiting.Count; index++)
        {
            var pending = waiting[index];
            if (!BlackViseRecipe.IsTrigger(pending.Ability)) continue;
            if (pending.EventSubjects.Count != 0 || pending.TargetDecisionId is not null
                || !Valid(pending.Ability, pending.Source.Value, pending.Controller, pending.EventController)
                || !Consume(ViseWaitingKey(pending), index)) return false;
            hasWaiting = true;
        }
        try
        {
            for (var index = 0; index < state.Stack.Count; index++)
            {
                var entry = state.Stack[index];
                if (ParseCardAbility(entry.AbilityJson) is not TriggeredAbility ability || !BlackViseRecipe.IsTrigger(ability)) continue;
                var saved = ResolutionSerializer.DeserializeResolution(entry.ResolutionJson, JsonSerializerOptions.Default);
                if (entry.Kind != StackItemKind.TriggeredAbility || entry.Id <= 0 || entry.Ability <= 0
                    || saved is not { Targets.Count: 0, StackTargets.Count: 0, PlayerTargets.Count: 0, ChosenModes.Count: 0,
                        TriggerObject: null, SuspendedDecisionId: null }
                    || saved.Id.Value != entry.Ability || saved.Source.Value != entry.SourceCard || saved.Controller != entry.Controller
                    || state.PendingPayments.Any(payment => payment.ResolutionId == entry.Ability)
                    || !Valid(ability, entry.SourceCard, entry.Controller, saved.EventController)
                    || !Consume(ViseStackedKey(entry.Id, entry.Ability, entry.SourceCard, entry.Controller, saved.EventController), index)) return false;
            }
        }
        catch (JsonException) { return false; }
        if (unmatched.Count != 0) return false;

        const string orderError = "The snapshot contains an inconsistent waiting Black Vise trigger-order question.";
        if (hasWaiting != state.ModuleCounters.ContainsKey(BlackViseOrderCounter)) { error = orderError; return false; }
        return TryValidateSavedTriggerOrder(state, waiting, hasWaiting, BlackViseOrderCounter, orderError, out error);
    }
}
