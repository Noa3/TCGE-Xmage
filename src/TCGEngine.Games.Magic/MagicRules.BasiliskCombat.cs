// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using System.Text.Json;
using System.Text.Json.Serialization;
using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

public sealed partial class MagicCombatContext
{
    // The block event outlives reciprocal combat links, and the physical card ID can be reused.
    [JsonInclude, JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    internal List<BasiliskBlockBinding>? BasiliskBlocks { get; set; }
}

// Exactly one of PendingId / ResolutionId identifies a queued trigger; neither means the
// initial trigger resolved and registered a one-shot delay for this combat.
internal sealed record BasiliskBlockBinding(long Source, int SourceOwner, string Printing, int Controller,
    long Counterpart, int CounterpartOwner, long Incarnation, string? PendingId, long? ResolutionId);

public sealed partial class MagicRules
{
    private const string BasiliskCount = "magic.basilisk-combat.count";
    private const string BasiliskOrder = "magic.basilisk-combat.order";
    private const string BasiliskBindingPrefix = "magic.basilisk-combat.bindings:";

    // An independent structural receipt, not authentication: binds the original pairs,
    // pending/resolution identities, and substep without relying on mutable BlockedBy links.
    private static string BasiliskBindingKey(MagicCombatContext combat) =>
        BasiliskBindingPrefix + JsonSerializer.Serialize(combat.BasiliskBlocks ?? []);
    private const string BasiliskBlockReason = "a qualifying creature blocked or became blocked";
    private const string BasiliskEndReason = "the beginning of end of combat";

    private void CollectBasiliskBlocks(MatchState state, MagicCombatContext combat, IEffectRuntime runtime)
    {
        foreach (var attackerId in combat.Attackers)
        {
            if (state.Cards.TryGet(attackerId) is not { Zone.Kind: ZoneKind.Battlefield } attacker) continue;
            foreach (var blockerId in attacker.BlockedBy.Distinct())
            {
                if (state.Cards.TryGet(blockerId) is not { Zone.Kind: ZoneKind.Battlefield } blocker
                    || !blocker.BlockedBy.Contains(attackerId)) continue;
                Collect(attacker, blocker);
                Collect(blocker, attacker);
            }
        }

        void Collect(CardInstance source, CardInstance counterpart)
        {
            if (source.IsFaceDown || _pool.Find(source.DefinitionId) is not { } definition
                || !BasiliskCombatRecipe.IsCandidate(definition.Name, definition.SetCode)
                || _pool.GetAbilities(definition) is not [TriggeredAbility ability]
                || !BasiliskCombatRecipe.Supports(definition, ability)
                || !HasCurrentType(state, counterpart.Id, MagicCardTypes.Creature)
                || HasCurrentSubtype(state, counterpart.Id, "Wall")) return;

            var pending = QueueBasiliskTrigger(runtime, ability, source.Id, source.Controller, BasiliskBlockReason);
            (combat.BasiliskBlocks ??= []).Add(new(source.Id.Value, source.Owner.Value, definition.Id, source.Controller.Value,
                counterpart.Id.Value, counterpart.Owner.Value, IncarnationOf(counterpart.Id), pending.Id, null));
        }
    }

    private TriggerEngine.Pending QueueBasiliskTrigger(IEffectRuntime runtime, TriggeredAbility ability,
        CardInstanceId source, PlayerId controller, string reason)
    {
        var pending = new TriggerEngine.Pending
        {
            Id = FormattableString.Invariant($"{ability.Trigger}:{source}:{_triggers.NextSequence++}"),
            Ability = ability, Source = source, Controller = controller, Reason = reason,
        };
        _waitingTriggers.Add(pending);
        runtime.Log($"{controller} has a waiting trigger: {ability.Name}");
        return pending;
    }

    private void BindStackedBasilisk(MatchState state, TriggerEngine.Pending pending, AbilityInstanceId resolution)
    {
        if (pending.Ability.Effects is not [BasiliskCombatRecipe.Instruction]) return;
        var bindings = (state.PhaseContext as MagicCombatContext)?.BasiliskBlocks;
        var index = bindings?.FindIndex(binding => binding.PendingId == pending.Id) ?? -1;
        if (index < 0) throw new InvalidOperationException("The Basilisk trigger has no block binding.");
        bindings![index] = bindings[index] with { PendingId = null, ResolutionId = resolution.Value };
    }

