// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using System.Globalization;
using System.Text.Json;
using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

public sealed partial class MagicRules
{
    private const string DeclaredAttackPrefix = "magic.combat.declared-attacker:";
    private const string DeclaredAttackCount = "magic.combat.declared-attacker.count";
    private const string BerserkDelay = "magic.berserk.next-end-step";
    private const string BerserkDelayCount = BerserkDelay + ".count";
    private const string BerserkOrderCounter = BerserkDelay + ".order-question";
    private const string BerserkDelayPrefix = BerserkDelay + ":";
    private readonly Dictionary<CardInstanceId, long> _declaredAttacks = new();

    private static bool BeforeCombatDamage(MatchState state) => state.Phase switch
    {
        nameof(MagicPhase.Upkeep) or nameof(MagicPhase.Draw) or nameof(MagicPhase.PrecombatMain) => true,
        // CR 506.8e: an empty declaration still has a response window before the step ends.
        // First-strike damage reopens BeforeDamagePriority, but UsesStrikeDamage remains set.
        nameof(MagicPhase.Combat) => state.PhaseContext is MagicCombatContext { DamageStepEntered: false,
            UsesStrikeDamage: false,
            Current: CombatStep.BeginningOfCombatPriority or CombatStep.BeforeBlockersPriority or CombatStep.BeforeDamagePriority },
        _ => false,
    };

    private sealed record BerserkBinding(CardInstanceId Source, PlayerId Controller, ObjectIncarnation Target, long Cast)
    {
        internal string Detail => FormattableString.Invariant($"{BerserkDelayPrefix}{Source.Value}:{Controller.Value}:{Target.Card.Value}:{Target.Version}:{Cast}");
    }

    private static bool IsBerserkDelay(DelayedEffect effect) => effect.Kind == BerserkDelay
        || effect.Detail?.StartsWith(BerserkDelayPrefix, StringComparison.Ordinal) == true;

    private static BerserkBinding? ReadBerserkDelay(DelayedEffect effect)
    {
        if (effect is not { Kind: BerserkDelay, Step: nameof(MagicPhase.End), Amount: 0, OnTurnNumber: > 0 }
            || effect.Detail?.StartsWith(BerserkDelayPrefix, StringComparison.Ordinal) != true) return null;
        var parts = effect.Detail[BerserkDelayPrefix.Length..].Split(':');
        if (parts.Length != 5 || !ReadNatural(parts[0], out var source) || source == 0
            || !int.TryParse(parts[1], NumberStyles.None, CultureInfo.InvariantCulture, out var controller)
            || !ReadNatural(parts[2], out var target) || target == 0 || target == source
            || !ReadNatural(parts[3], out var incarnation) || !ReadNatural(parts[4], out var cast) || cast == 0) return null;
        var binding = new BerserkBinding(new(source), new(controller), new(new(target), incarnation), cast);
        return binding.Detail == effect.Detail ? binding : null;
    }

