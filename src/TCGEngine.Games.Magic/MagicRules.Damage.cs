// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

public sealed partial class MagicRules
{
    private const string PendingDeathtouchDamageKind = "magic:pending_deathtouch_damage";

    // CR 611.3: a keyword an attached permanent grants is the source's own for every damage decision,
    // so Loxodon Warhammer's trample and Basilisk Collar's deathtouch and lifelink are consulted at
    // the same instant as a printed keyword. The attachment query itself refuses anything the rules do
    // not consume, which is what keeps a printed list from half-applying.
    internal static bool SourceHasDamageKeyword(MatchState state, CardInstanceId sourceId, string keyword)
    {
        if (state.Cards.TryGet(sourceId) is not { } source) return false;
        if (SelfAnimation.HasNoAbilities(source)) return SelfAnimation.GrantedAfterNoAbilities(source, keyword);
        return Soulbond.GrantsKeyword(state, source, keyword)
            || LoseSourceKeywordEffect.IntrinsicOrGranted(state, source, keyword)
            || keyword == MagicKeywords.Trample && LoseSourceKeywordEffect.LastLoss(source, keyword) < 0 && PrimordialHydraRecipe.HasTrample(state, source)
            || EquipmentAttachment.GrantsKeyword(state, sourceId, keyword)
            || AuraAttachment.GrantsKeyword(state, sourceId, keyword)
            || source.Counters.Any(counter => counter.Amount > 0 && string.Equals(counter.Type, keyword, StringComparison.OrdinalIgnoreCase))
            || StaticCreatureGrants.GrantsKeyword(state, source, keyword);
    }

    // CR 702.80a / 702.90b: wither and infect deal damage to a creature as -1/-1 counters.
    private static bool DealsDamageAsCounters(MatchState state, CardInstanceId source) =>
        SourceHasDamageKeyword(state, source, MagicKeywords.Infect) || SourceHasDamageKeyword(state, source, MagicKeywords.Wither);

    private static void ConvertDamageToCounters(MatchState state, IEffectRuntime runtime, CardInstanceId target, int dealt)
    {
        if (dealt <= 0 || state.Cards.TryGet(target) is not { Zone.Kind: ZoneKind.Battlefield } card
            || !HasCurrentType(state, target, MagicCardTypes.Creature)) return;
        card.Damage = Math.Max(0, card.Damage - dealt);
        runtime.AddCounter(target, MagicCounters.MinusOneMinusOne, dealt);
    }

    private static void RecordDeathtouchDamage(MatchState state, CardInstanceId target, bool deathtouch, int dealt)
    {
        if (dealt > 0 && deathtouch && state.Cards.TryGet(target) is { Zone.Kind: ZoneKind.Battlefield } card
            && !card.HasTurnBound(PendingDeathtouchDamageKind))
            // CR 704.5h: this is pending damage history, not a keyword granted to the recipient.
            card.TurnBound.Add(new TurnBoundEffect(PendingDeathtouchDamageKind, null, null));
    }

    // Capture the live source before damage; last-known information for departed sources is separate.
    private static PlayerId? LifelinkRecipient(MatchState state, CardInstanceId sourceId)
    {
        var source = state.Cards.TryGet(sourceId);
        if (source is null || !SourceHasDamageKeyword(state, sourceId, MagicKeywords.Lifelink))
            return null;
        return source.Controller == PlayerId.None ? source.Owner : source.Controller;
    }

    internal static void GainDamageLife(MatchState state, IEffectRuntime runtime, PlayerId? recipient, long dealt)
    {
        // CR 120.3f / 615.6: prevented damage is never a lifelink life-gain event.
        if (dealt > 0 && recipient is { } id && state.TryGetPlayer(id, out var player) && !player.HasLost)
        {
            // Ordinary events use one gain. Only totals beyond the runtime's Int32 amount require
            // chunks; stop at its score cap instead of looping through an unrepresentable total.
            while (dealt > 0)
            {
                var amount = (int)Math.Min(dealt, int.MaxValue); var before = player.Life;
                runtime.GainLife(id, amount); dealt -= amount;
                if (player.Life <= before) break;
            }
        }
    }

