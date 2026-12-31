// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

public sealed partial class MagicRules
{
    private const string CounterSourcePrefix = "magic.counter-source.binding:";
    private const string CounterSourceCount = "magic.counter-source.count";
    private const string CounterSourceOrderQuestion = "magic.counter-source.order-question";
    private sealed record OwnedActivationSource(string DefinitionId, PlayerId Owner, PlayerId Activator);
    private sealed record LiegeActivation(OwnedActivationSource Source, CardInstanceId Target, long TargetIncarnation);
    private sealed record CounterSourceBinding(string Key, long Source, long Incarnation, int? LastKnown,
        [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] long? CastStack = null,
        [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] DamageSourceObservation? DamageSource = null,
        [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] bool ObserveDoom = false,
        [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] Dictionary<long, long>? AttackDeclaration = null,
        [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] OwnedActivationSource? TeamBoost = null,
        [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] OwnedActivationSource? SelfFlying = null,
        [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] int? ForceOwner = null,
        [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] int? FungusaurOwner = null,
        [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] int? PhantasmalOwner = null,
        [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] LiegeActivation? Liege = null,
        [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] long? MineDecision = null);
    private readonly Dictionary<string, CounterSourceBinding> _counterSources = new(StringComparer.Ordinal);
    private static string CounterSourceStackKey(AbilityInstanceId id) => "s:" + id.Value.ToString(CultureInfo.InvariantCulture);
    private static string CounterSourcePendingKey(string id) => "p:" + id;
    private static string CounterSourceKey(CounterSourceBinding binding) => CounterSourcePrefix
        + Convert.ToBase64String(Encoding.UTF8.GetBytes(JsonSerializer.Serialize(binding)));

    private static bool UsesSelfSourceBinding(ICardAbility ability) =>
        MonolithArtifactRecipe.IsUntap(ability) || CreatureSacrificePumpRecipe.IsPump(ability)
        || CreatureSacrificeCounterRecipe.IsCounterActivation(ability) || VariableEntryCreatureActivations.UsesSelfIncarnation(ability)
        || FlailingCreatureRecipe.ActivationSource(ability) is not null || PublicKeywordLossRecipe.ActivationSource(ability) is not null
        || SelfFlyingRecipe.Source(ability) is not null || GaeasLiegeRecipe.IsActivation(ability)
        || GlitteringCatRecipe.ActivationSource(ability) is not null || InfiniteHourglassRecipe.ActivationSource(ability) is not null
        || ArmageddonClockRecipe.ActivationSource(ability) is not null
        || PublicDefensiveActivationRecipe.WallSource(ability) is not null || PublicDiscardActivationRecipe.ProwlerSource(ability) is not null;

    private static string? SourceProtectionColor(ICardAbility ability) => UsesBlackSourceProtectionBinding(ability) ? "black"
        : VariableEntryCreatureActivations.DestroysArtifactOrEnchantment(ability) ? "green" : null;

    private static bool UsesFullSourceColorBinding(ICardAbility ability) => RoyalAssassinRecipe.IsActivation(ability)
        || AlphaWallRemovalRecipe.IsTeamActivation(ability) || NorthernPaladinRecipe.IsActivation(ability)
        || DwarvenWarriorsRecipe.IsActivation(ability) || GoblinSacrificePumpRecipe.IsActivation(ability)
        || VariableEntryCreatureActivations.IsHydraFire(ability)
        || SailmongerRecipe.ActivationSource(ability) is not null || PublicDefensiveActivationRecipe.SanctuarySource(ability) is not null
        || TargetedEntryPrograms.UsesSourceColors(ability) || GaeasLiegeRecipe.IsActivation(ability);

    private static bool UsesSourceProtectionBinding(ICardAbility ability) => SourceProtectionColor(ability) is not null
        || UsesFullSourceColorBinding(ability);

    private static bool UsesActivationSourceBinding(ICardAbility ability) => UsesSelfSourceBinding(ability)
        || UsesSourceProtectionBinding(ability) || MongerDamageRecipe.ActivationSource(ability) is not null
        || PublicDiscardActivationRecipe.ClusterSource(ability) is not null || PaidTeamBoostRecipe.IsActivation(ability)
        || AetherSpellbombRecipe.Source(ability) is not null || OriqLoremageRecipe.Source(ability) is not null;

    private static int SourceColorMask(MatchState state, CardInstanceId source)
    {
        // The zone-change notification follows the move but precedes retirement of the old face.
        if (state.Cards.Get(source).IsFaceDown) return 0;
        var colors = ProtectionSourceColors(state, source);
        var mask = 0;
        for (var i = 0; i < MagicKeywords.ProtectionColors.All.Count; i++)
            if (colors.Contains(MagicKeywords.ProtectionColors.All[i], StringComparer.Ordinal)) mask |= 1 << i;
        return mask;
    }

    private static bool UsesBlackSourceProtectionBinding(ICardAbility ability) =>
        AttritionRecipe.IsActivation(ability) || StrongholdAssassinRecipe.IsActivation(ability)
        || UsesPaidSelfSacrificeColorBinding(ability);

    private static bool UsesPaidSelfSacrificeColorBinding(ICardAbility ability) =>
        SealOfDoomRecipe.IsActivation(ability) || ExecutionersCapsuleRecipe.IsActivation(ability);

    private void CaptureSelfSourceActivation(AbilityResolution resolution, CardInstance source)
    {
        var key = CounterSourceStackKey(resolution.Id);
        var teamBoost = PaidTeamBoostRecipe.IsActivation(resolution.Ability);
        var selfFlying = SelfFlyingRecipe.Source(resolution.Ability) is not null;
        var liege = GaeasLiegeRecipe.IsActivation(resolution.Ability);
        var owner = teamBoost || selfFlying || liege ? new OwnedActivationSource(source.DefinitionId, source.Owner, resolution.Controller) : null;
        _counterSources.Add(key, new(key, resolution.Source.Value, IncarnationOf(resolution.Source), null,
            TeamBoost: teamBoost ? owner : null, SelfFlying: selfFlying ? owner : null,
            Liege: liege ? new(owner!, resolution.Targets[0], IncarnationOf(resolution.Targets[0])) : null));
    }

    private static bool UsesCounterSourceBinding(CardDefinition definition, TriggeredAbility ability) =>
        BlackMarketRecipe.IsTrigger(definition, ability) || IceAgeDepletionLandRecipe.SupportsUpkeep(definition, ability)
        || EntryPaymentLandRecipe.Supports(definition, ability) || DeathCounterDrawRecipe.Supports(definition, ability) || BloodtrackerTriggers.Supports(definition, ability) || ChasmSkulkerTriggers.Supports(definition, ability)
        || HangarbackWalkerRecipe.Supports(definition, ability) || PrimordialHydraRecipe.Supports(definition, ability)
        || InfiniteHourglassRecipe.SupportsUpkeep(definition, ability)
        || FungusaurRecipe.Supports(definition, ability)
        || SpellCastGrowthRecipe.Supports(definition, ability)
        || OptionalCreatureTapRecipe.Supports(definition, ability)
        || AttackAloneCreatureRecipe.SupportsAttackUntap(definition, ability)
        || EntryCreatureAdjustmentRecipe.Supports(definition, ability)
        || EntryBounceRecipe.SunCeSource(ability) is not null && EntryBounceRecipe.Supports(definition, ability)
        || SmallCreatureReanimationRecipe.Supports(definition, ability)
        || (RaidEntryRecipe.IsDamage(ability) || RaidEntryRecipe.IsBounce(ability)) && RaidEntryRecipe.Supports(definition, ability)
        || OmenEnchantmentRecipe.DamageEntrySource(ability) == definition.Id && OmenEnchantmentRecipe.SupportsEntry(definition, ability)
        || EntryOneDamageRecipe.Supports(definition, ability)
        || EntryExploreRecipe.Supports(definition, ability)
        || EntryOtherCreatureCountersRecipe.Supports(definition, ability)
        || EntryTeamBoostRecipe.ExcludingSource(ability) is not null && EntryTeamBoostRecipe.Supports(definition, ability)
        || BattleCryRecipe.Supports(definition, ability)
        || AngelicGuardianRecipe.Supports(definition, ability)
        || ArmageddonClockRecipe.SupportsTrigger(definition, ability)
        || HowlingMineRecipe.Supports(definition, ability)
        || ForceOfNatureRecipe.Supports(definition, ability)
        || PhantasmalForcesRecipe.Supports(definition, ability)
        || MagaRecipe.Supports(definition, ability)
        || LifebloodHydraRecipe.Supports(definition, ability) || HydroidKrasisRecipe.Supports(definition, ability)
        || VariableEntryCreatureFollowups.SupportsGoldvein(definition, ability)
        || CreatureEntryCountDrawRecipe.UsesSourceIncarnation(ability) && CreatureEntryCountDrawRecipe.Supports(definition, ability);

    private static string? LastKnownDeathSource(ICardAbility ability) =>
        DeathCounterDrawRecipe.DrawSource(ability) ?? HangarbackWalkerRecipe.DeathSource(ability) ?? ChasmSkulkerTriggers.DeathSource(ability)
        ?? LifebloodHydraRecipe.DeathSource(ability) ?? VariableEntryCreatureFollowups.GoldveinSource(ability)
        ?? SmallCreatureReanimationRecipe.DeathSource(ability) ?? BloodtrackerTriggers.DrawSource(ability);