    private static bool ReadNatural(string text, out long value) => long.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out value);

    private void ResolveBerserkBoost(EffectContext context)
    {
        if (context.TargetOrNull(0) is not { Zone.Kind: ZoneKind.Battlefield } target) return;
        var state = context.State;
        var bonus = Math.Max(0, PowerOf(state, target)); // CR 107.1b, 608.2h: determine X once, on resolution.
        new GrantKeywordUntilEndOfTurnEffect(KeywordGrantSubject.Target, 0, MagicKeywords.Trample).Resolve(context);
        new ModifyStatsEffect(bonus, 0, "until end of turn").Resolve(context);
        var binding = new BerserkBinding(context.Resolution.Source, context.Controller,
            new(target.Id, IncarnationOf(target.Id)), context.Resolution.Id.Value);
        var endTurn = HasEnteredEndStep(state.Phase) ? checked(state.TurnNumber + 1) : state.TurnNumber;
        state.Player(context.Controller).Delayed.Add(new(nameof(MagicPhase.End), endTurn, BerserkDelay, 0, binding.Detail));
    }

    private void CollectBerserkTriggers(MatchState state, IEffectRuntime runtime, string phase)
    {
        if (phase != nameof(MagicPhase.End)) return;
        foreach (var player in state.Players)
        {
            if (player.HasLost) { player.Delayed.RemoveAll(IsBerserkDelay); continue; }
            foreach (var effect in player.Delayed.Where(effect => IsBerserkDelay(effect) && effect.OnTurnNumber == state.TurnNumber).ToArray())
            {
                if (ReadBerserkDelay(effect) is not { } binding || binding.Controller != player.Id)
                    throw new InvalidOperationException("Berserk lost its captured end-step binding.");
                player.Delayed.Remove(effect);
                var ability = BerserkRecipe.Trigger();
                _waitingTriggers.Add(new TriggerEngine.Pending
                {
                    Id = FormattableString.Invariant($"{ability.Trigger}:{binding.Source}:{_triggers.NextSequence++}"),
                    Ability = ability, Source = binding.Source, Controller = binding.Controller, TriggerObject = binding.Target,
                    Reason = "the beginning of the next end step",
                });
                runtime.Log($"{player.Id} has a waiting trigger: {ability.Name}");
            }
        }
    }

    private void ResolveBerserkDestroy(EffectContext context)
    {
        // CR 603.7c and 508.4: not a second target, not necessarily still a creature, and
        // neither being put into combat nor the same physical card returning counts as attacking.
        if (context.Resolution.TriggerObject is { } binding && binding.Version == IncarnationOf(binding.Card)
            && _declaredAttacks.TryGetValue(binding.Card, out var attackedVersion) && attackedVersion == binding.Version
            && context.State.Cards.TryGet(binding.Card) is { Zone.Kind: ZoneKind.Battlefield })
            context.Runtime.DestroyPermanent(binding.Card, BerserkRecipe.Name);
    }

    private static string DeclaredAttackKey(CardInstanceId card) => FormattableString.Invariant($"{DeclaredAttackPrefix}{card.Value}");

    private static bool HasEnteredEndStep(string phase) => phase is nameof(MagicPhase.End) or nameof(MagicPhase.Cleanup);

    private static bool ReadDeclaredAttacks(IReadOnlyDictionary<string, long> counters, out Dictionary<CardInstanceId, long> history)
    {
        history = new();
        foreach (var (key, incarnation) in counters)
        {
            if (!key.StartsWith(DeclaredAttackPrefix, StringComparison.Ordinal)) continue;
            if (!ReadNatural(key[DeclaredAttackPrefix.Length..], out var id) || id == 0 || incarnation < 0
                || key != DeclaredAttackKey(new(id)) || !history.TryAdd(new(id), incarnation)) return false;
        }
        return history.Count == counters.GetValueOrDefault(DeclaredAttackCount);
    }

    private void CaptureDeclaredAttacks(IDictionary<string, long> counters)
    {
        if (_declaredAttacks.Count != 0) counters.Add(DeclaredAttackCount, _declaredAttacks.Count);
        foreach (var (card, incarnation) in _declaredAttacks.OrderBy(pair => pair.Key.Value))
            counters.Add(DeclaredAttackKey(card), incarnation);
    }

    private void RestoreDeclaredAttacks(IReadOnlyDictionary<string, long> counters)
    {
        if (!ReadDeclaredAttacks(counters, out var history)) throw new InvalidOperationException("Invalid combat declaration history.");
        _declaredAttacks.Clear();
        foreach (var (card, incarnation) in history) _declaredAttacks.Add(card, incarnation);
    }

    private void CaptureBerserkBindings(MatchState state, IDictionary<string, long> counters)
    {
        var count = state.Players.Sum(player => (long)player.Delayed.Count(IsBerserkDelay));
        if (count > 0) counters[BerserkDelayCount] = count;
        if (_waitingTriggers.Any(pending => BerserkRecipe.IsTrigger(pending.Ability))
            && state.PendingDecisions.FirstOrDefault(question => question.AbilityId == EntryTriggerOrderAbility) is { } question)
            counters[BerserkOrderCounter] = question.Id.Value;
    }

    private bool TryValidateBerserkSnapshot(MatchSnapshot.SnapshotState state, IReadOnlyList<TriggerEngine.Pending> waiting, out string? error)
    {
        error = "The snapshot contains invalid Berserk or combat declaration history.";
        if (!ReadDeclaredAttacks(state.ModuleCounters, out var history)) return false;
        var future = state.Players.SelectMany(player => player.Delayed.Where(IsBerserkDelay).Select(effect => (player.Id, Effect: effect))).ToArray();
        var due = waiting.Where(pending => BerserkRecipe.IsTrigger(pending.Ability)).ToArray();
        if (future.Length != state.ModuleCounters.GetValueOrDefault(BerserkDelayCount)) return false;
        if (history.Count == 0 && future.Length == 0 && due.Length == 0 && state.Stack.Count == 0
            && !state.ModuleCounters.ContainsKey(BerserkOrderCounter))
        { error = null; return true; }
        if (!TryReadAuraTargetIncarnationCounters(state.ModuleCounters, out _, out var incarnations, out var locks, out _)
            || history.Any(pair => !ValidObject(new(pair.Key, pair.Value)))) return false;
        bool ValidObject(ObjectIncarnation obj) => obj.Card.Value > 0 && obj.Card.Value < state.NextCardId
            && obj.Version >= 0 && obj.Version <= incarnations.GetValueOrDefault(obj.Card);
        bool ValidController(PlayerId controller) => state.Players.Any(player => player.Id == controller.Value && !player.HasLost)
            && state.TurnOrder.Contains(controller.Value);
        bool ValidSource(CardInstanceId source) => HasSavedEntrySource(state, source.Value, BerserkRecipe.Printing)
            || source.Value > 0 && source.Value < state.NextCardId && state.Cards.All(card => card.Id != source.Value)
                && state.Players.Any(player => player.HasLost);

        if (future.Length != 0 && (_pool.Find(BerserkRecipe.Printing) is not { } card || !BerserkRecipe.Accept(_pool, card))) return false;
        var castIds = new HashSet<long>();
        foreach (var (owner, effect) in future)
            if (ReadBerserkDelay(effect) is not { } binding || binding.Controller.Value != owner
                || !ValidSource(binding.Source) || !ValidController(binding.Controller) || !ValidObject(binding.Target)
                || !castIds.Add(binding.Cast) || binding.Cast >= state.ModuleCounters.GetValueOrDefault(AbilityCounter)
                || effect.OnTurnNumber != (long)state.TurnNumber + (HasEnteredEndStep(state.Phase) ? 1 : 0)) return false;

        foreach (var pending in due)
            if (state.Phase != nameof(MagicPhase.End) || !ValidSource(pending.Source) || !ValidController(pending.Controller)
                || pending.TriggerObject is not { } obj || !ValidObject(obj) || obj.Card == pending.Source
                || pending.Targets.Count != 0 || pending.EventSubjects.Count != 0 || pending.TargetDecisionId is not null) return false;
        if (!TryValidateSavedTriggerOrder(state, waiting, due.Length > 0, BerserkOrderCounter,
            "The snapshot contains an inconsistent waiting Berserk trigger-order question.", out error)) return false;

        error = "The snapshot contains an invalid Berserk spell or delayed trigger on the stack.";
        try
        {
            foreach (var entry in state.Stack)
            {
                if (ParseCardAbility(entry.AbilityJson) is not { } ability) continue;
                if (BerserkRecipe.IsSpell(ability))
                {
                    var id = new AbilityInstanceId(entry.Ability);
                    if (!HasSavedEntrySource(state, entry.SourceCard, BerserkRecipe.Printing)
                        || !HasSingleLockedCardTarget(entry, id, StackItemKind.Spell, requireSourceBinding: true, allowSuspension: false)
                        || !locks.TryGetValue(id, out var slots) || slots.Length != 1) return false;
                }
                else if (BerserkRecipe.IsTrigger(ability))
                {
                    var saved = ResolutionSerializer.DeserializeResolution(entry.ResolutionJson, JsonSerializerOptions.Default);
                    if (state.Phase != nameof(MagicPhase.End) || entry.Kind != StackItemKind.TriggeredAbility
                        || !ValidSource(new(entry.SourceCard)) || !ValidController(entry.Controller)
                        || saved is not { Targets.Count: 0, StackTargets.Count: 0, PlayerTargets.Count: 0, ChosenModes.Count: 0,
                            SuspendedDecisionId: null, TriggerObject: { } obj } || !ValidObject(obj) || obj.Card.Value == entry.SourceCard
                        || saved.Id.Value != entry.Ability || saved.Source.Value != entry.SourceCard || saved.Controller != entry.Controller
                        || state.PendingPayments.Any(payment => payment.ResolutionId == entry.Ability)) return false;
                }
            }
        }
        catch (JsonException) { return false; }
        error = null;
        return true;
    }
}