    internal static int DealSourceDamageToPermanent(MatchState state, IEffectRuntime runtime,
        CardInstanceId source, CardInstanceId target, int amount, string description, bool gainLife = true, bool preventable = true,
        IReadOnlyList<string>? sourceColors = null, bool combat = false)
    {
        // Jade Monolith: "that source deals that damage to you instead" (CR 614.9) — the
        // one-shot redirect replaces the damage to the creature before prevention.
        if (preventable && amount > 0
            && JadeMonolithChoiceEffect.TryConsumeRedirect(state, source, target, out var redirectedTo))
        {
            var redirectController = state.Cards.TryGet(source)?.Controller ?? PlayerId.None;
            var redirected = runtime.DealDamageToPlayer(new PlayerDamage(source, redirectController, redirectedTo, amount, IsCombat: combat));
            runtime.Log(FormattableString.Invariant(
                $"Damage that would be dealt by {state.Cards.GetDefinition(source).Name} to {state.Cards.GetDefinition(target).Name} is dealt to {redirectedTo} instead."));
            return redirected;
        }
        var canPrevent = preventable && !DamageCantBePreventedThisTurnEffect.Applies(state);
        if (canPrevent && amount > 0 && (PreventAllDamageBySource.Applies(state, source)
            || PreventAllDamageToTargetCreaturesEffect.Prevents(state, target)))
        {
            runtime.Emit(new DamagePreventedEvent(target, amount, "all damage from a chosen source"));
            return 0;
        }
        if (combat && canPrevent && amount > 0
            && PreventCombatDamageToYouAndControlledCreaturesThisTurnEffect.PreventsPermanent(state, target))
        {
            runtime.Emit(new DamagePreventedEvent(target, amount, "combat"));
            return 0;
        }
        // "Prevent all combat damage that would be dealt to ~." (SelfDamagePrevention, combat damage only).
        if (combat && canPrevent && amount > 0 && state.Cards.TryGet(target) is { Zone.Kind: ZoneKind.Battlefield, IsFaceDown: false }
            && SelfDamagePrevention.PrintsCombat(state.Cards.GetDefinition(target)))
        {
            runtime.Emit(new DamagePreventedEvent(target, amount, "combat"));
            return 0;
        }
        // "Prevent all combat damage that would be dealt by target creature this turn." (PreventCombatDamageByTargetEffect).
        if (combat && canPrevent && amount > 0 && (PreventCombatDamageByTargetEffect.Applies(state, source)
            || PreventCombatDamageByCreaturesWithoutPlusOneCounterThisTurnEffect.Prevents(state, source)
                || PreventCombatDamageByGroupThisTurnEffect.Prevents(state, source)
            || PreventCombatDamageByCreaturesOtherThanTargetThisTurnEffect.Prevents(state, source)
            || PreventCombatDamageToAndByTargetEffect.Applies(state, source)))
        {
            runtime.Emit(new DamagePreventedEvent(target, amount, "combat"));
            return 0;
        }
        // Static prevention shields read from the battlefield (DamagePreventionStatics).
        if (canPrevent && amount > 0 && DamagePreventionStatics.PreventsPermanentDamage(state, source, target, combat))
        {
            runtime.Emit(new DamagePreventedEvent(target, amount, combat ? "combat" : "prevention"));
            return 0;
        }
        // Artist's Talent: noncombat damage to an opponent's permanent from a source its controller
        // controls deals that much plus the bonus instead (before protection/prevention).
        amount += NoncombatDamageBonus.ForPermanent(state, source, target, combat);
        var recipient = LifelinkRecipient(state, source);
        var deathtouch = SourceHasDamageKeyword(state, source, MagicKeywords.Deathtouch);
        var counters = DealsDamageAsCounters(state, source);
        // Unpreventable damage bypasses the prevention part of protection (CR 702.16e), not its targeting rule.
        var dealt = canPrevent
            ? DealProtectionCheckedDamage(state, runtime, target, amount, description,
                sourceColors ?? (state.Cards.TryGet(source) is null ? Array.Empty<string>() : ProtectionSourceColors(state, source)), source)
            : runtime.DealUnpreventableDamageToPermanent(target, DamageDoublingStatics.Doubled(state, amount), description);
        if (counters) ConvertDamageToCounters(state, runtime, target, dealt);
        DamagedDeathTriggers.Mark(state, source, target, dealt);
        DamageEventTriggers.Record(state, source, target, dealt, combat);
        RecordDeathtouchDamage(state, target, deathtouch, dealt);
        if (gainLife) GainDamageLife(state, runtime, recipient, dealt);
        return dealt;
    }