    private static string? OriginalPermanentTriggerSource(ICardAbility ability) =>
        DeathCounterDrawRecipe.CombatSource(ability) ?? PrimordialHydraRecipe.UpkeepSource(ability)
        ?? FungusaurRecipe.TriggerSource(ability)
        ?? SpellCastGrowthRecipe.TriggerSource(ability) ?? BattleCryRecipe.TriggerSource(ability)
        ?? AngelicGuardianRecipe.TriggerSource(ability)
        ?? InfiniteHourglassRecipe.UpkeepSource(ability) ?? ArmageddonClockRecipe.UpkeepSource(ability);

    private TriggerEngine.Pending CaptureCounterSource(MatchState state, TriggerEngine.Pending pending, int? lastKnown = null, long? castStack = null)
    {
        if (_pool.Find(state.Cards.Get(pending.Source).DefinitionId) is { } definition
            && UsesCounterSourceBinding(definition, pending.Ability))
        {
            var key = CounterSourcePendingKey(pending.Id);
            _counterSources[key] = new(key, pending.Source.Value, IncarnationOf(pending.Source), lastKnown, castStack,
                ObserveDoom: ArmageddonClockRecipe.DrawSource(pending.Ability) is not null,
                AttackDeclaration: AngelicGuardianRecipe.TriggerSource(pending.Ability) is not null
                    ? ((MagicCombatContext)state.PhaseContext!).DeclaredAttackIncarnations : null,
                ForceOwner: ForceOfNatureRecipe.IsUpkeep(pending.Ability) ? state.Cards.Get(pending.Source).Owner.Value : null,
                FungusaurOwner: FungusaurRecipe.TriggerSource(pending.Ability) is not null
                    ? state.Cards.Get(pending.Source).Owner.Value : null,
                PhantasmalOwner: PhantasmalForcesRecipe.IsUpkeep(pending.Ability) ? state.Cards.Get(pending.Source).Owner.Value : null);
        }
        return pending;
    }

    internal void TransferCounterSource(TriggerEngine.Pending pending, AbilityInstanceId ability)
    {
        if (!_counterSources.Remove(CounterSourcePendingKey(pending.Id), out var binding)) return;
        var key = CounterSourceStackKey(ability);
        _counterSources.Add(key, binding with { Key = key });
    }

    private void CaptureCounterSourceDeparture(MatchState state, CardInstanceId source, ZoneId from, ZoneId to)
    {
        if (from.Kind == ZoneKind.Battlefield && to.Kind != ZoneKind.Battlefield)
            RecordDepartingCounterSource(state, source);
    }

    private void RecordDepartingCounterSource(MatchState state, CardInstanceId source)
    {
        if (_counterSources.Count == 0) return;
        var incarnation = IncarnationOf(source);
        var departing = _counterSources.Values.Where(binding => binding.Source == source.Value
            && binding.Incarnation == incarnation && binding.LastKnown is null).ToArray();
        if (departing.Length == 0) return;
        // Battlefield characteristics have not yet been retired, even after a zone change.
        // Targeted effects can need the old object's black/colorless state (CR 608.2b).
        var name = state.Cards.GetDefinition(source).Name;
        var value = name switch
        {
            "Black Market" => state.Cards.Get(source).CounterTotal("charge"),
            "Bloodtracker" => state.Cards.Get(source).CounterTotal(MagicCounters.PlusOnePlusOne),
            HowlingMineRecipe.Name when HowlingMineRecipe.IsPrintingId(state.Cards.Get(source).DefinitionId) =>
                state.Cards.Get(source).IsTapped ? 1 : 0,
            MagaRecipe.Name or VariableEntryCreatureActivations.HaldirName => state.Cards.Get(source).CounterTotal(MagicCounters.PlusOnePlusOne),
            AttritionRecipe.Name or SealOfDoomRecipe.Name or ExecutionersCapsuleRecipe.Name or StrongholdAssassinRecipe.Name =>
                !state.Cards.Get(source).IsFaceDown && HasCurrentColor(state, source, "black") ? 1 : 0,
            "Steelbane Hydra" => !state.Cards.Get(source).IsFaceDown && HasCurrentColor(state, source, "green") ? 1 : 0,
            RoyalAssassinRecipe.Name or AlphaWallRemovalRecipe.TeamName or GaeasLiegeRecipe.Name => SourceColorMask(state, source),
            NorthernPaladinRecipe.Name when NorthernPaladinRecipe.IsPrintingId(state.Cards.Get(source).DefinitionId) => SourceColorMask(state, source),
            DwarvenWarriorsRecipe.Name => SourceColorMask(state, source),
            _ when GoblinSacrificePumpRecipe.Knows(name) => SourceColorMask(state, source),
            "Apocalypse Hydra" or SailmongerRecipe.Name or PublicDefensiveActivationRecipe.Sanctuary or BattleCryRecipe.Veteran => SourceColorMask(state, source),
            _ when EntryExploreRecipe.Knows(name) => state.Cards.Get(source).Controller.Value,
            _ when SpellCastGrowthRecipe.HasTargetedHeroic(name) || OptionalCreatureTapRecipe.Knows(name)
                || RaidEntryRecipe.HasBounce(name) || name == EntryBounceRecipe.SunCe
                || EntryCreatureAdjustmentRecipe.Knows(name)
                || AttackAloneCreatureRecipe.HasAttackUntap(state.Cards.GetDefinition(source)) => SourceColorMask(state, source),
            _ => 0,
        };
        var observesDoom = departing.Any(binding => binding.ObserveDoom);
        var monger = MongerDamageRecipe.Knows(state.Cards.GetDefinition(source).Name);
        var doom = observesDoom ? state.Cards.Get(source).CounterTotal(ArmageddonClockRecipe.Doom) : 0;
        var entryDamage = RaidEntryRecipe.HasDamage(name) || name == OmenEnchantmentRecipe.Forge || EntryOneDamageRecipe.Knows(name)
            || EntryCreatureAdjustmentRecipe.HasDamage(name);
        var damageSource = observesDoom || monger || entryDamage || departing.Any(binding => binding.ForceOwner is not null)
            ? _sweepDepartureSources?.GetValueOrDefault(source) ?? ReadDamageSource(state, state.Cards.Get(source)) : null;
        foreach (var binding in departing)
            _counterSources[binding.Key] = binding with
            {
                LastKnown = binding.ObserveDoom ? doom : entryDamage ? damageSource!.ColorMask : value,
                DamageSource = binding.ObserveDoom || monger || entryDamage || binding.ForceOwner is not null ? damageSource : null,
            };
    }

    private static string[] DecodeSourceColorMask(int mask) => MagicKeywords.ProtectionColors.All
        .Where((_, index) => (mask & (1 << index)) != 0).ToArray();

    private IReadOnlyList<string>? BoundSourceColors(MatchState state, AbilityResolution resolution)
    {
        if (!_counterSources.TryGetValue(CounterSourceStackKey(resolution.Id), out var original)
            || original.Source != resolution.Source.Value) return null;
        var live = state.Cards.TryGet(resolution.Source) is { Zone.Kind: ZoneKind.Battlefield }
            && IncarnationOf(resolution.Source) == original.Incarnation;
        if (!live && original.LastKnown is null) return null;
        if (UsesFullSourceColorBinding(resolution.Ability))
            return live ? ProtectionSourceColors(state, resolution.Source) : DecodeSourceColorMask(original.LastKnown!.Value);
        return SourceProtectionColor(resolution.Ability) is { } color
            && (live ? HasCurrentColor(state, resolution.Source, color) : original.LastKnown == 1) ? [color] : [];
    }

    private bool SourceProtectionPermitsResolution(MatchState state, AbilityResolution resolution) =>
        BoundSourceColors(state, resolution) is { } colors
            ? !HasColorProtectedSpellTarget(state, resolution.Source, resolution.Targets, colors)
            : GoblinSacrificePumpRecipe.IsActivation(resolution.Ability)
                && !_counterSources.ContainsKey(CounterSourceStackKey(resolution.Id)); // Accepted pre-Ward save.

    private void CollectCounterSourceDeath(MatchState state, CardInstanceId deceased, IEffectRuntime runtime)
    {
        if (_balanceDeaths is not null && _balanceDeaths.TryGetValue(deceased, out var observers))
        {
            _waitingTriggers.AddRange(observers);
            return;
        }
        // The zone-change callback runs after attachments and battlefield types are gone.
        // CollectLastKnownDeath consumes this observation after both readers have used it.
        if (!_movingDeaths.TryGetValue(deceased, out var observed) || !observed.WasCreature) return;
        foreach (var pending in _triggers.Collect(state, runtime, TriggerType.OnDestroyed,
                     "A creature died.", new[] { deceased }, BlackMarketRecipe.IsDeath))
            _waitingTriggers.Add(CaptureCounterSource(state, pending));
    }

