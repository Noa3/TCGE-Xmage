// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using System.Text.Json;
using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

public sealed partial class MagicRules
{
    private static bool IsTargetedMassDestructionProgram(ICardAbility? ability) => ability is
        { Targets: [TargetSpec], Effects: [DestroySameNameEffect]
            or [FilteredPermanentSweepEffect { Restriction: PermanentSweepRestriction.CreaturesWithPowerGreaterThanTarget }] };

    private static bool IsMassDestructionOrderProgram(StackItemKind kind, ICardAbility? ability) =>
        kind == StackItemKind.ActivatedAbility ? NevinyrralsDiskRecipe.Source(ability) is not null
        : kind == StackItemKind.Spell && (IsTargetedMassDestructionProgram(ability) || ability is { Targets.Count: 0, Effects:
            [SweepCreaturesEffect { Mode: BoardSweepMode.Destroy } or SweepTypedPermanentsEffect
                or SweepSubtypePermanentsEffect or FilteredPermanentSweepEffect or HandWheelEffect] });

    private const string TargetedMassDestructionPrefix = "magic.targeted-mass-destruction:";

    private static string TargetedMassDestructionKey(AbilityInstanceId resolution, CardInstanceId target) =>
        FormattableString.Invariant($"{TargetedMassDestructionPrefix}{resolution.Value}:{target.Value}");

    private static void CaptureTargetedMassDestructionPhases(MatchState state, IDictionary<string, long> counters)
    {
        foreach (var entry in state.Stack)
            if (IsTargetedMassDestructionProgram(entry.Resolution.Ability) && entry.Resolution.Targets is [var target])
                counters.Add(TargetedMassDestructionKey(entry.Resolution.Id, target), entry.Resolution.SuspendedDecision?.Value ?? 0);
    }

    private static bool HasValidTargetedMassDestructionPhase(MatchSnapshot.SnapshotState state,
        ResolutionSerializer.PlainResolution resolution) => resolution.Targets is [{ Value: > 0 } target]
        && target.Value < state.NextCardId
        && state.ModuleCounters.TryGetValue(TargetedMassDestructionKey(resolution.Id, target), out var phase)
        && phase == (resolution.SuspendedDecisionId ?? 0)
        && (resolution.SuspendedDecisionId is null
            ? state.ModuleCounters.GetValueOrDefault(GraveyardOrderResolution) != resolution.Id.Value
            : state.ModuleCounters.GetValueOrDefault(GraveyardOrderResolution) == resolution.Id.Value);

    private static string? TerminalGraveyardOrderAbility(StackItemKind kind, ICardAbility? ability) =>
        IsMassDestructionOrderProgram(kind, ability) ? MassDestructionOrderAbility
        : IsTerminalTargetPlayerDiscardSpell(kind, ability) ? TargetDiscardGraveyardOrderAbility
        : kind != StackItemKind.TriggeredAbility ? null
        : EntrySelfMillRecipe.Source(ability) is not null ? EntrySelfMillGraveyardOrderAbility
        : EntryPlayerMillRecipe.Source(ability) is not null ? EntryPlayerMillGraveyardOrderAbility : null;

    private void ExecuteMassDestructionOrderProgram(IEffect effect, EffectContext context, StackEntry entry)
    {
        // CR 404.3: the instruction is one event for ordering, not a group with a subsequently
        // detached Aura, the resolving spell itself, or survivors of destruction replacement.
        if (entry.Kind == StackItemKind.ActivatedAbility) MarkDiskSweep(entry.Resolution.Id);
        var state = context.State;
        // A hand wheel orders what arrives from hands; every other program orders what leaves the battlefield.
        var before = (effect is HandWheelEffect
            ? state.Players.SelectMany(player => state.Cards.InZone(ZoneId.Of(ZoneKind.Hand, player.Id)))
            : state.Battlefields).Select(card => (card.Id, card.Owner)).ToArray();
        WithSweepDepartureSources(state, () => WithDeathObservationBatch(state, () =>
        {
            using (BeginEggLandBatch(state))
            {
                if (effect is FilteredPermanentSweepEffect { Restriction: PermanentSweepRestriction.NonCommanderCreaturesOrPlaneswalkers } sweep)
                    sweep.Resolve(context, Commander);
                else
                    EffectExecutor.Execute(effect, context);
            }
        }));
        RecordGraveyardArrivals(state, before);
        CompleteOrParkGraveyardOrder(context, entry);
    }