    internal static int DealSourceDamageToPermanents(MatchState state, IEffectRuntime runtime,
        CardInstanceId source, IReadOnlyList<CardInstanceId> targets, int amount, string description)
    {
        if (amount > 0 && PreventAllDamageBySource.Applies(state, source))
        {
            foreach (var target in targets) runtime.Emit(new DamagePreventedEvent(target, amount, "all damage from a chosen source"));
            return 0;
        }
        var recipient = LifelinkRecipient(state, source); long total = 0; var affected = 0;
        var deathtouch = SourceHasDamageKeyword(state, source, MagicKeywords.Deathtouch);
        var counters = DealsDamageAsCounters(state, source);
        var colors = state.Cards.TryGet(source) is null ? Array.Empty<string>() : ProtectionSourceColors(state, source);
        var canPrevent = !DamageCantBePreventedThisTurnEffect.Applies(state);
        foreach (var target in targets)
        {
            if (canPrevent && DamagePreventionStatics.PreventsPermanentDamage(state, source, target, combat: false))
            {
                runtime.Emit(new DamagePreventedEvent(target, amount, "prevention"));
                continue;
            }
            var packet = amount + NoncombatDamageBonus.ForPermanent(state, source, target, combat: false);
            var dealt = canPrevent
                ? DealProtectionCheckedDamage(state, runtime, target, packet, description, colors, source)
                : runtime.DealUnpreventableDamageToPermanent(target, DamageDoublingStatics.Doubled(state, packet), description);
            if (counters) ConvertDamageToCounters(state, runtime, target, dealt);
            DamagedDeathTriggers.Mark(state, source, target, dealt);
            DamageEventTriggers.Record(state, source, target, dealt, combat: false);
            RecordDeathtouchDamage(state, target, deathtouch, dealt);
            total += dealt;
            if (dealt > 0) affected++;
        }
        // One source's simultaneous sweep produces one ordinary life-gain event, not one per victim.
        GainDamageLife(state, runtime, recipient, total);
        return affected;
    }

    private void ExecuteVariableDamageSweep(VariableDamageSweepInstruction instruction, EffectContext context)
    {
        if (!XValue.TryRead(context.Resolution.ChosenModes, out var amount))
            throw new InvalidOperationException("An X damage sweep requires a bound casting announcement.");
        if (amount == 0) return;
        ExecuteDamageSweep(instruction, context, amount, instruction.Describe());
    }

    private sealed record DamageSourceObservation(int Controller, int ColorMask, bool Lifelink, bool Deathtouch);

    private IReadOnlyDictionary<CardInstanceId, DamageSourceObservation>? _sweepDepartureSources;

    // A synchronous event may retire an attachment before moving its host. Sample pending
    // sources against the common pre-event board, but only bind the sample on actual departure.
    private void WithSweepDepartureSources(MatchState state, Action apply)
    {
        if (_counterSources.Count == 0) { apply(); return; }
        var previous = _sweepDepartureSources;
        _sweepDepartureSources = _counterSources.Values.Where(binding => binding.LastKnown is null)
            .Select(binding => new CardInstanceId(binding.Source)).Distinct()
            .Select(state.Cards.TryGet).OfType<CardInstance>()
            .Where(card => card.Zone.Kind == ZoneKind.Battlefield &&
                (MongerDamageRecipe.Knows(state.Cards.GetDefinition(card.Id).Name)
                    || RaidEntryRecipe.HasDamage(state.Cards.GetDefinition(card.Id).Name)
                    || EntryOneDamageRecipe.Knows(state.Cards.GetDefinition(card.Id).Name)
                    || EntryCreatureAdjustmentRecipe.HasDamage(state.Cards.GetDefinition(card.Id).Name)
                    || ForceOfNatureRecipe.IsPrintingId(card.DefinitionId)
                    || state.Cards.GetDefinition(card.Id).Name == ArmageddonClockRecipe.Name))
            .ToDictionary(card => card.Id, card => ReadDamageSource(state, card));
        try { apply(); }
        finally { _sweepDepartureSources = previous; }
    }