    private void CollectLastKnownDeath(MatchState state, CardInstanceId deceased, IEffectRuntime runtime)
    {
        var name = state.Cards.GetDefinition(deceased).Name;
        var power = _movingDeaths.Remove(deceased, out var captured) ? captured.Power : null;
        if (state.Cards.Get(deceased) is not { IsFaceDown: false } card
            || !DeathCounterDrawRecipe.Knows(name) && name is not (HangarbackWalkerRecipe.Name or LifebloodHydraRecipe.Name or ChasmSkulkerTriggers.Name
                or VariableEntryCreatureFollowups.Goldvein or VariableEntryCreatureFollowups.Marketback
                or CorpseAugurRecipe.Name)) return;
        // CR 603.10a/608.2h: use the old creature's controller and last battlefield characteristics.
        foreach (var pending in _triggers.CollectSelfDeath(state, runtime, deceased, card.Controller,
                     "The creature died.", (definition, ability) => DeathCounterDrawRecipe.SupportsDraw(definition, ability)
                         || HangarbackWalkerRecipe.Supports(definition, ability) || LifebloodHydraRecipe.Supports(definition, ability) || ChasmSkulkerTriggers.Supports(definition, ability)
                         || CorpseAugurRecipe.SupportsDeath(definition, ability)
                         || VariableEntryCreatureFollowups.SupportsGoldvein(definition, ability)))
        {
            var amount = pending.Ability.Effects switch
            {
                [DrawCardsEffect { Value: DeathSourceCounterCount draw }] => card.CounterTotal(draw.Counter),
                [CreateTokenEffect { Amount: DeathSourceCounterCount tokens }] => card.CounterTotal(tokens.Counter),
                // Corpse Augur counts its target's graveyard at resolution; no bound amount is read.
                [DrawCardsEffect { Value: TargetGraveyardCreatureCount }, ..] => 0,
                _ when power is { } observed => Math.Max(0, observed),
                _ => throw new InvalidOperationException("The death trigger has no last-known power observation."),
            };
            _waitingTriggers.Add(CaptureCounterSource(state, pending, amount));
        }
    }

    private void SacrificeOriginalPhantasmalForces(EffectContext context)
    {
        var source = context.Resolution.Source;
        if (!_counterSources.TryGetValue(CounterSourceStackKey(context.Resolution.Id), out var original)
            || original.Source != source.Value)
            throw new InvalidOperationException("Phantasmal Forces has no bound source incarnation.");
        if (original.LastKnown is null && IncarnationOf(source) == original.Incarnation
            && context.State.Cards.TryGet(source) is { Zone.Kind: ZoneKind.Battlefield } card
            && card.Controller == context.Controller)
        {
            context.Log($"{context.Controller} sacrifices {MagicCardNames.Name(context, card)}.");
            context.Runtime.MoveCard(source, ZoneId.Of(ZoneKind.Graveyard, card.Owner));
        }
    }

    private IEffect[] BindCounterSourceEffects(IEffect[] program, EffectContext context)
    {
        if (MagaRecipe.TriggerSource(context.Resolution.Ability) is not null)
        {
            var source = context.Resolution.Source;
            if (!_counterSources.TryGetValue(CounterSourceStackKey(context.Resolution.Id), out var maga)
                || maga.Source != source.Value)
                throw new InvalidOperationException("Maga's entry trigger has no bound source.");
            var count = maga.LastKnown ?? (context.State.Cards.TryGet(source) is { Zone.Kind: ZoneKind.Battlefield } current
                && IncarnationOf(source) == maga.Incarnation ? current.CounterTotal(MagicCounters.PlusOnePlusOne)
                : throw new InvalidOperationException("Maga's departed source has no last-known counter total."));
            return count > 0 ? [new LoseLifeTargetPlayerEffect(count)] : [];
        }
        // The colored upkeep choice survives departure. Only its eventual instruction observes the source.
        if (ArmageddonClockRecipe.DrawSource(context.Resolution.Ability) is not null
            || ColoredUpkeepFor(context.Resolution.Ability) is not null) return program;
        // These bindings identify the original object; their executors interpret its last-known information.
        if (SmallCreatureReanimationRecipe.DeathSource(context.Resolution.Ability) is not null
            || EntryExploreRecipe.Source(context.Resolution.Ability) is not null) return program;
        if (EntryOtherCreatureCountersRecipe.Source(context.Resolution.Ability) is not null
            && program is [OtherCreatureCountersEffect])
        {
            var source = context.Resolution.Source;
            if (!_counterSources.TryGetValue(CounterSourceStackKey(context.Resolution.Id), out var captured)
                || captured.Source != source.Value)
                throw new InvalidOperationException("The entry counters trigger has no captured source incarnation.");
            // Only the original object is excluded. The same card entering again can receive a counter.
            var stillPresent = context.State.Cards.TryGet(source) is { Zone.Kind: ZoneKind.Battlefield }
                && IncarnationOf(source) == captured.Incarnation;
            return stillPresent ? program : [new OtherCreatureCountersEffect(excludeOriginal: false)];
        }
        if (EntryTeamBoostRecipe.ExcludingSource(context.Resolution.Ability) is not null
            && program is [ModifyControlledCreatureStatsEffect teamBoost])
        {
            var source = context.Resolution.Source;
            if (!_counterSources.TryGetValue(CounterSourceStackKey(context.Resolution.Id), out var captured)
                || captured.Source != source.Value)
                throw new InvalidOperationException("The entry team boost has no captured source incarnation.");
            var stillPresent = context.State.Cards.TryGet(source) is { Zone.Kind: ZoneKind.Battlefield }
                && IncarnationOf(source) == captured.Incarnation;
            return stillPresent ? program : [teamBoost.IncludingReturnedSource()];
        }
        var fromCast = HydroidKrasisRecipe.CastSource(context.Resolution.Ability) is not null;
        if (fromCast || LastKnownDeathSource(context.Resolution.Ability) is not null)
        {
            if (!_counterSources.TryGetValue(CounterSourceStackKey(context.Resolution.Id), out var observed)
                || observed.Source != context.Resolution.Source.Value || observed.LastKnown is not { } count
                || fromCast != observed.CastStack.HasValue)
                throw new InvalidOperationException("The trigger has no bound amount from its source.");
            if (fromCast) count /= 2;
            if (fromCast || LifebloodHydraRecipe.DeathSource(context.Resolution.Ability) is not null)
                return count == 0 ? [] : [new ChangeLifeEffect(count), new DrawCardsEffect(count)];
            return program is [CreateTokenEffect tokens]
                ? [new BattlefieldTokenGroupEffect(tokens.TokenDefinitionId, count, tokens.Tapped)] : [new DrawCardsEffect(count)];
        }
        if (VariableEntryCreatureActivations.IsHydraFire(context.Resolution.Ability))
            return [new DamageTargetEffect(1) { BoundSourceColors = BoundSourceColors(context.State, context.Resolution)
                ?? throw new InvalidOperationException("The damage ability has no bound source colors.") }];
        // These bindings validate protection, not the effect's amount or the source's presence.
        if (BattleCryRecipe.IsAttackTap(context.Resolution.Ability)
            || AttackCreatureUntapTrigger.Source(context.Resolution.Ability) is not null
            || TargetedEntryPrograms.HasColorBoundOptionalCreatureChoice(context.Resolution.Ability)
            || EntryCreatureAdjustmentRecipe.Source(context.Resolution.Ability) is not null
            || TargetedEntryPrograms.DamageEntrySource(context.Resolution.Ability) is not null) return program;
        if (program is [AngelicGuardianRecipe.ProtectDeclaredAttackersEffect])
            return [BindDeclaredAttackProtection(context)];
        if (OriginalPermanentTriggerSource(context.Resolution.Ability) is not null)
        {
            var source = context.Resolution.Source;
            if (!_counterSources.TryGetValue(CounterSourceStackKey(context.Resolution.Id), out var selfCounter) || selfCounter.Source != source.Value)
                throw new InvalidOperationException("The counter trigger has no bound source incarnation.");
            if (selfCounter.LastKnown is null && context.State.Cards.TryGet(source) is { Zone.Kind: ZoneKind.Battlefield }
                && IncarnationOf(source) == selfCounter.Incarnation) return program;
            if (FungusaurRecipe.TriggerSource(context.Resolution.Ability) is not null) return [];
            // Exclude only the original attacker; a new object made from that card can be a recipient.
            if (BattleCryRecipe.TriggerSource(context.Resolution.Ability) is not null && program is [BattleCryEffect])
                return [new BattleCryEffect(excludeOriginal: false)];
            // The cast watcher decides which payoff instructions do not need the original permanent.
            return SpellCastGrowthRecipe.EffectsWithoutOriginal(_pool, context.Resolution.Ability, program);
        }
        if (CreatureEntryCountDrawRecipe.UsesSourceIncarnation(context.Resolution.Ability)
            && program is [DrawCardsEffect { Value: CreatureEntryCountDraw draw }])
        {
            var source = context.Resolution.Source;
            if (!_counterSources.TryGetValue(CounterSourceStackKey(context.Resolution.Id), out var drawBinding)
                || drawBinding.Source != source.Value)
                throw new InvalidOperationException("The creature-count trigger has no captured source incarnation.");
            // CR 400.7: the old trigger excludes only its original object, not a returned card.
            var sameDinosaur = context.State.Cards.TryGet(source) is { Zone.Kind: ZoneKind.Battlefield }
                && IncarnationOf(source) == drawBinding.Incarnation;
            return sameDinosaur ? program : [new DrawCardsEffect(draw with { IncludeSource = true })];
        }
        if (UsesSelfSourceBinding(context.Resolution.Ability))
        {
            if (!_counterSources.TryGetValue(CounterSourceStackKey(context.Resolution.Id), out var original)
                || original.Source != context.Resolution.Source.Value) return [];
            var originalStillPresent = original.LastKnown is null
                && context.State.Cards.TryGet(context.Resolution.Source) is { Zone.Kind: ZoneKind.Battlefield } source
                && IncarnationOf(source.Id) == original.Incarnation;
            // CR 113.7a and 400.7: the group effect survives its source and excludes only the old object.
            if (VariableEntryCreatureActivations.SharesCounter(context.Resolution.Ability))
                return originalStillPresent ? program : [new OtherCreatureCountersEffect(excludeOriginal: false)];
            if (VariableEntryCreatureActivations.BoostsOtherElves(context.Resolution.Ability))
            {
                var boost = original.LastKnown ?? (originalStillPresent
                    ? context.State.Cards.Get(context.Resolution.Source).CounterTotal(MagicCounters.PlusOnePlusOne)
                    : throw new InvalidOperationException("Haldir's departed source has no last-known counter total."));
                return [new HaldirElfBoostEffect(boost, excludeOriginal: originalStillPresent)];
            }
            // CR 611.2b: if the original object has already left, this duration never begins.
            if (GaeasLiegeRecipe.IsActivation(context.Resolution.Ability))
                return originalStillPresent ? [new GaeasLiegeRecipe.MakeForestEffect(ApplyLiegeForest)] : [];
            return originalStillPresent ? program : [];
        }
        if (context.Resolution.Ability is not TriggeredAbility ability
            || ability.Effects is [EntryLandPaymentEffect] // Uses the binding only if the payment is declined.
            || context.State.Cards.TryGet(context.Resolution.Source) is not { } physical
            || _pool.Find(physical.DefinitionId) is not { } definition
            || !UsesCounterSourceBinding(definition, ability)) return program;
        var key = CounterSourceStackKey(context.Resolution.Id);
        if (!_counterSources.TryGetValue(key, out var binding) || binding.Source != context.Resolution.Source.Value)
            throw new InvalidOperationException("The counter-source trigger has no captured source binding.");
        var card = context.State.Cards.Get(context.Resolution.Source);
        var same = card.Zone.Kind == ZoneKind.Battlefield && IncarnationOf(card.Id) == binding.Incarnation;
        if (ability.Effects is [RemoveDepletionFromSourceEffect]) return same ? program : [];
        if (BlackMarketRecipe.IsDeath(definition, ability))
        {
            if (same) return program;
            context.Log("The source is no longer the same permanent; no charge counter is placed.");
            return [];
        }
        var amount = same ? card.CounterTotal("charge") : binding.LastKnown
            ?? throw new InvalidOperationException("The departed counter source has no last-known counter value.");
        if (amount > 0) return [new AddManaEffect(MagicColors.Black, amount)];
        context.Log("The source has no counters, so it adds no mana.");
        return [];
    }