    private bool TryResolveBasilisk(MatchState state, StackEntry entry, IEffectRuntime runtime)
    {
        if (entry.Resolution.Ability.Effects is not [BasiliskCombatRecipe.Instruction instruction]) return false;
        var bindings = (state.PhaseContext as MagicCombatContext)?.BasiliskBlocks;
        var index = bindings?.FindIndex(binding => binding.ResolutionId == entry.Resolution.Id.Value) ?? -1;
        if (index < 0) throw new InvalidOperationException("The Basilisk resolution has no block binding.");
        var binding = bindings![index];
        IEffect[] effects = [];
        if (!instruction.Delayed)
            bindings[index] = binding with { ResolutionId = null };
        else
        {
            bindings.RemoveAt(index);
            var counterpart = new CardInstanceId(binding.Counterpart);
            // CR 603.7c: refer to the original object, without retargeting or rechecking its characteristics.
            if (state.Cards.TryGet(counterpart) is { Zone.Kind: ZoneKind.Battlefield }
                && IncarnationOf(counterpart) == binding.Incarnation)
                effects = [new DestroyBasiliskCounterpart(counterpart, entry.Resolution.Ability.Name)];
        }
        ExecuteResolutionEffects(effects, new EffectContext(state, entry.Controller, entry.Resolution, runtime), entry);
        return true;
    }

    private sealed class DestroyBasiliskCounterpart(CardInstanceId counterpart, string source) : EffectComponent
    {
        public override string Id => "basilisk:destroy-bound-object";
        public override string Describe() => "Destroy the creature from the block.";
        public override void Resolve(EffectContext context) => context.Runtime.DestroyPermanent(counterpart, source);
    }

    private void SweepBasiliskBlocks(MatchState state, MagicCombatContext combat)
    {
        if (combat.BasiliskBlocks is not { } bindings) return;
        bindings.RemoveAll(binding => state.TryGetPlayer(new PlayerId(binding.Controller), out var controller) && controller.HasLost
            || binding.PendingId is { } pending && !_waitingTriggers.Any(item => item.Id == pending)
            || binding.ResolutionId is { } resolution && !state.Stack.Any(item => item.Resolution.Id.Value == resolution));
        if (bindings.Count == 0) combat.BasiliskBlocks = null;
    }

    private bool HasBasiliskDelay(MagicCombatContext combat) =>
        combat.BasiliskBlocks?.Any(binding => binding.PendingId is null && binding.ResolutionId is null) == true;

    /// <summary>CR 511.2: the scheduled destructions trigger as the end of combat step begins (MagicRules.CombatStepPriority.cs).</summary>
    private void QueueBasiliskEndTriggers(MatchState state, MagicCombatContext combat, IEffectRuntime runtime)
    {
        if (!HasBasiliskDelay(combat)) return;
        var bindings = combat.BasiliskBlocks!;
        for (var index = 0; index < bindings.Count; index++)
        {
            var binding = bindings[index];
            if (binding.PendingId is not null || binding.ResolutionId is not null) continue;
            var ability = BasiliskCombatRecipe.EndTrigger(_pool.Find(binding.Printing)!);
            var pending = QueueBasiliskTrigger(runtime, ability, new CardInstanceId(binding.Source),
                new PlayerId(binding.Controller), BasiliskEndReason);
            bindings[index] = binding with { PendingId = pending.Id };
        }
    }

    private void CaptureBasiliskCombat(MatchState state, IDictionary<string, long> counters)
    {
        if (state.PhaseContext is not MagicCombatContext combat
            || combat.BasiliskBlocks is null && combat.Current != CombatStep.EndOfCombatPriority) return;
        counters[BasiliskCount] = combat.BasiliskBlocks?.Count ?? 0;
        counters[BasiliskBindingKey(combat)] = (long)combat.Current;
        counters[BasiliskOrder] = combat.BasiliskBlocks?.Any(binding => binding.PendingId is not null) == true
            ? state.PendingDecisions.FirstOrDefault(question => question.AbilityId == EntryTriggerOrderAbility)?.Id.Value ?? 0
            : 0;
    }