    private void CompleteOrParkGraveyardOrder(EffectContext context, StackEntry entry)
    {
        var state = context.State;
        if (_graveyardOrders.Count == 0)
        {
            CompleteResolution(state, entry, context.Runtime);
            return;
        }
        _graveyardOrderResolution = entry.Resolution.Id.Value;
        state.PushStack(entry);
        ContinueGraveyardOrders(state, context.Runtime);
    }

    private bool TryValidateTerminalGraveyardOrderSnapshot(MatchSnapshot.SnapshotState state, DecisionId? question,
        IReadOnlyDictionary<PlayerId, CardInstanceId[]> groups, out string abilityId)
    {
        abilityId = GraveyardOrderAbility;
        var marked = state.ModuleCounters.TryGetValue(GraveyardOrderResolution, out var resolutionId);
        if (marked && (resolutionId <= 0 || question is null || state.PendingDecisions.Count != 1)) return false;
        var targetedKeys = state.ModuleCounters.Keys.Where(key => key.StartsWith(TargetedMassDestructionPrefix, StringComparison.Ordinal))
            .ToHashSet(StringComparer.Ordinal);
        var found = false;
        try
        {
            foreach (var entry in state.Stack)
            {
                if (entry.Kind is not (StackItemKind.Spell or StackItemKind.TriggeredAbility or StackItemKind.ActivatedAbility)) continue;
                var mill = entry.Kind == StackItemKind.TriggeredAbility ? ParseCardAbility(entry.AbilityJson) as TriggeredAbility : null;
                var millSource = EntrySelfMillRecipe.Source(mill);
                var playerMillSource = EntryPlayerMillRecipe.Source(mill);
                if (entry.Kind == StackItemKind.TriggeredAbility && millSource is null && playerMillSource is null) continue;
                var plain = ResolutionSerializer.DeserializeResolution(entry.ResolutionJson, JsonSerializerOptions.Default);
                var suspended = plain?.SuspendedDecisionId;
                var targetedSweep = entry.Kind == StackItemKind.Spell && IsTargetedMassDestructionProgram(ParseCardAbility(entry.AbilityJson));
                if (targetedSweep && (plain?.Targets is not [var chosen] || !targetedKeys.Remove(TargetedMassDestructionKey(plain.Id, chosen))))
                    return false;
                var millRecipient = entry.Controller;
                if (millSource is not null && (plain is not { Targets.Count: 0, StackTargets.Count: 0, PlayerTargets.Count: 0, ChosenModes.Count: 0 }
                    || plain.Id.Value != entry.Ability || plain.Source.Value != entry.SourceCard || plain.Controller != entry.Controller
                    || state.PendingPayments.Any(payment => payment.ResolutionId == entry.Ability)
                    || !ValidSavedEntrySelfMillSource(state, millSource, mill!, entry.SourceCard, entry.Controller))) return false;
                if (playerMillSource is not null)
                {
                    if (plain is not { Targets.Count: 0, StackTargets.Count: 0, PlayerTargets: [var target], ChosenModes.Count: 0 }
                        || plain.Id.Value != entry.Ability || plain.Source.Value != entry.SourceCard || plain.Controller != entry.Controller
                        || state.PendingPayments.Any(payment => payment.ResolutionId == entry.Ability)
                        || !state.Players.Any(player => player.Id == target.Value)
                        || mill!.Targets[0] is PlayerTargetSpec { OpponentsOnly: true }
                            && (target == entry.Controller || Teams.Any(team => team.Contains(entry.Controller) && team.Contains(target)))
                        || !ValidSavedEntryMillSource(state, playerMillSource, mill, entry.SourceCard, entry.Controller, playerTargeted: true)) return false;
                    millRecipient = target;
                }
                if (suspended is null && (!marked || resolutionId != entry.Ability)) continue;
                var ability = mill ?? ParseCardAbility(entry.AbilityJson);
                if (BalanceRecipe.IsProgram(ability))
                {
                    if (!marked || resolutionId != entry.Ability) continue; // A selection is not an order.
                    if (found || state.PendingDecisions is not [var balance] || !IsBalanceOrder(balance.AbilityId)) return false;
                    abilityId = balance.AbilityId!; // Balance's validator checks the exact phase and arrivals.
                    found = true;
                    continue;
                }
                if (TerminalGraveyardOrderAbility(entry.Kind, ability) is not { } protocol) continue;
                if (found || !marked || !ReferenceEquals(entry, state.Stack.LastOrDefault()) || entry.Countered
                    || entry.Ability != resolutionId || plain is null || plain.Id.Value != resolutionId
                    || plain.Source.Value != entry.SourceCard || plain.Controller != entry.Controller
                    || plain.Targets?.Count != (targetedSweep ? 1 : 0)
                    || plain.StackTargets is not { Count: 0 } || plain.ChosenModes is not { Count: 0 }
                    || suspended != question?.Value) return false;
                if (protocol == TargetDiscardGraveyardOrderAbility)
                {
                    if (plain.PlayerTargets is not [var recipient] || state.PendingDecisions is not [var q]
                        || q.Player != recipient || q.MinSelections > ((DiscardEffect)ability!.Effects[0]).Count) return false;
                }
                else if (playerMillSource is null && plain.PlayerTargets is not { Count: 0 }) return false;
                if (millSource is not null || playerMillSource is not null)
                {
                    var library = state.Zones.SingleOrDefault(zone => zone.Kind == ZoneKind.Library && zone.Owner == millRecipient);
                    var count = mill!.Effects[0] is EntrySelfMillEffect self ? self.Count : ((EntryPlayerMillEffect)mill.Effects[0]).Count;
                    if (library is null || groups.Count != 1 || !groups.TryGetValue(millRecipient, out var milled)
                        || milled.Length != Math.Min(count, milled.Length + (long)library.Order.Count)) return false;
                    found = true;
                    abilityId = protocol;
                    continue;
                }
                if (entry.Kind == StackItemKind.ActivatedAbility)
                {
                    // The Disk activation preflight binds its original source and execution phase.
                    found = true;
                    abilityId = protocol;
                    continue;
                }
                var source = state.Cards.SingleOrDefault(card => card.Id == entry.SourceCard);
                if (source is not { Zone.Kind: ZoneKind.Stack } || _pool.Find(source.DefinitionId) is not { } definition)
                    return false;
                var registered = _pool.AsSpellAbility(definition);
                if (TerminalGraveyardOrderAbility(entry.Kind, registered) != protocol || ability!.Id != registered.Id
                    || ability.Effects[0].Id != registered.Effects[0].Id) return false;
                found = true;
                abilityId = protocol;
            }
        }
        catch (Exception error) when (error is JsonException or ArgumentException or InvalidOperationException)
        { return false; }
        return marked == found && targetedKeys.Count == 0;
    }

    private bool ValidSavedEntrySelfMillSource(MatchSnapshot.SnapshotState state, string id, TriggeredAbility ability,
        long source, PlayerId controller) => ValidSavedEntryMillSource(state, id, ability, source, controller, playerTargeted: false);

    private bool ValidSavedEntryMillSource(MatchSnapshot.SnapshotState state, string id, TriggeredAbility ability,
        long source, PlayerId controller, bool playerTargeted) => source > 0 && _pool.Find(id) is { } definition
        && (playerTargeted ? EntryPlayerMillRecipe.Supports(definition, ability) && EntryPlayerMillRecipe.Accept(_pool, definition)
                          : EntrySelfMillRecipe.Supports(definition, ability) && EntrySelfMillRecipe.Accept(_pool, definition))
        && state.Players.Any(player => player.Id == controller.Value && !player.HasLost) && state.TurnOrder.Contains(controller.Value)
        && (HasSavedEntrySource(state, source, id)
            || state.Players.Any(player => player.HasLost) && state.Cards.All(card => card.Id != source));
}