    private void SweepCounterSources(MatchState state)
    {
        if (_counterSources.Count == 0) return;
        var live = _waitingTriggers.Select(pending => CounterSourcePendingKey(pending.Id))
            .Concat(state.Stack.Select(entry => CounterSourceStackKey(entry.Resolution.Id))).ToHashSet(StringComparer.Ordinal);
        foreach (var key in _counterSources.Keys.Where(key => !live.Contains(key)).ToArray()) _counterSources.Remove(key);
    }

    private void CaptureCounterSources(MatchState state, IDictionary<string, long> counters)
    {
        SweepCounterSources(state);
        counters[CounterSourceCount] = _counterSources.Count;
        counters[CounterSourceOrderQuestion] = _waitingTriggers.Any(pending => _counterSources.ContainsKey(CounterSourcePendingKey(pending.Id)))
            && state.PendingDecisions.FirstOrDefault(question => question.AbilityId == EntryTriggerOrderAbility) is { } order ? order.Id.Value : 0;
        foreach (var binding in _counterSources.Values) counters[CounterSourceKey(binding)] = 1;
    }

    private static bool TryReadCounterSources(IReadOnlyDictionary<string, long> counters,
        out Dictionary<string, CounterSourceBinding> bindings, out string? error)
    {
        bindings = new(StringComparer.Ordinal); error = null;
        counters.TryGetValue(CounterSourceCount, out var count);
        if (count < 0 || count > int.MaxValue
            || counters.TryGetValue(CounterSourceOrderQuestion, out var question) && question < 0) return InvalidCounterSourceSnapshot(out error);
        foreach (var (key, value) in counters)
        {
            if (!key.StartsWith(CounterSourcePrefix, StringComparison.Ordinal)) continue;
            CounterSourceBinding? binding;
            try { binding = JsonSerializer.Deserialize<CounterSourceBinding>(Encoding.UTF8.GetString(Convert.FromBase64String(key[CounterSourcePrefix.Length..]))); }
            catch (Exception exception) when (exception is JsonException or FormatException) { return InvalidCounterSourceSnapshot(out error); }
            if (binding is null || string.IsNullOrEmpty(binding.Key) || binding.Source <= 0 || binding.Incarnation < 0
                || binding.LastKnown < 0 || binding.CastStack is <= 0 || value != 1 || key != CounterSourceKey(binding)
                || !(binding.Key.StartsWith("p:", StringComparison.Ordinal) || binding.Key.StartsWith("s:", StringComparison.Ordinal))
                || !bindings.TryAdd(binding.Key, binding)) return InvalidCounterSourceSnapshot(out error);
        }
        return bindings.Count == count || InvalidCounterSourceSnapshot(out error);
    }

    private void RestoreCounterSources(IReadOnlyDictionary<string, long> counters)
    {
        if (!TryReadCounterSources(counters, out var bindings, out var error)) throw new ArgumentException(error, nameof(counters));
        _counterSources.Clear(); foreach (var pair in bindings) _counterSources.Add(pair.Key, pair.Value);
    }