    private bool TryValidateBasiliskCombat(MatchSnapshot.SnapshotState state, IReadOnlyList<TriggerEngine.Pending> waiting, out string? error)
    {
        error = "The snapshot contains an invalid Basilisk combat binding.";
        var combat = ParsePhaseContext(state.PhaseContextJson ?? "") as MagicCombatContext;
        var bindings = combat?.BasiliskBlocks ?? [];
        var pending = waiting.Where(item => item.Ability.Effects is [BasiliskCombatRecipe.Instruction]).ToArray();
        var delayed = combat?.Current == CombatStep.EndOfCombatPriority;
        var marked = bindings.Count > 0 || delayed;
        var receipts = state.ModuleCounters.Where(pair => pair.Key.StartsWith(BasiliskBindingPrefix, StringComparison.Ordinal)).ToArray();
        if (marked ? receipts.Length != 1 || receipts[0].Key != BasiliskBindingKey(combat!)
                || receipts[0].Value != (long)combat!.Current : receipts.Length != 0) return false;
        if (state.ModuleCounters.TryGetValue(BasiliskCount, out var count) != marked || count != bindings.Count
            || state.ModuleCounters.ContainsKey(BasiliskOrder) != marked
            || marked && (state.Phase != nameof(MagicPhase.Combat)
                || combat!.Current is not (CombatStep.BeforeDamagePriority or CombatStep.AssignDamage
                    or CombatStep.AfterDamagePriority or CombatStep.EndOfCombatPriority))) return false;
        var stack = state.Stack.Where(entry => BasiliskCombatRecipe.IsSavedTrigger(entry.AbilityJson)).ToArray();
        if (!marked && pending.Length == 0 && stack.Length == 0) { error = null; return true; }
        // Only scheduled delays can cross into damage assignment. An unresolved initial trigger
        // needs blocker-response priority; neither passing nor assigning damage could clear it otherwise.
        if (!delayed && (pending.Length != 0 || stack.Length != 0)
            && combat?.Current != CombatStep.BeforeDamagePriority) return false;
        var live = state.Players.Where(player => !player.HasLost).Select(player => player.Id).ToHashSet();
        var players = state.Players.Select(player => player.Id).ToHashSet();
        var cards = state.Cards.ToLookup(card => card.Id);
        var pairs = new HashSet<(long, long)>();
        var pendingIds = new HashSet<string>();
        var resolutionIds = new HashSet<long>();
        bool SourceProgram(BasiliskBlockBinding binding, ICardAbility? ability) => _pool.Find(binding.Printing) is { } definition
            && ability is TriggeredAbility trigger && BasiliskCombatRecipe.Supports(definition, trigger)
            && trigger.Effects is [BasiliskCombatRecipe.Instruction instruction] && instruction.Delayed == delayed;
        foreach (var binding in bindings)
        {
            if (binding is null || string.IsNullOrEmpty(binding.Printing)
                || binding.Source <= 0 || binding.Source >= state.NextCardId || binding.Counterpart <= 0
                || binding.Counterpart >= state.NextCardId || binding.Counterpart == binding.Source
                || !pairs.Add((binding.Source, binding.Counterpart)) || !live.Contains(binding.Controller)
                || !state.TurnOrder.Contains(binding.Controller) || !players.Contains(binding.SourceOwner)
                || !players.Contains(binding.CounterpartOwner) || binding.Incarnation < 0
                || _pool.Find(binding.Printing) is not { } definition || !ImportedTextCoverage.Accept(_pool, definition, 0)
                || !BasiliskCombatRecipe.IsCandidate(definition.Name, definition.SetCode)) return false;
            var original = cards[binding.Source].Take(2).ToArray();
            if (original.Length == 0 ? live.Contains(binding.SourceOwner)
                : original.Length != 1 || original[0].DefinitionId != binding.Printing || original[0].Owner.Value != binding.SourceOwner) return false;
            var counterpart = cards[binding.Counterpart].Take(2).ToArray();
            var current = state.ModuleCounters.GetValueOrDefault(AuraIncarnationKey(new CardInstanceId(binding.Counterpart)));
            if (binding.Incarnation > current || (counterpart.Length == 0
                    ? live.Contains(binding.CounterpartOwner) && binding.Incarnation == current
                    : counterpart.Length != 1 || counterpart[0].Owner.Value != binding.CounterpartOwner
                        || binding.Incarnation == current && counterpart[0].Zone.Kind != ZoneKind.Battlefield)) return false;
            if (binding.PendingId is { } id)
            {
                if (binding.ResolutionId is not null || !pendingIds.Add(id)
                    || pending.FirstOrDefault(item => item.Id == id) is not { } item || item.Source.Value != binding.Source
                    || item.Controller.Value != binding.Controller || item.TargetDecisionId is not null || item.EventSubjects.Count != 0
                    || item.Reason != (delayed ? BasiliskEndReason : BasiliskBlockReason) || !SourceProgram(binding, item.Ability)) return false;
            }
            else if (binding.ResolutionId is { } resolution)
            {
                if (resolution <= 0 || resolution >= state.ModuleCounters.GetValueOrDefault(AbilityCounter)
                    || !resolutionIds.Add(resolution) || stack.FirstOrDefault(entry => entry.Ability == resolution) is not { } entry
                    || entry.Kind != StackItemKind.TriggeredAbility || entry.SourceCard != binding.Source || entry.Controller.Value != binding.Controller
                    || !SourceProgram(binding, ParseCardAbility(entry.AbilityJson))
                    || state.PendingPayments.Any(payment => payment.ResolutionId == resolution)) return false;
                try
                {
                    var plain = ResolutionSerializer.DeserializeResolution(entry.ResolutionJson, JsonSerializerOptions.Default);
                    if (plain is not { Targets.Count: 0, StackTargets.Count: 0, PlayerTargets.Count: 0, ChosenModes.Count: 0,
                            EventController: null, SuspendedDecisionId: null }
                        || plain.Id.Value != resolution || plain.Source.Value != binding.Source || plain.Controller != entry.Controller) return false;
                }
                catch (JsonException) { return false; }
            }
            else if (delayed) return false;
        }
        if (pendingIds.Count != pending.Length || resolutionIds.Count != stack.Length) return false;
        return TryValidateWaitingTriggerOrder(state, waiting, pending.Length != 0, BasiliskOrder, out error);
    }
}