    private static DamageSourceObservation ReadDamageSource(MatchState state, CardInstance source) => new(
        (source.Controller == PlayerId.None ? source.Owner : source.Controller).Value, SourceColorMask(state, source.Id),
        SourceHasDamageKeyword(state, source.Id, MagicKeywords.Lifelink),
        SourceHasDamageKeyword(state, source.Id, MagicKeywords.Deathtouch));

    private DamageSourceObservation ObservedDamageSource(MatchState state, AbilityResolution resolution)
    {
        if (_counterSources.TryGetValue(CounterSourceStackKey(resolution.Id), out var binding) && binding.Source == resolution.Source.Value)
        {
            // Use the current original object, never the card that returns with the same physical ID.
            if (binding.LastKnown is null && state.Cards.TryGet(resolution.Source) is { Zone.Kind: ZoneKind.Battlefield } original
                && IncarnationOf(original.Id) == binding.Incarnation) return ReadDamageSource(state, original);
            if (binding.DamageSource is { } departed) return departed;
        }
        throw new InvalidOperationException("The damage ability has no bound source.");
    }

    private void ExecuteEntryDamage(EffectContext context, DamageTargetEffect effect)
    {
        var state = context.State;
        var runtime = context.Runtime;
        var source = context.Resolution.Source;
        var observed = ObservedDamageSource(state, context.Resolution);
        var controller = new PlayerId(observed.Controller);
        var recipient = observed.Lifelink ? controller : (PlayerId?)null;
        var amount = effect.Amount.Amount(state, context.Resolution);

        using var lifelink = BeginDamageLifelinkBatch(state, runtime, (source, recipient));
        if (context.Resolution.PlayerTargets is [var player])
            runtime.DealDamageToPlayer(new PlayerDamage(source, controller, player, amount));
        else if (context.Resolution.Targets is [var target])
        {
            var dealt = DealProtectionCheckedDamage(state, runtime, target, amount, effect.Describe(), DecodeSourceColorMask(observed.ColorMask), source);
            RecordDeathtouchDamage(state, target, observed.Deathtouch, dealt);
            lifelink.Record(source, recipient, dealt);
        }
        lifelink.Flush();
    }

    /// <summary>
    /// Chandra's Ignition: "Target creature you control deals damage equal to its power to each other creature and each
    /// opponent." The target is the source of every packet (its lifelink, deathtouch, infect and protection colors apply);
    /// its power is read once as the spell resolves (CR 608.2h) and all packets are dealt simultaneously (CR 120.3), so its
    /// lifelink is one life gain (CR 120.3f via the shared batch). A target that is no longer legal deals nothing (CR 608.2b).
    /// </summary>
    private void ExecuteTargetPowerSweep(EffectContext context, string description)
    {
        var state = context.State;
        var runtime = context.Runtime;
        if (context.TargetOrNull(0) is not { Zone.Kind: ZoneKind.Battlefield } source
            || !HasCurrentType(state, source.Id, MagicCardTypes.Creature)) return;
        var amount = Math.Max(0, PowerOf(state, source));
        if (amount == 0) return;
        var controller = source.Controller;
        var permanents = state.Battlefields.Where(card => card.Id != source.Id && HasCurrentType(state, card.Id, MagicCardTypes.Creature))
            .Select(card => card.Id).ToArray();
        var opponents = runtime.OpponentsOf(controller).ToArray();
        using var lifelink = BeginDamageLifelinkBatch(state, runtime);
        foreach (var permanent in permanents)
            DealPermanentDamagePacket(state, runtime, source.Id, permanent, amount, description);
        foreach (var opponent in opponents.Where(player => !state.Player(player).HasLost))
            runtime.DealDamageToPlayer(new PlayerDamage(source.Id, controller, opponent, amount));
        lifelink.Flush();
    }