    private bool TryValidateCounterSourceSnapshot(MatchSnapshot.SnapshotState state, out string? error)
    {
        if (!TryReadCounterSources(state.ModuleCounters, out var bindings, out error)
            || !TryReadEntryTriggerCounters(state.ModuleCounters, out _, out var waiting, out error)) return false;
        if (bindings.Count != 0)
        {
            // A structurally valid binding is unsafe if the next push can reuse its live ID.
            if (!state.ModuleCounters.TryGetValue(AbilityCounter, out var nextAbility) || nextAbility <= 0
                || !state.ModuleCounters.TryGetValue(StackCounter, out var nextStack) || nextStack <= 0)
                return InvalidCounterSourceSnapshot(out error);
            var liveAbilities = new HashSet<long>(); var liveStackItems = new HashSet<long>();
            foreach (var entry in state.Stack)
                if (entry.Ability <= 0 || entry.Id <= 0 || !liveAbilities.Add(entry.Ability) || !liveStackItems.Add(entry.Id)
                    || nextAbility <= entry.Ability || nextStack <= entry.Id)
                    return InvalidCounterSourceSnapshot(out error);
        }
        var expected = new HashSet<string>(StringComparer.Ordinal);
        var casts = new HashSet<long>();
        bool Check(string key, long source, PlayerId controller, TriggeredAbility ability, long? triggerStackId = null,
            bool continuingExplore = false, EventController? witness = null, long? suspended = null,
            MatchSnapshot.SnapshotStackEntry? stack = null)
        {
            var cards = state.Cards.Where(card => card.Id == source).ToArray();
            var counted = CreatureEntryCountDrawRecipe.UsesSourceIncarnation(ability);
            var death = LastKnownDeathSource(ability);
            var originalPermanent = OriginalPermanentTriggerSource(ability);
            var fromCast = HydroidKrasisRecipe.CastSource(ability);
            var clockDraw = ArmageddonClockRecipe.DrawSource(ability);
            var mine = HowlingMineRecipe.Source(ability);
            var entryDamage = TargetedEntryPrograms.DamageEntrySource(ability);
            var magaEntry = MagaRecipe.TriggerSource(ability);
            var explore = EntryExploreRecipe.Source(ability);
            var groupCounters = EntryOtherCreatureCountersRecipe.Source(ability);
            var otherTeamBoost = EntryTeamBoostRecipe.ExcludingSource(ability);
            var guardian = AngelicGuardianRecipe.TriggerSource(ability);
            var force = ForceOfNatureRecipe.IsUpkeep(ability);
            var phantasmal = PhantasmalForcesRecipe.IsUpkeep(ability);
            var fungusaur = FungusaurRecipe.TriggerSource(ability) is not null;
            var independent = death ?? originalPermanent ?? fromCast ?? clockDraw ?? mine ?? magaEntry ?? entryDamage
                ?? TargetedEntryPrograms.ColorBoundSource(ability)
                ?? explore ?? groupCounters ?? otherTeamBoost
                ?? ColoredUpkeepPrinting(ability)
                ?? (counted ? CreatureEntryCountDrawRecipe.TriggerSource(ability) : null);
            var definitionId = cards.Length == 1 ? cards[0].DefinitionId : cards.Length == 0
                && (mine is not null ? HasSavedEntryDeparture(state, source, mine, controller, resolving: suspended is not null)
                    : guardian is null ? state.Players.Any(player => player.HasLost)
                    : HasSavedEntryDeparture(state, source, guardian, controller)) ? independent : null;
            if (definitionId is null || _pool.Find(definitionId) is not { } definition
                || !UsesCounterSourceBinding(definition, ability)
                || SpellCastGrowthRecipe.TriggerSource(ability) is not null && !SpellCastGrowthRecipe.Accept(_pool, definition)
                || BattleCryRecipe.TriggerSource(ability) is not null && !BattleCryRecipe.Accept(_pool, definition)
                || guardian is not null && (!AngelicGuardianRecipe.Accept(_pool, definition)
                    || !SavedTriggerSourcePlacementMatches(state, source)
                    || cards is [{ } present] && (!state.Players.Any(player => player.Id == present.Owner.Value && !player.HasLost)
                        || state.ModuleCounters.ContainsKey(FixedEntryManaSourceKey(source, guardian, controller))))
                || OptionalCreatureTapRecipe.TriggerSource(ability) is not null && !OptionalCreatureTapRecipe.Accept(_pool, definition)
                || AttackCreatureUntapTrigger.Source(ability) is not null && !ImportedTextCoverage.AcceptAttackAloneCreature(_pool, definition)
                || EntryBounceRecipe.SunCeSource(ability) is not null && !ImportedTextCoverage.AcceptEntryBounce(_pool, definition)
                || EntryCreatureAdjustmentRecipe.Source(ability) is not null && !EntryCreatureAdjustmentRecipe.Accept(_pool, definition)
                || !state.Players.Any(player => player.Id == controller.Value
                    && (!player.HasLost || continuingExplore || mine is not null && suspended is not null))
                || !state.TurnOrder.Contains(controller.Value) || !expected.Add(key)
                || !bindings.TryGetValue(key, out var binding) || binding.Source != source) return false;
            if (binding.SelfFlying is not null || binding.Liege is not null || binding.ObserveDoom != (clockDraw is not null)
                || (binding.AttackDeclaration is not null) != (guardian is not null)
                || binding.ForceOwner.HasValue != force || binding.FungusaurOwner.HasValue != fungusaur
                || binding.PhantasmalOwner.HasValue != phantasmal || mine is null && binding.MineDecision is not null) return false;
            if (mine is not null)
                return ValidateHowlingMineBinding(state, definition, binding, witness, suspended, stack, ability, cards.SingleOrDefault());
            if (force && (source >= state.NextCardId || !SavedTriggerSourcePlacementMatches(state, source)
                || !state.Players.Any(player => player.Id == binding.ForceOwner && player.HasLost == (cards.Length == 0))
                || cards is [var presentForce] && (presentForce.Owner.Value != binding.ForceOwner
                    || presentForce.Zone.Kind == ZoneKind.Battlefield && (presentForce.Zone != ZoneId.Battlefield
                        || !state.Players.Any(player => player.Id == presentForce.Controller.Value && !player.HasLost))))) return false;
            if (fungusaur && (!FungusaurRecipe.Accept(_pool, definition) || source >= state.NextCardId
                || !SavedTriggerSourcePlacementMatches(state, source)
                || !state.Players.Any(player => player.Id == binding.FungusaurOwner && player.HasLost == (cards.Length == 0))
                || cards is [var physical] && (physical.Owner.Value != binding.FungusaurOwner
                    || physical.Zone.Kind == ZoneKind.Battlefield && (physical.Zone != ZoneId.Battlefield
                        || !state.Players.Any(player => player.Id == physical.Controller.Value && !player.HasLost))))) return false;
            if (phantasmal && (!PhantasmalForcesRecipe.Accept(_pool, definition) || source >= state.NextCardId
                || !SavedTriggerSourcePlacementMatches(state, source)
                || binding.Incarnation > state.ModuleCounters.GetValueOrDefault(AuraIncarnationSequenceCounter)
                || !state.Players.Any(player => player.Id == binding.PhantasmalOwner && player.HasLost == (cards.Length == 0))
                || cards is [var physicalSource] && (physicalSource.Owner.Value != binding.PhantasmalOwner
                    || physicalSource.Zone.Kind == ZoneKind.Battlefield && (physicalSource.Zone != ZoneId.Battlefield
                        || !state.Players.Any(player => player.Id == physicalSource.Controller.Value && !player.HasLost))))) return false;
            if (clockDraw is not null || entryDamage is not null || force)
            {
                var accepted = clockDraw is not null ? ArmageddonClockRecipe.Accept(_pool, definition)
                    : force ? ForceOfNatureRecipe.Accept(_pool, definition)
                    : RaidEntryRecipe.IsDamage(ability) ? RaidEntryRecipe.Accept(_pool, definition)
                    : EntryOneDamageRecipe.Source(ability) is not null ? EntryOneDamageRecipe.Accept(_pool, definition)
                    : EntryCreatureAdjustmentRecipe.DamageSource(ability) is not null ? EntryCreatureAdjustmentRecipe.Accept(_pool, definition)
                    : OmenEnchantmentRecipe.Accept(_pool, definition);
                if (!accepted
                    || binding.CastStack is not null
                    || binding.Incarnation > state.ModuleCounters.GetValueOrDefault(AuraIncarnationSequenceCounter))
                    return false;
                var currentClock = state.ModuleCounters.GetValueOrDefault(AuraIncarnationKey(new CardInstanceId(source)));
                if (cards is [{ Zone.Kind: ZoneKind.Battlefield }] && currentClock == binding.Incarnation)
                    return binding.LastKnown is null && binding.DamageSource is null;
                return (cards.Length == 0 || currentClock > binding.Incarnation) && binding.LastKnown.HasValue
                    && binding.DamageSource is { } damage && damage.ColorMask >= 0
                    && damage.ColorMask < (1 << MagicKeywords.ProtectionColors.All.Count)
                    && (entryDamage is null || binding.LastKnown == damage.ColorMask)
                    && state.Players.Any(player => player.Id == damage.Controller);
            }
            if (binding.DamageSource is not null) return false;
            if (fromCast is not null)
                return binding.CastStack is { } castId && casts.Add(castId)
                    && binding.Incarnation <= state.ModuleCounters.GetValueOrDefault(AuraIncarnationSequenceCounter)
                    && ValidKrasisCastBinding(state, definition, binding, controller, triggerStackId);
            if (binding.CastStack is not null) return false;
            if (groupCounters is not null || otherTeamBoost is not null)
            {
                if (!(groupCounters is not null ? EntryOtherCreatureCountersRecipe.Accept(_pool, definition)
                        : EntryTeamBoostRecipe.Accept(_pool, definition))
                    || binding.Incarnation > state.ModuleCounters.GetValueOrDefault(AuraIncarnationSequenceCounter)) return false;
                var incarnation = state.ModuleCounters.GetValueOrDefault(AuraIncarnationKey(new CardInstanceId(source)));
                return cards is [{ Zone.Kind: ZoneKind.Battlefield }] && incarnation == binding.Incarnation
                    ? binding.LastKnown is null
                    : (cards.Length == 0 || incarnation > binding.Incarnation) && binding.LastKnown == 0;
            }
            if (explore is not null)
            {
                if (!EntryExploreRecipe.Accept(_pool, definition)
                    || binding.Incarnation > state.ModuleCounters.GetValueOrDefault(AuraIncarnationSequenceCounter)) return false;
                var incarnation = state.ModuleCounters.GetValueOrDefault(AuraIncarnationKey(new CardInstanceId(source)));
                return cards is [{ Zone.Kind: ZoneKind.Battlefield }] && incarnation == binding.Incarnation
                    ? binding.LastKnown is null
                    : (cards.Length == 0 || incarnation > binding.Incarnation)
                        && binding.LastKnown is { } last && state.Players.Any(player => player.Id == last);
            }
            if (SmallCreatureReanimationRecipe.DeathSource(ability) is not null
                && (binding.LastKnown != 0 || !SmallCreatureReanimationRecipe.Accept(_pool, definition))) return false;
            // Both Veteran triggers share the departure observation; color-bound targets read it.
            if (definition.Name == BattleCryRecipe.Veteran || TargetedEntryPrograms.UsesSourceColors(ability))
            {
                var incarnation = state.ModuleCounters.GetValueOrDefault(AuraIncarnationKey(new CardInstanceId(source)));
                var maxMask = (1 << MagicKeywords.ProtectionColors.All.Count) - 1;
                if (binding.Incarnation > state.ModuleCounters.GetValueOrDefault(AuraIncarnationSequenceCounter)) return false;
                if (cards is [{ Zone.Kind: ZoneKind.Battlefield }] && incarnation == binding.Incarnation) return binding.LastKnown is null;
                return (cards.Length == 0 || incarnation > binding.Incarnation) && binding.LastKnown is { } mask && mask >= 0 && mask <= maxMask;
            }
            if (magaEntry is not null)
            {
                if (!VariableEntryCreatureRecipe.Accept(_pool, definition)
                    || binding.Incarnation > state.ModuleCounters.GetValueOrDefault(AuraIncarnationSequenceCounter)) return false;
                if (cards.Length == 0) return binding.LastKnown.HasValue;
                var currentMaga = state.ModuleCounters.GetValueOrDefault(AuraIncarnationKey(new CardInstanceId(source)));
                return cards[0].Zone.Kind == ZoneKind.Battlefield && currentMaga == binding.Incarnation
                    ? binding.LastKnown is null : currentMaga > binding.Incarnation && binding.LastKnown.HasValue;
            }
            if (cards.Length == 0) return (death is null ? binding.LastKnown == 0 : binding.LastKnown.HasValue)
                && binding.Incarnation <= state.ModuleCounters.GetValueOrDefault(AuraIncarnationSequenceCounter);
            state.ModuleCounters.TryGetValue(AuraIncarnationKey(new CardInstanceId(source)), out var current);
            var same = cards[0].Zone.Kind == ZoneKind.Battlefield && current == binding.Incarnation;
            if (death is not null) return current > binding.Incarnation && binding.LastKnown.HasValue;
            return same ? binding.LastKnown is null : current > binding.Incarnation && binding.LastKnown.HasValue
                && (!phantasmal && !counted && originalPermanent is null && ability.Effects is not ([RemoveDepletionFromSourceEffect] or [EntryLandPaymentEffect]) || binding.LastKnown == 0);
        }
        foreach (var pending in waiting)
        {
            var maga = MagaRecipe.TriggerSource(pending.Ability) is not null;
            var targetsCard = TargetedEntryPrograms.UsesSourceColors(pending.Ability)
                || TargetedEntryPrograms.IsSmallCreatureReanimation(pending.Ability);
            if (LastKnownDeathSource(pending.Ability) is null && OriginalPermanentTriggerSource(pending.Ability) is null
                && !maga && !targetsCard && ArmageddonClockRecipe.DrawSource(pending.Ability) is null
                && !HowlingMineRecipe.IsTrigger(pending.Ability)
                && ColoredUpkeepFor(pending.Ability) is null
                && EntryExploreRecipe.Source(pending.Ability) is null
                && EntryOtherCreatureCountersRecipe.Source(pending.Ability) is null
                && EntryTeamBoostRecipe.ExcludingSource(pending.Ability) is null
                && HydroidKrasisRecipe.CastSource(pending.Ability) is null
                && (_pool.Find(state.Cards.FirstOrDefault(card => card.Id == pending.Source.Value)?.DefinitionId ?? string.Empty) is not { } definition
                    || !UsesCounterSourceBinding(definition, pending.Ability))) continue;
            if (pending.EventSubjects.Count != 0 || (maga || targetsCard ? !pending.Targets.SequenceEqual(pending.Ability.Targets)
                    : pending.Targets.Count != 0 || pending.TargetDecisionId is not null)
                || !Check(CounterSourcePendingKey(pending.Id), pending.Source.Value, pending.Controller, pending.Ability,
                    witness: pending.EventController))
                return InvalidCounterSourceSnapshot(out error);
        }
        try
        {
            foreach (var entry in state.Stack)
            {
                var decoded = ParseCardAbility(entry.AbilityJson);
                if (decoded is ActivatedAbility activation && UsesActivationSourceBinding(activation))
                {
                    // The older engine could save a queued Goblin pump without color binding, but
                    // could not admit any of these Ward printings. Keep those saves readable.
                    if (GoblinSacrificePumpRecipe.IsActivation(activation)
                        && !bindings.ContainsKey(CounterSourceStackKey(new AbilityInstanceId(entry.Ability)))
                        && !state.Cards.Any(card => WardRecipe.ForPrinting(card.DefinitionId) is not null)) continue;
                    if (!ValidateSelfSourceActivation(state, entry, activation, bindings, expected))
                        return InvalidCounterSourceSnapshot(out error);
                    continue;
                }
                if (decoded is TriggeredAbility damage && TargetedEntryPrograms.DamageEntrySource(damage) is not null)
                {
                    // Raid entries already get their own validation of their disjoint target channels.
                    if (!RaidEntryRecipe.IsDamage(damage) && !ValidIndependentEntryDamageStackEntry(state, entry, damage.Targets is [DamageTargetSpec])
                        || !Check(CounterSourceStackKey(new AbilityInstanceId(entry.Ability)), entry.SourceCard, entry.Controller, damage))
                        return InvalidCounterSourceSnapshot(out error);
                    continue;
                }
                if (decoded is not TriggeredAbility ability
                    || (!ability.Id.Contains("black-market|", StringComparison.Ordinal)
                        && ability.Effects is not ([RemoveDepletionFromSourceEffect] or [EntryLandPaymentEffect])
                        && !CreatureEntryCountDrawRecipe.UsesSourceIncarnation(ability)
                        && LastKnownDeathSource(ability) is null && OriginalPermanentTriggerSource(ability) is null
                        && OptionalCreatureTapRecipe.TriggerSource(ability) is null
                        && AttackCreatureUntapTrigger.Source(ability) is null
                        && !RaidEntryRecipe.IsBounce(ability)
                        && EntryBounceRecipe.SunCeSource(ability) is null
                        && EntryCreatureAdjustmentRecipe.Source(ability) is null
                        && EntryExploreRecipe.Source(ability) is null
                        && EntryOtherCreatureCountersRecipe.Source(ability) is null
                        && EntryTeamBoostRecipe.ExcludingSource(ability) is null
                        && ArmageddonClockRecipe.DrawSource(ability) is null
                        && !HowlingMineRecipe.IsTrigger(ability)
                        && ColoredUpkeepFor(ability) is null
                        && MagaRecipe.TriggerSource(ability) is null
                        && HydroidKrasisRecipe.CastSource(ability) is null)) continue;
                var plain = ResolutionSerializer.DeserializeResolution(entry.ResolutionJson, JsonSerializerOptions.Default);
                var maga = MagaRecipe.TriggerSource(ability) is not null;
                var targetsCard = TargetedEntryPrograms.UsesSourceColors(ability)
                    || TargetedEntryPrograms.IsSmallCreatureReanimation(ability);
                if (entry.Kind != StackItemKind.TriggeredAbility || plain is null || plain.Id.Value != entry.Ability
                    || plain.Source.Value != entry.SourceCard || plain.Controller != entry.Controller
                    || plain.Targets?.Count != (targetsCard ? 1 : 0) || plain.StackTargets is not { Count: 0 }
                    || targetsCard && (!plain.Targets![0].IsValid
                        || plain.Targets[0].Value == entry.SourceCard && EntryCreatureAdjustmentRecipe.ExcludesSource(ability)
                        || !state.ModuleCounters.ContainsKey(AuraTargetLockKey(plain.Id, 0))
                        || state.ModuleCounters.ContainsKey(AuraTargetLockKey(plain.Id, 1))
                        || state.PendingPayments.Any(payment => payment.ResolutionId == entry.Ability))
                    || (maga ? plain.PlayerTargets is not [var target] || !state.Players.Any(player => player.Id == target.Value)
                        || state.PendingPayments.Any(payment => payment.ResolutionId == entry.Ability) : plain.PlayerTargets is not { Count: 0 })
                    || plain.ChosenModes is not { Count: 0 }
                    || plain.SuspendedDecisionId is not null && EntryBounceRecipe.SunCeSource(ability) is not null
                        && entry.Id != state.Stack.LastOrDefault()?.Id
                    || plain.SuspendedDecisionId is not null && ability.Effects is not [EntryLandPaymentEffect]
                        && EntryExploreRecipe.Source(ability) is null
                        && !TargetedEntryPrograms.HasColorBoundOptionalCreatureChoice(ability)
                        && ColoredUpkeepFor(ability) is null
                        && SpellCastGrowthRecipe.TerminalHeroicScry(ability) is null
                        && !CreatureEntryCountDrawRecipe.UsesSourceIncarnation(ability) && DeathCounterDrawRecipe.DrawSource(ability) is null
                        && LifebloodHydraRecipe.DeathSource(ability) is null
                        && HydroidKrasisRecipe.CastSource(ability) is null
                        && !HowlingMineRecipe.IsTrigger(ability)
                    || !Check(CounterSourceStackKey(plain.Id), entry.SourceCard, entry.Controller, ability, entry.Id,
                        continuingExplore: EntryExploreRecipe.Source(ability) is not null && plain.SuspendedDecisionId is not null,
                        witness: plain.EventController, suspended: plain.SuspendedDecisionId, stack: entry))
                    return InvalidCounterSourceSnapshot(out error);
            }
        }
        catch (Exception exception) when (exception is JsonException or ArgumentException) { return InvalidCounterSourceSnapshot(out error); }
        if (!expected.SetEquals(bindings.Keys)) return InvalidCounterSourceSnapshot(out error);
        return ValidateCounterSourceOrder(state, waiting, bindings, out error);
    }

    private static bool ValidIndependentEntryDamageStackEntry(MatchSnapshot.SnapshotState state, MatchSnapshot.SnapshotStackEntry entry,
        bool acceptsPlayer)
    {
        var plain = ResolutionSerializer.DeserializeResolution(entry.ResolutionJson, JsonSerializerOptions.Default);
        if (entry.Kind != StackItemKind.TriggeredAbility || entry.SourceCard <= 0 || entry.SourceCard >= state.NextCardId
            || plain is not { Targets: not null, PlayerTargets: not null, StackTargets.Count: 0, ChosenModes.Count: 0, SuspendedDecisionId: null }
            || plain.Id.Value != entry.Ability || plain.Source.Value != entry.SourceCard || plain.Controller != entry.Controller
            || state.PendingPayments.Any(payment => payment.ResolutionId == entry.Ability)
            || state.ModuleCounters.ContainsKey(AuraTargetLockKey(plain.Id, 1))) return false;
        var locked = state.ModuleCounters.ContainsKey(AuraTargetLockKey(plain.Id, 0));
        // Keep a stale lock if the original target left: the game will reject it on resolution.
        return locked ? plain.Targets is [var card] && card.IsValid && card.Value < state.NextCardId && plain.PlayerTargets.Count == 0
            : acceptsPlayer && plain.Targets.Count == 0 && plain.PlayerTargets is [var player] && state.Players.Any(seat => seat.Id == player.Value);
    }