    private void ExecuteClockDamage(EffectContext context)
    {
        var state = context.State;
        var source = context.Resolution.Source;
        if (!_counterSources.TryGetValue(CounterSourceStackKey(context.Resolution.Id), out var binding)
            || !binding.ObserveDoom || binding.Source != source.Value)
            throw new InvalidOperationException("The Clock's damage trigger has no bound source.");
        var observed = ObservedDamageSource(state, context.Resolution);
        var amount = binding.LastKnown ?? state.Cards.Get(source).CounterTotal(ArmageddonClockRecipe.Doom);
        if (amount == 0) return;
        var controller = new PlayerId(observed.Controller);
        var players = state.Players.Where(player => !player.HasLost).Select(player => player.Id).ToArray();
        using var lifelink = BeginDamageLifelinkBatch(state, context.Runtime, (source, observed.Lifelink ? controller : (PlayerId?)null));
        foreach (var player in players)
            context.Runtime.DealDamageToPlayer(new PlayerDamage(source, controller, player, amount));
        lifelink.Flush();
    }

    private void ExecuteDamageSweep(VariableDamageSweepInstruction instruction, EffectContext context, int amount,
        string description, DamageSourceObservation? original = null)
    {
        var state = context.State;
        var source = context.Resolution.Source;
        var runtime = context.Runtime;
        // Inspect both recipient domains before the first packet. The normal resolution boundary
        // runs state-based actions after all damage and its life-gain consequences are applied.
        var controller = original is null ? context.Controller : new PlayerId(original.Controller);
        var opponents = instruction.NeedsOpponents ? runtime.OpponentsOf(controller).ToHashSet() : null;
        var permanents = state.Battlefields.Where(card => instruction.Includes(state, card, opponents)).Select(card => card.Id).ToArray();
        var players = instruction.IncludesPlayers ? state.Players.Where(player => !player.HasLost).Select(player => player.Id).ToArray() : [];
        PlayerId? recipient = original is { Lifelink: true } ? controller : null;
        using var lifelink = BeginDamageLifelinkBatch(state, runtime, original is null ? null : (source, recipient));
        var colors = original is null ? null : MagicKeywords.ProtectionColors.All
            .Where((_, index) => (original.ColorMask & (1 << index)) != 0).ToArray();
        foreach (var permanent in permanents)
        {
            if (original is null)
                DealPermanentDamagePacket(state, runtime, source, permanent, amount, description);
            else
            {
                var dealt = DealProtectionCheckedDamage(state, runtime, permanent, amount, description, colors!, source);
                RecordDeathtouchDamage(state, permanent, original.Deathtouch, dealt);
                lifelink.Record(source, recipient, dealt);
            }
        }
        foreach (var player in players)
            runtime.DealDamageToPlayer(new PlayerDamage(source, controller, player, amount));
        lifelink.Flush();
    }

    private static int DealProtectionCheckedDamage(MatchState state, IEffectRuntime runtime,
        CardInstanceId target, int amount, string description, IReadOnlyList<string> sourceColors, CardInstanceId source = default)
    {
        // Furnace of Rath / Dictate of the Twin Gods: every damage event is doubled
        // (once per such permanent) before prevention; this funnel is the one every
        // preventable permanent-damage path shares.
        amount = DamageDoublingStatics.Doubled(state, amount);
        // CR 702.16e / 615.6: prevention precedes marked damage, deathtouch and lifelink.
        if (DamageCantBePreventedThisTurnEffect.Applies(state))
            return runtime.DealUnpreventableDamageToPermanent(target, amount, description);
        if (amount > 0 && state.Cards.TryGet(target) is { Zone.Kind: ZoneKind.Battlefield }
            && (ProtectedFrom(state, target, sourceColors) || ProtectedFromSource(state, target, source)))
        {
            // A face-down permanent may have a current grant; do not reveal its printed identity.
            runtime.Emit(new DamagePreventedEvent(target, amount, "Protection"));
            return 0;
        }
        return runtime.DealDamageWithResult(target, amount, description);
    }
}