    private bool ValidateSelfSourceActivation(MatchSnapshot.SnapshotState state, MatchSnapshot.SnapshotStackEntry entry,
        ActivatedAbility ability, IReadOnlyDictionary<string, CounterSourceBinding> bindings, ISet<string> expected)
    {
        if (AetherSpellbombRecipe.Source(ability) is not null)
        {
            // The paid source can move again in response, so its current zone alone cannot
            // prove which physical artifact was sacrificed. The departure hook records zero.
            var sourceKey = CounterSourceStackKey(new AbilityInstanceId(entry.Ability));
            return expected.Add(sourceKey) && bindings.TryGetValue(sourceKey, out var source)
                && source == new CounterSourceBinding(sourceKey, entry.SourceCard, source.Incarnation, 0)
                && source.Incarnation <= state.ModuleCounters.GetValueOrDefault(AuraIncarnationSequenceCounter);
        }
        var saved = ResolutionSerializer.DeserializeResolution(entry.ResolutionJson, JsonSerializerOptions.Default);
        var hydraFire = VariableEntryCreatureActivations.IsHydraFire(ability);
        var variableChoices = hydraFire || VariableEntryCreatureActivations.RequiresSorceryTiming(ability);
        var colorBound = UsesSourceProtectionBinding(ability);
        var paidSelfSacrifice = UsesPaidSelfSacrificeColorBinding(ability);
        var monger = MongerDamageRecipe.ActivationSource(ability);
        var sailmonger = SailmongerRecipe.ActivationSource(ability);
        var defensive = PublicDefensiveActivationRecipe.SanctuarySource(ability) ?? PublicDefensiveActivationRecipe.WallSource(ability);
        var publicDiscard = PublicDiscardActivationRecipe.ProwlerSource(ability) ?? PublicDiscardActivationRecipe.ClusterSource(ability);
        var keywordLoss = PublicKeywordLossRecipe.ActivationSource(ability);
        var preventionLoss = GlitteringCatRecipe.ActivationSource(ability);
        var hourglass = InfiniteHourglassRecipe.ActivationSource(ability);
        var clock = ArmageddonClockRecipe.ActivationSource(ability);
        var loremage = OriqLoremageRecipe.Source(ability);
        if (entry.Kind != StackItemKind.ActivatedAbility || saved is null || saved.Id.Value != entry.Ability
            || saved.Source.Value != entry.SourceCard || saved.Controller != entry.Controller
            || (variableChoices ? !VariableEntryCreatureActivations.HasPrintedChoices(ability, saved.Targets, saved.StackTargets,
                    saved.PlayerTargets, saved.ChosenModes) : saved.Targets?.Count != (colorBound ? 1 : 0)
                    || saved.StackTargets is not { Count: 0 } || saved.PlayerTargets is not { Count: 0 } || saved.ChosenModes is not { Count: 0 })
            || (saved.SuspendedDecisionId is not null && loremage is null) || !state.TurnOrder.Contains(entry.Controller.Value)
            || !state.Players.Any(player => player.Id == entry.Controller.Value && !player.HasLost)) return false;
        var key = CounterSourceStackKey(saved.Id);
        if (!expected.Add(key) || !bindings.TryGetValue(key, out var binding) || binding.Source != entry.SourceCard || binding.CastStack is not null || binding.ObserveDoom
            || binding.ForceOwner is not null || binding.FungusaurOwner is not null || binding.PhantasmalOwner is not null
            || binding.Incarnation > state.ModuleCounters.GetValueOrDefault(AuraIncarnationSequenceCounter)) return false;
        if (monger is null ? binding.DamageSource is not null
            : binding.LastKnown is null ? binding.DamageSource is not null
            : binding.LastKnown != 0 || binding.DamageSource is not { } damage
                || damage.ColorMask < 0 || damage.ColorMask >= (1 << MagicKeywords.ProtectionColors.All.Count)
                || !state.Players.Any(player => player.Id == damage.Controller)) return false;
        var elfBoost = VariableEntryCreatureActivations.BoostsOtherElves(ability);
        if (elfBoost && binding.LastKnown < 0) return false;
        var maxLastKnown = elfBoost ? int.MaxValue
            : UsesFullSourceColorBinding(ability) ? (1 << MagicKeywords.ProtectionColors.All.Count) - 1 : colorBound ? 1 : 0;
        if (colorBound && ((saved.Targets?.Count == 1) != state.ModuleCounters.ContainsKey(AuraTargetLockKey(saved.Id, 0))
            || binding.LastKnown < 0 || binding.LastKnown > maxLastKnown)) return false;
        var cards = state.Cards.Where(card => card.Id == entry.SourceCard).ToArray();
        var liegeSource = GaeasLiegeRecipe.ActivationSource(ability);
        var liege = liegeSource is not null;
        if (liege != (binding.Liege is not null)) return false;
        if (liege || SelfFlyingRecipe.Source(ability) is not null)
        {
            var sourceId = liegeSource ?? SelfFlyingRecipe.Source(ability)!;
            var owned = liege ? binding.Liege?.Source : binding.SelfFlying;
            if (owned is null || owned.Activator != entry.Controller || owned.DefinitionId != sourceId
                || binding.TeamBoost is not null || binding.AttackDeclaration is not null || entry.SourceCard >= state.NextCardId
                || _pool.Find(sourceId) is not { } printed
                || (liege ? binding.SelfFlying is not null || !GaeasLiegeRecipe.Accept(_pool, printed)
                    || !HasValidLiegeTarget(state, entry, saved, binding.Liege!)
                    : !SelfFlyingRecipe.Accept(_pool, printed) || !SelfFlyingRecipe.Supports(printed, ability))
                || state.Players.Where(player => player.Id == owned.Owner.Value).ToArray() is not [var owner]
                || !SavedTriggerSourcePlacementMatches(state, entry.SourceCard)) return false;
            var departed = binding.LastKnown is { } lastKnown && lastKnown >= 0 && lastKnown <= maxLastKnown;
            if (cards.Length == 0) return owner.HasLost && departed;
            if (cards is not [var physical] || owner.HasLost || physical.Owner != owned.Owner
                || physical.DefinitionId != sourceId) return false;
            var onBattlefield = physical.Zone.Kind == ZoneKind.Battlefield;
            // The current controller may differ from the activator, but a permanent cannot remain
            // under a departed seat's control. A matching pile does not make a scoped zone valid.
            if (onBattlefield && (physical.Zone != ZoneId.Battlefield
                || !state.Players.Any(player => player.Id == physical.Controller.Value && !player.HasLost))) return false;
            var current = state.ModuleCounters.GetValueOrDefault(AuraIncarnationKey(new CardInstanceId(entry.SourceCard)));
            return onBattlefield && current == binding.Incarnation
                ? binding.LastKnown is null : current > binding.Incarnation && departed;
        }
        if (binding.SelfFlying is not null) return false;
        if (PaidTeamBoostRecipe.Source(ability) is { } paidSource)
        {
            if (binding.TeamBoost is not { } boost || boost.Activator != entry.Controller || boost.DefinitionId != paidSource
                || entry.SourceCard >= state.NextCardId || binding.AttackDeclaration is not null
                || _pool.Find(paidSource) is not { } printed || !PaidTeamBoostRecipe.Accept(_pool, printed)
                || state.Players.Where(player => player.Id == boost.Owner.Value).ToArray() is not [var owner]) return false;
            // Departing the battlefield records LastKnown = 0; removing the owner's objects from
            // the game may also delete the card, without a zone move or a new incarnation.
            if (cards.Length == 0) return owner.HasLost && binding.LastKnown == 0;
            if (cards is not [var physical] || owner.HasLost || physical.Owner != boost.Owner
                || physical.DefinitionId != paidSource) return false;
            var current = state.ModuleCounters.GetValueOrDefault(AuraIncarnationKey(new CardInstanceId(entry.SourceCard)));
            // The boost belongs to the activator even if the card has a different current controller.
            return physical.Zone.Kind == ZoneKind.Battlefield && current == binding.Incarnation
                ? binding.LastKnown is null : current > binding.Incarnation && binding.LastKnown == 0;
        }
        if (binding.TeamBoost is not null) return false;
        if (cards.Length == 0 && loremage is not null)
            return binding.LastKnown == 0 && HasSavedEntryDeparture(state, entry.SourceCard, loremage, entry.Controller);
        if (cards.Length == 0 && elfBoost)
            return binding.LastKnown.HasValue && state.Players.Any(player => player.HasLost)
                && VariableEntryCreatureActivations.DefinitionId(ability) is { } elfSource
                && _pool.Find(elfSource) is { } haldir && VariableEntryCreatureRecipe.Accept(_pool, haldir);
        // A removed source must still provide its last known color for protection.
        if (cards.Length == 0)
            return monger is not null
                ? binding.DamageSource is not null && _pool.Find(monger) is { } removed
                    && MongerDamageRecipe.Supports(removed, ability) && MongerDamageRecipe.Accept(_pool, removed)
                : sailmonger is not null
                    ? binding.LastKnown.HasValue && _pool.Find(sailmonger) is { } sailor
                        && SailmongerRecipe.Supports(sailor, ability) && SailmongerRecipe.Accept(_pool, sailor)
                : defensive is not null
                    ? binding.LastKnown.HasValue && binding.LastKnown <= maxLastKnown && _pool.Find(defensive) is { } defender
                        && PublicDefensiveActivationRecipe.Supports(defender, ability) && PublicDefensiveActivationRecipe.Accept(_pool, defender)
                : publicDiscard is not null
                    ? binding.LastKnown == 0 && _pool.Find(publicDiscard) is { } discarder
                        && PublicDiscardActivationRecipe.Supports(discarder, ability) && PublicDiscardActivationRecipe.Accept(_pool, discarder)
                : keywordLoss is not null
                    ? binding.LastKnown == 0 && _pool.Find(keywordLoss) is { } departed
                        && PublicKeywordLossRecipe.Supports(departed, ability) && PublicKeywordLossRecipe.Accept(_pool, departed)
                : preventionLoss is not null
                    ? binding.LastKnown == 0 && _pool.Find(preventionLoss) is { } cat
                        && GlitteringCatRecipe.Supports(cat, ability) && GlitteringCatRecipe.Accept(_pool, cat)
                : hourglass is not null
                    ? binding.LastKnown == 0 && _pool.Find(hourglass) is { } artifact
                        && InfiniteHourglassRecipe.SupportsActivation(artifact, ability) && InfiniteHourglassRecipe.Accept(_pool, artifact)
                : clock is not null
                    ? binding.LastKnown == 0 && _pool.Find(clock) is { } clockArtifact
                        && ArmageddonClockRecipe.SupportsActivation(clockArtifact, ability) && ArmageddonClockRecipe.Accept(_pool, clockArtifact)
                : !colorBound || binding.LastKnown.HasValue;
        if (cards is not [var card] || _pool.Find(card.DefinitionId) is not { } definition) return false;
        var supported = monger is not null ? MongerDamageRecipe.Supports(definition, ability) && MongerDamageRecipe.Accept(_pool, definition)
            : loremage is not null ? OriqLoremageRecipe.Supports(definition, ability) && OriqLoremageRecipe.Accept(_pool, definition)
            : sailmonger is not null ? SailmongerRecipe.Supports(definition, ability) && SailmongerRecipe.Accept(_pool, definition)
            : defensive is not null ? PublicDefensiveActivationRecipe.Supports(definition, ability) && PublicDefensiveActivationRecipe.Accept(_pool, definition)
            : publicDiscard is not null ? PublicDiscardActivationRecipe.Supports(definition, ability) && PublicDiscardActivationRecipe.Accept(_pool, definition)
            : keywordLoss is not null ? PublicKeywordLossRecipe.Supports(definition, ability) && PublicKeywordLossRecipe.Accept(_pool, definition)
            : preventionLoss is not null ? GlitteringCatRecipe.Supports(definition, ability) && GlitteringCatRecipe.Accept(_pool, definition)
            : hourglass is not null ? InfiniteHourglassRecipe.SupportsActivation(definition, ability) && InfiniteHourglassRecipe.Accept(_pool, definition)
            : clock is not null ? ArmageddonClockRecipe.SupportsActivation(definition, ability) && ArmageddonClockRecipe.Accept(_pool, definition)
            : VariableEntryCreatureActivations.DefinitionId(ability) is { } variableSource
            ? variableSource == definition.Id && VariableEntryCreatureActivations.AcceptSource(_pool, definition, ability)
            : FlailingCreatureRecipe.ActivationSource(ability) is not null
                ? FlailingCreatureRecipe.Supports(definition, ability) && FlailingCreatureRecipe.Accept(_pool, definition)
            : paidSelfSacrifice ? definition.Name switch
            {
                SealOfDoomRecipe.Name => SealOfDoomRecipe.Accept(_pool, definition) && SealOfDoomRecipe.SupportsSelected(definition, ability),
                ExecutionersCapsuleRecipe.Name => ExecutionersCapsuleRecipe.Accept(_pool, definition) && ExecutionersCapsuleRecipe.SupportsSelected(definition, ability),
                _ => false,
            }
            : colorBound ? definition.Name switch
            {
                AttritionRecipe.Name => AttritionRecipe.Accept(_pool, definition) && AttritionRecipe.SupportsSelected(definition, ability),
                StrongholdAssassinRecipe.Name => StrongholdAssassinRecipe.Accept(_pool, definition) && StrongholdAssassinRecipe.SupportsSelected(definition, ability),
                RoyalAssassinRecipe.Name => RoyalAssassinRecipe.Accept(_pool, definition) && RoyalAssassinRecipe.SupportsActivation(definition, ability),
                AlphaWallRemovalRecipe.TeamName => AlphaWallRemovalRecipe.Accept(_pool, definition) && AlphaWallRemovalRecipe.SupportsTeamActivation(definition, ability),
                NorthernPaladinRecipe.Name => NorthernPaladinRecipe.Accept(_pool, definition) && NorthernPaladinRecipe.SupportsActivation(definition, ability),
                DwarvenWarriorsRecipe.Name => DwarvenWarriorsRecipe.Accept(_pool, definition) && DwarvenWarriorsRecipe.SupportsActivation(definition, ability),
                _ when GoblinSacrificePumpRecipe.IsActivation(ability) => GoblinSacrificePumpRecipe.Accept(_pool, definition)
                    && GoblinSacrificePumpRecipe.SupportsSelected(definition, ability),
                _ => false,
            }
            : CreatureSacrificePumpRecipe.IsPump(ability)
            ? CreatureSacrificePumpRecipe.Accept(_pool, definition) && CreatureSacrificePumpRecipe.SupportsSelected(definition, ability)
            : CreatureSacrificeCounterRecipe.IsCounterActivation(ability)
                ? CreatureSacrificeCounterRecipe.Accept(_pool, definition) && CreatureSacrificeCounterRecipe.SupportsSelected(definition, ability)
                : MonolithArtifactRecipe.Accept(_pool, definition) && MonolithArtifactRecipe.SupportsUntap(definition, ability);
        if (!supported) return false;
        var incarnation = state.ModuleCounters.GetValueOrDefault(AuraIncarnationKey(new CardInstanceId(entry.SourceCard)));
        if (card.Zone.Kind == ZoneKind.Battlefield && incarnation == binding.Incarnation)
            return !paidSelfSacrifice && binding.LastKnown is null;
        return incarnation > binding.Incarnation && binding.LastKnown is { } last && (loremage is not null ? last == 0 : last <= maxLastKnown);
    }

    private static bool ValidateCounterSourceOrder(MatchSnapshot.SnapshotState state, IReadOnlyList<TriggerEngine.Pending> waiting,
        IReadOnlyDictionary<string, CounterSourceBinding> bindings, out string? error)
    {
        error = null; state.ModuleCounters.TryGetValue(CounterSourceOrderQuestion, out var bound);
        if (!waiting.Any(pending => bindings.ContainsKey(CounterSourcePendingKey(pending.Id))))
            return bound == 0 || InvalidCounterSourceSnapshot(out error);
        var questions = state.PendingDecisions.Where(question => bound > 0 && question.Id == bound
            || question.AbilityId == EntryTriggerOrderAbility).ToArray();
        if (questions.Length == 0) return bound == 0 || InvalidCounterSourceSnapshot(out error);
        if (questions.Length != 1 || state.PendingDecisions.Count != 1) return InvalidCounterSourceSnapshot(out error);
        var request = questions[0]; var batch = waiting.Where(pending => pending.Controller == request.Player).ToArray();
        var first = state.TurnOrder.SkipWhile(id => id != state.ActivePlayer.Value)
            .Concat(state.TurnOrder.TakeWhile(id => id != state.ActivePlayer.Value)).FirstOrDefault(id => waiting.Any(pending => pending.Controller.Value == id), -1);
        if (request.Id <= 0 || bound > 0 && request.Id != bound || request.AbilityId != EntryTriggerOrderAbility
            || request.Kind != nameof(DecisionKind.OrderCards) || batch.Length < 2 || request.Player.Value != first
            || request.Prompt != TriggerOrderPrompt(batch) || !request.RequiresOrdering || request.MoveToZone is not null || request.TapOnArrival
            || request.MinSelections != batch.Length || request.MaxSelections != batch.Length || request.OptionsJson is null)
            return InvalidCounterSourceSnapshot(out error);
        try
        {
            var options = JsonSerializer.Deserialize<DecisionOption[]>(request.OptionsJson);
            var expected = batch.Select(pending => new DecisionOption(pending.Id, pending.Ability.Name, pending.Source)).ToArray();
            if (options is null || options.Any(option => option is null) || !options.SequenceEqual(expected))
                return InvalidCounterSourceSnapshot(out error);
        }
        catch (JsonException) { return InvalidCounterSourceSnapshot(out error); }
        return true;
    }

    private static bool InvalidCounterSourceSnapshot(out string? error)
    {
        error = "The snapshot contains invalid counter-source trigger bindings.";
        return false;
    }
}
