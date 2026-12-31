// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using System.Text.RegularExpressions;
using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

public sealed partial class MagicRules
{
    public const string EntryTriggerOrderAbility = "magic.entry-trigger-order";
    public const string EntryTriggerOrderPrompt = "Order your entry triggers from bottom to top of the stack (last resolves first).";
    public const string BeginningStepTriggerOrderPrompt = "Order your triggers from bottom to top of the stack (last resolves first).";

    private bool IsSupportedAutomaticTrigger(MatchState state, TriggerEngine.Pending pending) =>
        IsSupportedAutomaticTrigger(pending, state.Cards.TryGet(pending.Source)?.DefinitionId);

    private bool IsSupportedAutomaticTrigger(TriggerEngine.Pending pending, string? sourceDefinitionId,
        MatchSnapshot.SnapshotState? snapshot = null) =>
        // CR 603.7, 511.2: an "at end of combat" delayed ability, whatever has become of its source (EndOfCombatDelayed).
        (EndOfCombatDelayed.IsTrigger(pending.Ability) || (sourceDefinitionId is null
            // CR 113.7a, 800.4a: the departed owner's card is gone, not the survivor's ability.
            ? pending.Ability.Effects is [BasiliskCombatRecipe.Instruction]
                || BerserkRecipe.IsTrigger(pending.Ability) && _pool.Find(BerserkRecipe.Printing) is { } berserk
                    && BerserkRecipe.SupportsTrigger(berserk, pending.Ability)
                || AnimateDeadRecipe.TriggerSource(pending.Ability) is { } auraSource && _pool.Find(auraSource) is { } aura
                    && AnimateDeadRecipe.Supports(aura, pending.Ability) && (auraSource == AnimateDeadRecipe.AlphaPrinting
                        || (snapshot is null
                            ? _departedEntryManaSources.ContainsKey(FixedEntryManaSourceKey(pending.Source.Value, auraSource, pending.Controller))
                            : HasSavedEntryDeparture(snapshot, pending.Source.Value, auraSource, pending.Controller)))
                || MagaRecipe.TriggerSource(pending.Ability) is { } magaSource && _pool.Find(magaSource) is { } maga
                    && MagaRecipe.Supports(maga, pending.Ability)
                || TargetedEntryPrograms.ColorBoundSource(pending.Ability) is { } creatureSource
                    && _pool.Find(creatureSource) is { } creature && (BattleCryRecipe.Supports(creature, pending.Ability)
                        || SpellCastGrowthRecipe.Supports(creature, pending.Ability)
                        || OptionalCreatureTapRecipe.Supports(creature, pending.Ability)
                        || AttackAloneCreatureRecipe.SupportsAttackUntap(creature, pending.Ability)
                        || EntryCreatureAdjustmentRecipe.Supports(creature, pending.Ability)
                        || EntryOneDamageRecipe.Supports(creature, pending.Ability)
                        || EntryBounceRecipe.SunCeSource(pending.Ability) is not null && EntryBounceRecipe.Supports(creature, pending.Ability))
                || TargetedEntryPrograms.IsSmallCreatureReanimation(pending.Ability)
                    && (SmallCreatureReanimationRecipe.DeathSource(pending.Ability) ?? SpellCastGrowthRecipe.TriggerSource(pending.Ability)) is { } reanimationSource
                    && _pool.Find(reanimationSource) is { } reanimator && SupportsAutomaticTrigger(reanimator, pending.Ability)
                || (RaidEntryRecipe.Source(pending.Ability) ?? RaidEntryRecipe.AttackLifeSource(pending.Ability)) is { } raidSource
                    && _pool.Find(raidSource) is { } raid
                    && RaidEntryRecipe.Supports(raid, pending.Ability)
                || OpponentDiscardEntryRecipe.Source(pending.Ability) is { } discardSource
                    && _pool.Find(discardSource) is { } discard && OpponentDiscardEntryRecipe.Supports(discard, pending.Ability)
                || EntryTeamBoostRecipe.Source(pending.Ability) is { } boostSource
                    && _pool.Find(boostSource) is { } boost && EntryTeamBoostRecipe.Supports(boost, pending.Ability)
                || EntryOtherCreatureCountersRecipe.Source(pending.Ability) is { } countersSource
                    && _pool.Find(countersSource) is { } counters && EntryOtherCreatureCountersRecipe.Supports(counters, pending.Ability)
                || EntryGroupUntapRecipe.Source(pending.Ability) is { } untapSource
                    && _pool.Find(untapSource) is { } untapper && EntryGroupUntapRecipe.Supports(untapper, pending.Ability)
                || EntrySurveilOneCreatureRecipe.Source(pending.Ability) is { } surveilSource
                    && _pool.Find(surveilSource) is { } surveiller && EntrySurveilOneCreatureRecipe.Supports(surveiller, pending.Ability)
                || DepartedEntrySource(pending.Ability) is { } departedSource
                    // Snapshot preflight runs before the saved counters have been restored into live rules.
                    && (snapshot is null
                        ? _departedEntryManaSources.ContainsKey(FixedEntryManaSourceKey(pending.Source.Value, departedSource, pending.Controller))
                        : HasSavedEntryDeparture(snapshot, pending.Source.Value, departedSource, pending.Controller))
                    && _pool.Find(departedSource) is { } departedCreature
                    && (FixedEntryManaRecipe.Supports(departedCreature, pending.Ability)
                        || EachOpponentDiscardEntryRecipe.Supports(departedCreature, pending.Ability)
                        || EntrySeekRecipe.Supports(departedCreature, pending.Ability)
                        || AnkhOfMishraRecipe.Supports(departedCreature, pending.Ability)
                        || DingusEggRecipe.Supports(departedCreature, pending.Ability)
                        || CopperTabletRecipe.Supports(departedCreature, pending.Ability)
                        || HowlingMineRecipe.Supports(departedCreature, pending.Ability)
                        || KarmaRecipe.Supports(departedCreature, pending.Ability)
                        || AlphaLuckyCharmRecipe.Supports(departedCreature, pending.Ability)
                        || SoulNetRecipe.Supports(departedCreature, pending.Ability)
                        || VerduranEnchantressRecipe.Supports(departedCreature, pending.Ability)
                        || SolemnSimulacrumRecipe.SupportsDeath(departedCreature, pending.Ability)
                        || FixedSelfDeathDrawRecipe.Supports(departedCreature, pending.Ability)
                        || EntryLifeDrawRecipe.Supports(departedCreature, pending.Ability)
                        || BoundOptionalEntrySearchSource(pending.Ability) is not null
                            && EntryLibrarySearchRecipe.Supports(departedCreature, pending.Ability)
                        || VileEntomberRecipe.Supports(departedCreature, pending.Ability)
                        || DisciplesOfGixRecipe.Supports(departedCreature, pending.Ability)
                        || OtherworldlyJourneyRecipe.SupportsTrigger(departedCreature, pending.Ability)
                        || BlackViseRecipe.Supports(departedCreature, pending.Ability))
                || EntrySelfMillRecipe.Source(pending.Ability) is { } millSource
                    && _pool.Find(millSource) is { } mill && EntrySelfMillRecipe.Supports(mill, pending.Ability)
                || EntryPlayerMillRecipe.Source(pending.Ability) is { } playerMillSource
                    && _pool.Find(playerMillSource) is { } playerMill && EntryPlayerMillRecipe.Supports(playerMill, pending.Ability)
                || EntryLifeChangeRecipe.Source(pending.Ability) is { } lifeSource
                    && _pool.Find(lifeSource) is { } life && EntryLifeChangeRecipe.Supports(life, pending.Ability)
                || EntryLootRecipe.Source(pending.Ability) is { } lootSource
                    && _pool.Find(lootSource) is { } loot && EntryLootRecipe.Supports(loot, pending.Ability)
                || EntryRummageRecipe.Source(pending.Ability) is { } rummageSource
                    && _pool.Find(rummageSource) is { } rummage && EntryRummageRecipe.Supports(rummage, pending.Ability)
                || EntryExploreRecipe.Source(pending.Ability) is { } exploreSource
                    && _pool.Find(exploreSource) is { } explorer && EntryExploreRecipe.Supports(explorer, pending.Ability)
                || ArtifactEntryGraveyardDrawRecipe.Source(pending.Ability) is { } artifactSource
                    && _pool.Find(artifactSource) is { } artifact && ArtifactEntryGraveyardDrawRecipe.Supports(artifact, pending.Ability)
                || FoodDrawArtifactRecipe.Source(pending.Ability) is { } foodSource
                    && _pool.Find(foodSource) is { } food && FoodDrawArtifactRecipe.Supports(food, pending.Ability)
                || ScrySacrificeArtifactRecipe.EntrySource(pending.Ability) is { } scrySource
                    && _pool.Find(scrySource) is { } scry && ScrySacrificeArtifactRecipe.SupportsEntry(scry, pending.Ability)
                || OmenEnchantmentRecipe.EntrySource(pending.Ability) is { } omenSource
                    && _pool.Find(omenSource) is { } omen && OmenEnchantmentRecipe.SupportsEntry(omen, pending.Ability)
                || SupplyArtifactRecipe.EntrySource(pending.Ability) is { } supplySource
                    && _pool.Find(supplySource) is { } supply && SupplyArtifactRecipe.SupportsEntry(supply, pending.Ability)
                || ManaConversionArtifactRecipe.EntrySource(pending.Ability) is { } conversionSource
                    && _pool.Find(conversionSource) is { } conversion && ManaConversionArtifactRecipe.SupportsEntry(conversion, pending.Ability)
                || CreatureControlArtifactRecipe.EntrySource(pending.Ability) is { } controlSource
                    && _pool.Find(controlSource) is { } control && CreatureControlArtifactRecipe.SupportsEntry(control, pending.Ability)
                || DistinctManaArtifactRecipe.EntrySource(pending.Ability) is { } distinctManaSource
                    && _pool.Find(distinctManaSource) is { } distinctMana && DistinctManaArtifactRecipe.SupportsEntry(distinctMana, pending.Ability)
                || pending.TargetDecisionId is null && (IsRegisteredSpellbombDraw(pending.Ability, null)
                || RoyalDesignations.IsInherent(pending.Ability) && !pending.Source.IsValid
                || SpeedRules.PrecombatRule == pending.Ability && !pending.Source.IsValid
                || IsRegisteredRoyalEntry(pending.Ability)
                || ColoredUpkeepPrinting(pending.Ability) is { } upkeep && _pool.Find(upkeep) is { } upkeepCard
                    && SupportsAutomaticTrigger(upkeepCard, pending.Ability)
                || (LastKnownDeathSource(pending.Ability) ?? OriginalPermanentTriggerSource(pending.Ability)
                    ?? HydroidKrasisRecipe.CastSource(pending.Ability) ?? ArmageddonClockRecipe.DrawSource(pending.Ability)) is { } counterSource
                    && _pool.Find(counterSource) is { } counterCard && (DeathCounterDrawRecipe.Supports(counterCard, pending.Ability)
                        || HangarbackWalkerRecipe.Supports(counterCard, pending.Ability) || ChasmSkulkerTriggers.Supports(counterCard, pending.Ability) || PrimordialHydraRecipe.Supports(counterCard, pending.Ability)
                        || InfiniteHourglassRecipe.SupportsUpkeep(counterCard, pending.Ability)
                        || FungusaurRecipe.Supports(counterCard, pending.Ability)
                        || SpellCastGrowthRecipe.Supports(counterCard, pending.Ability)
                        || BattleCryRecipe.Supports(counterCard, pending.Ability)
                        || AngelicGuardianRecipe.Supports(counterCard, pending.Ability)
                        || ArmageddonClockRecipe.SupportsTrigger(counterCard, pending.Ability)
                        || LifebloodHydraRecipe.Supports(counterCard, pending.Ability) || HydroidKrasisRecipe.Supports(counterCard, pending.Ability)
                        || VariableEntryCreatureFollowups.SupportsGoldvein(counterCard, pending.Ability))
                || VariableEntryCreatureFollowups.PterafractylSource(pending.Ability) is { } entrySource
                    && _pool.Find(entrySource) is { } entryCard && VariableEntryCreatureFollowups.SupportsPterafractyl(entryCard, pending.Ability)
                || EntryTokenProgramSource(pending.Ability) is { } tokenSource && IsIndependentTokenTrigger(tokenSource, pending.Ability)
                // A token's own quoted trigger whose token has ceased to exist ("When this creature dies, ...").
                || _pool.RuntimeTokenWithAbility(pending.Ability) is { } departedToken && SupportsAutomaticTrigger(departedToken, pending.Ability))
            : TawnosEnduresRecipe.IsUpkeep(pending.Ability)
                || (_pool.Find(sourceDefinitionId) ?? _pool.RuntimeTokenDefinitionOf(sourceDefinitionId)) is { } definition && (SupportsAutomaticTrigger(definition, pending.Ability)
                    || ReflexiveTriggerEffect.IsReflexive(pending.Ability)
                    && ReflexiveTriggerEffect.Find([.. _pool.GetAbilities(definition), .. _pool.GetActivatedAbilities(definition)],
                        pending.Ability.Id, pending.Ability.Text) is not null)))
        && (!BlackViseRecipe.IsTrigger(pending.Ability) || BlackViseRecipe.ValidRecipient(pending.EventController))
        && (pending.Targets.Count == 0 || TargetedEntryPrograms.IsTargeted(pending.Ability)
            && pending.Targets.SequenceEqual(pending.Ability.Targets)) && pending.EventSubjects.Count == 0;

    internal static bool SupportsAutomaticTrigger(CardDefinition definition, TriggeredAbility ability) =>
        // Exert's "When you do" is judged as the self-attack trigger it was read as (Exert.Unwrap).
        Exert.Unwrap(definition, ability) is { } exerted
            ? SupportsAutomaticTrigger(exerted.Definition, exerted.Ability)
            : !ability.Conditions.Any(condition => condition is ExertedSelfCondition) && SupportsPlainAutomaticTrigger(definition, ability);

    private static bool SupportsPlainAutomaticTrigger(CardDefinition definition, TriggeredAbility ability) =>
        // A "that much" body needs an event that reports an amount.
        (!EventAmount.Uses(ability) || EventAmount.Supplied(ability.Trigger)) && (!EventPlayer.Uses(ability) || EventPlayer.Supplied(ability))
        && (EntryTokenLandRecipe.Knows(definition.Name) ? EntryTokenLandRecipe.Supports(definition, ability)
        : FixedEntryManaRecipe.Knows(definition.Name) ? FixedEntryManaRecipe.Supports(definition, ability)
        : EachOpponentDiscardEntryRecipe.Knows(definition.Name) ? EachOpponentDiscardEntryRecipe.Supports(definition, ability)
        : EntryLifeDrawRecipe.IsCandidate(definition.Name, definition.SetCode) ? EntryLifeDrawRecipe.Supports(definition, ability)
        : definition.Name == VileEntomberRecipe.Name ? VileEntomberRecipe.Supports(definition, ability)
        : definition.Name == DisciplesOfGixRecipe.Name ? DisciplesOfGixRecipe.Supports(definition, ability)
        : EntryBounceManaLandRecipe.Supports(definition, ability)
        || FixedDeathTokenRecipe.Supports(definition, ability)
        || DeathCounterDrawRecipe.Supports(definition, ability)
        || CorpseAugurRecipe.SupportsDeath(definition, ability)
        || HangarbackWalkerRecipe.Supports(definition, ability) || ChasmSkulkerTriggers.Supports(definition, ability)
        || PrimordialHydraRecipe.Supports(definition, ability)
        || FungusaurRecipe.Supports(definition, ability)
        || OwnCombatDrawRecipe.Supports(definition, ability)
        || ExactTriggerFallback.SupportsAnyTargetCombatHit(definition, ability)
        || SpellCastGrowthRecipe.Supports(definition, ability)
        || BattleCryRecipe.Supports(definition, ability)
        || AngelicGuardianRecipe.Supports(definition, ability)
        || BattleCryRecipe.SupportsToken(definition, ability)
        || AttackSelfPumpRecipe.Supports(definition, ability)
        || ExactSelfAttackTrigger.Supports(definition, ability)
        || Saddle.Supports(definition, ability)
        || JandorWatcher.Supports(definition, ability)
        || GitrogTrigger.Supports(definition, ability)
        || ExactStepTrigger.Supports(definition, ability)
        || ObuunRecipe.Supports(definition, ability)
        || ExactCastTrigger.Supports(definition, ability)
        || TreasureCastTriggers.Supports(definition, ability)
        || PathManaTriggers.Supports(definition, ability)
        || EntryWatcher.Supports(definition, ability)
        || ExactTriggerFallback.SupportsLifeGain(definition, ability)
        || StateTriggers.Supports(definition, ability)
        || TargetedTriggers.Supports(definition, ability)
        || BlockedTriggers.Supports(definition, ability)
        || UnblockedTriggers.Supports(definition, ability)
        || CreatureDamageTriggers.Supports(definition, ability)
        || DamagedDeathTriggers.Supports(definition, ability)
        || CombatPartnerTriggers.Supports(definition, ability)
        || PlayerDamageTriggers.Supports(definition, ability)
        || DeathWatcher.Supports(definition, ability)
        || ExactTriggerFallback.SupportsDrawTrigger(definition, ability)
        || ExactTriggerFallback.SupportsLandfall(definition, ability)
        || ExactTriggerFallback.SupportsOpponentLandfall(definition, ability)
        || TargetedTriggerBody.Supports(definition, ability)
        || ability.Trigger == TriggerType.OnDestroyed && ability.Conditions is [DiesAsItselfCondition]
            && LibrarySearchClause.SupportsTrigger(definition, ability)
        || ExactTriggerFallback.SupportsRenown(definition, ability)
        || LivingWeapon.Supports(definition, ability)
        || JobSelect.Supports(definition, ability)
        || DamageEventTriggers.Supports(definition, ability)
        || TappedTriggers.Supports(definition, ability)
        || CountersPutTriggers.Supports(definition, ability)
        || MidnightClockTriggers.Supports(definition, ability)
        || ClockworkEndOfCombat.Supports(definition, ability)
        || UntappedTriggers.Supports(definition, ability)
        || BattalionTriggers.Supports(definition, ability)
        || SuspectedAttackersTrigger.Supports(definition, ability)
        || OdricTriggers.Supports(definition, ability)
        || CounterAttackTriggers.Supports(definition, ability)
        || EnlistedAttackTriggers.Supports(definition, ability)
        || EnlistedBoonTriggers.Supports(definition, ability)
        || Cascade.Supports(definition, ability)
        || Madness.Supports(definition, ability)
        || Suspend.Supports(definition, ability)
        || Rebound.Supports(definition, ability)
        || Storm.Supports(definition, ability)
        || Replicate.Supports(definition, ability)
        || Casualty.Supports(definition, ability)
        || Conspire.Supports(definition, ability)
        || Epic.Supports(definition, ability)
        || Multikicker.SupportsSquad(definition, ability)
        || Offspring.Supports(definition, ability)
        || TurnedFaceUpTriggers.Supports(definition, ability)
        || Saga.Supports(definition, ability)
        || LinkedExile.Supports(definition, ability)
        || SelfDeparture.Supports(definition, ability)
        || Graft.Supports(definition, ability)
        || ArrivalNameTriggers.Supports(definition, ability)
        || Modular.Supports(definition, ability)
        || Annihilator.Supports(definition, ability)
        || MyrBattlesphereTriggers.Supports(definition, ability)
        || MonstrousTriggers.Supports(definition, ability)
        || Echo.Supports(definition, ability)
        || NetherShadowTriggers.Supports(definition, ability) || SandstoneOracleTriggers.Supports(definition, ability) || DiscipleOfBolasTriggers.Supports(definition, ability) || PlaguecrafterTriggers.Supports(definition, ability) || VeteranExplorerTriggers.Supports(definition, ability) || SunderingTitanTriggers.Supports(definition, ability) || CataclysmicGearhulkTriggers.Supports(definition, ability) || HuntedWumpusTriggers.Supports(definition, ability)
        || CumulativeUpkeep.Supports(definition, ability)
        || Ward.Supports(definition, ability)
        || SelfAnimation.SupportsGranted(definition, ability)
        || WardGrant.Supports(definition, ability)
        || AttacksAloneTriggers.Supports(definition, ability)
        || AttachedAttackTriggers.Supports(definition, ability)
        || AttachedCombatDamageTriggers.Supports(definition, ability)
        || KazuulTriggers.Supports(definition, ability)
        || FlyingAttackerTriggers.Supports(definition, ability)
        || DrakusethTriggers.Supports(definition, ability)
        || VendilionTriggers.Supports(definition, ability)
        || SephirothBackTriggers.Supports(definition, ability)
        || LolthEmblemTriggers.Supports(definition, ability)
        || ZarielEmblemTriggers.Supports(definition, ability)
        || RingsTriggers.Supports(definition, ability)
        || DiscardTriggers.Supports(definition, ability)
        || GraveyardDepartureTriggers.Supports(definition, ability)
        || GraveyardArrivalBatchTriggers.Supports(definition, ability)
        || RecoverTriggers.Supports(definition, ability)
        || GraveyardArrivalSelfTriggers.Supports(definition, ability)
        || Mobilize.Supports(definition, ability)
        || Myriad.Supports(definition, ability)
        || Blitz.Supports(definition, ability)
        || Exploit.Supports(definition, ability)
        || EscapedEntry.Supports(definition, ability)
        || GraveyardArrivalTriggers.Supports(definition, ability)
        || SacrificeTriggers.Supports(definition, ability)
        || ArchenemySchemes.SupportsTrigger(definition, ability)
        || LandEventTriggers.Supports(definition, ability)
        || HeartbeatManaTriggers.Supports(definition, ability)
        || EnchantedLandManaTriggers.Supports(definition, ability)
        || PlayerActionTriggers.Supports(definition, ability)
        || CreatureAttackTriggers.Supports(definition, ability)
        || CreatureAttackTriggers.SupportsOpponentAttacks(definition, ability)
        || DiceRollTriggers.Supports(definition, ability)
        || ForcedBlockTriggers.Supports(definition, ability)
        || PowerFightTriggers.Supports(definition, ability)
        || GroupEntryTriggers.Supports(definition, ability)
        || LegacyAttackSubjectTriggers.Supports(definition, ability)
        || BattlefieldToGraveyardTriggers.Supports(definition, ability)
        || CombatBatchTriggers.Supports(definition, ability)
        || SelfCastTriggers.Supports(definition, ability)
        || KeywordTriggers.Supports(definition, ability)
        || ProvokeTriggers.Supports(definition, ability)
        || ExactTriggerFallback.SupportsOpponentSecondDrawTrigger(definition, ability)
        || AttackCountTriggers.Supports(definition, ability)
        || OracleInterpreter.SupportsModalTrigger(definition, ability)
        || OracleInterpreter.SupportsDieRollTrigger(definition, ability)
        || OracleInterpreter.SupportsModalTriggerMode(definition, ability)
        || OracleInterpreter.SupportsKickedEntryTrigger(definition, ability)
        || Transforming.SupportsTrigger(definition, ability)
        || AuraUpkeepTrigger.Supports(definition, ability)
        || KinshipTrigger.Supports(definition, ability)
        || CovenTrigger.Supports(definition, ability)
        || Evoke.Supports(definition, ability)
        || Hideaway.SupportsNonLand(definition, ability)
        || PersistUndying.Supports(definition, ability)
        || EntryWatcher.SupportsEvolve(definition, ability)
        || ExactTriggerFallback.SupportsSecondDrawTrigger(definition, ability)
        || ExactTriggerFallback.SupportsOpponentDrawTrigger(definition, ability)
        || ExactTriggerFallback.SupportsLifeLoss(definition, ability, LifeLossWho.You)
        || ExactTriggerFallback.SupportsLifeLoss(definition, ability, LifeLossWho.Opponent)
        || ExactTriggerFallback.SupportsLifeLoss(definition, ability, LifeLossWho.Any)
        || ExactSelfBlockTrigger.Supports(definition, ability)
        || EntryCreatureAdjustmentRecipe.Supports(definition, ability)
        || EntryTeamBoostRecipe.Supports(definition, ability)
        || EntryOtherCreatureCountersRecipe.Supports(definition, ability)
        || EntryGroupUntapRecipe.Supports(definition, ability)
        || EntrySurveilOneCreatureRecipe.Supports(definition, ability)
        || EntrySeekRecipe.Supports(definition, ability)
        || EntrySelfMillRecipe.Supports(definition, ability)
        || EntryLifeChangeRecipe.Supports(definition, ability)
        || AnimateDeadRecipe.Supports(definition, ability)
        || AnkhOfMishraRecipe.Supports(definition, ability)
        || DingusEggRecipe.Supports(definition, ability)
        || FastbondRecipe.Supports(definition, ability)
        || BasiliskCombatRecipe.Supports(definition, ability)
        || BlackViseRecipe.Supports(definition, ability)
        || EntryLootRecipe.Supports(definition, ability)
        || EntryRummageRecipe.Supports(definition, ability)
        || EntryExploreRecipe.Supports(definition, ability)
        || EntryOneDamageRecipe.Supports(definition, ability)
        || RaidEntryRecipe.Supports(definition, ability)
        || OpponentDiscardEntryRecipe.Supports(definition, ability)
        || ArtifactEntryGraveyardDrawRecipe.Supports(definition, ability)
        || FoodDrawArtifactRecipe.Supports(definition, ability)
        || ScrySacrificeArtifactRecipe.SupportsEntry(definition, ability)
        || OmenEnchantmentRecipe.SupportsEntry(definition, ability)
        || SupplyArtifactRecipe.SupportsEntry(definition, ability)
        || ManaConversionArtifactRecipe.SupportsEntry(definition, ability)
        || CreatureControlArtifactRecipe.SupportsEntry(definition, ability)
        || DistinctManaArtifactRecipe.SupportsEntry(definition, ability)
        || InfiniteHourglassRecipe.SupportsUpkeep(definition, ability)
        || ArmageddonClockRecipe.SupportsTrigger(definition, ability)
        || OneRingRecipe.SupportsTrigger(definition, ability)
        || ExactTriggerFallback.SupportsDungeonCompleted(definition, ability)
        || SpeedRules.SupportsEntry(definition, ability)
        || ClassEnchantment.SupportsBecomes(definition, ability)
        || ClassEnchantment.SupportsBandTrigger(definition, ability)
        || LifebloodHydraRecipe.Supports(definition, ability)
        || HydroidKrasisRecipe.Supports(definition, ability)
        || VariableEntryCreatureFollowups.SupportsGoldvein(definition, ability)
        || VariableEntryCreatureFollowups.SupportsPterafractyl(definition, ability)
        || NihilSpellbombRecipe.SupportsDraw(definition, ability)
        || EntryPaymentLandRecipe.Supports(definition, ability)
        || IceAgeDepletionLandRecipe.SupportsUpkeep(definition, ability)
        || ManaCryptRecipe.SupportsUpkeep(definition, ability)
        || ForceOfNatureRecipe.Supports(definition, ability)
        || PhantasmalForcesRecipe.Supports(definition, ability)
        || CopperTabletRecipe.Supports(definition, ability)
        || OathOfDruidsRecipe.Supports(definition, ability)
        || TheWretchedRecipe.Supports(definition, ability)
        || HowlingMineRecipe.Supports(definition, ability)
        || KarmaRecipe.Supports(definition, ability)
        || AlphaLuckyCharmRecipe.Supports(definition, ability)
        || SoulNetRecipe.Supports(definition, ability)
        || VerduranEnchantressRecipe.Supports(definition, ability)
        || SolemnSimulacrumRecipe.SupportsSearch(definition, ability)
        || SolemnSimulacrumRecipe.SupportsDeath(definition, ability)
        || BlackMarketRecipe.IsTrigger(definition, ability) || TargetedEntryPrograms.Supports(definition, ability) || ((ability.Trigger == TriggerType.OnEnterBattlefield
            || OracleInterpreter.IsSupportedBeginningStepDraw(ability)
            || ChosenTypeTopCardEffect.Supports(ability)
            || NextUpkeepCantripRecipe.IsDelayedTrigger(definition, ability)
            || PactDelayedEffect.IsTrigger(ability)
            || FinalFortuneDelayedEffect.IsTrigger(ability)
            || BerserkRecipe.SupportsTrigger(definition, ability)
            || OtherworldlyJourneyRecipe.SupportsTrigger(definition, ability)
            || IsSurvivingSourceCastTrigger(ability)
            || IsOwnDeathTrigger(definition, ability)
            || CityOfBrassMana.IsDamageTrigger(definition, ability))
        && ability.Targets.Count == 0 && ability.Costs.Count == 0
        // A spell-cast trigger cannot be placed without saying whose spell it watches, so the one
        // condition it needs is allowed through - and only that one. Every other condition is a
        // judgement this path cannot make, and taking the batch anyway would place a trigger whose
        // printed "if"/"unless" nobody evaluated.
        && (ability.Conditions.Count == 0
            || ability.Conditions.All(condition => condition is SpellCasterCondition)
            // The printed spell kind is carried on the event and checked by the exact kinded-cast predicate.
            || IsKindedCastTrigger(ability)
            || (ability.Trigger == TriggerType.OnEnterBattlefield
                && ability.Conditions is [ControllerControlsPermanentCondition]
                && ability.Effects is [CompositeEffect { Effects: [DrawCardsEffect { Count: 1, Who: null }] }])
            // "When this creature dies, ..." carries the one condition it needs: the event has to
            // name this card. That condition is not an extra rule, it IS the printed subject - and
            // without it the sentence fired for every other creature that died.
            || (ability.Trigger == TriggerType.OnDestroyed && ability.Conditions is [DiesAsItselfCondition])
            // "Whenever <this> attacks, it gets ..." carries the same kind of subject condition: the
            // printed subject is this card, so it is not an unevaluated "if"/"unless".
            || (ability.Trigger == TriggerType.OnAttacks && ability.Conditions is [BattleCryRecipe.SelfDeclaredAttackCondition]
                && AttackSelfPumpRecipe.Supports(definition, ability))
            || CityOfBrassMana.IsDamageTrigger(definition, ability))));

    /// <summary>
    /// "When this creature dies, draw a card." - the card's own death, with a body the entry path
    /// already resolves.
    /// </summary>
    /// <remarks>
    /// The effect list is held to <see cref="DrawCardsEffect"/> and <see cref="ChangeLifeEffect"/> for
    /// the same reason the spell-cast slice is: those are the components that ask no question, need
    /// no target and cost nothing. An optional effect is refused by word of the sentence - "you may
    /// draw a card" asked the player something.
    /// </remarks>
    private static bool IsOwnDeathTrigger(CardDefinition definition, TriggeredAbility ability) =>
        ability.Trigger == TriggerType.OnDestroyed
        && (OracleInterpreter.DemisesItself(definition.Name, ability.Text)
                && (ability.Effects.Count == 1
                        && (ability.Effects[0] is DrawCardsEffect or ChangeLifeEffect or SourceToLibraryTopEffect || OwnDeathTokenRecipe.Matches(definition.Name, ability))
                    || ExactTriggerBody.BodyAfter(ability.Text, " dies, ") is { } body
                        && ExactTriggerBody.Matches(body, definition.Name, ability.Effects, deathLki: true))
            || ability.Conditions is [DiesAsItselfCondition]
                && ExactTriggerFallback.OwnGraveyardBody(definition.Name, ability.Text) is { } own
                && ExactTriggerBody.Matches(own.Body, definition.Name, ability.Effects, deathLki: true))
        // "you may <instruction>" is asked on resolution (OptionalTriggerEffect, CR 603.5); other "you may" forms stay refused.
        && (!ability.Text.Contains("you may", StringComparison.OrdinalIgnoreCase)
            || ability.Effects is [OptionalTriggerEffect { Inner: var inner }] && inner.All(effect => effect is DrawCardsEffect or ChangeLifeEffect or CreateTokenEffect or SourceToLibraryTopEffect)
            // "you may pay {cost}. If you do, <body>." / "you may <body>": the optional payment or instruction asks on resolution,
            // and the whole body was re-read by the sentence reader (ExactTriggerBody).
            || ability.Effects is [OptionalPaymentEffect or OptionalTriggerEffect] && (ExactTriggerBody.BodyAfter(ability.Text, " dies, ") is { } mayBody
                    && ExactTriggerBody.Matches(mayBody, definition.Name, ability.Effects, deathLki: true)
                || ExactTriggerFallback.OwnGraveyardBody(definition.Name, ability.Text) is { } mayOwn
                    && ExactTriggerBody.Matches(mayOwn.Body, definition.Name, ability.Effects, deathLki: true)));

    /// <summary>
    /// A generic own-death sentence ("When ~ dies, ...", "When ~ is put into a graveyard from the battlefield, ...") that no
    /// recipe collects itself: OnCardZoneChanged collects it on every battlefield-to-graveyard move - destruction, sacrifice
    /// and state-based actions alike - so the destruction and cost callbacks leave it alone.
    /// </summary>
    internal static bool IsGenericOwnDeath(CardDefinition definition, TriggeredAbility ability) =>
        OracleInterpreter.ModalAware(IsGenericOwnDeathCore, definition, ability);

    private static bool IsGenericOwnDeathCore(CardDefinition definition, TriggeredAbility ability) =>
        (IsOwnDeathTrigger(definition, ability) || PersistUndying.Supports(definition, ability) || Modular.Supports(definition, ability)
            // Blitz: the granted "When this creature dies, draw a card." (Blitz).
            || ability.Trigger == TriggerType.OnDestroyed && Blitz.Supports(definition, ability)
            // "When ~ dies, <single-target body>": the target is chosen as the trigger is put on the stack.
            || ability.Trigger == TriggerType.OnDestroyed && TargetedTriggerBody.Supports(definition, ability)
            // "When ~ dies, you may search your library for ...": the search asks its own optional question.
            || ability.Trigger == TriggerType.OnDestroyed && ability.Conditions is [DiesAsItselfCondition]
                && LibrarySearchClause.SupportsTrigger(definition, ability))
        && !TriggerEngine.IsRecipeOwnedDeath(definition, ability);

    /// <summary>
    /// A spell-cast trigger whose source is still on the battlefield and whose whole effect is one of
    /// the two actions the entry and step paths already perform.
    /// </summary>
    /// <remarks>
    /// <para>
    /// The trigger type is only half of the question. Measured in
    /// <c>ImportedDeathTriggerTests</c>: a permanent's own death trigger is never even collected,
    /// because the card is off the battlefield by the time the event is read - admitting
    /// <c>OnDestroyed</c> here would admit cards whose printed sentence silently never happens. A
    /// spell being cast leaves its source in place, which
    /// <c>ImportedCastTriggerTests</c> measured as collected-but-never-placed: the missing piece was
    /// this predicate, not the event.
    /// </para>
    /// <para>
    /// The effect list is held to <see cref="DrawCardsEffect"/> and <see cref="ChangeLifeEffect"/>,
    /// the components the entry path already resolves, so this slice adds placement rather than new
    /// execution. An optional effect is refused by word of the printed sentence: "you may draw a card"
    /// asked a player something, and placing it as a mandatory draw would perform a different rule -
    /// the decision machinery for waiting triggers exists for ordering, not for may.
    /// </para>
    /// <para>
    /// <b>The sentence has to be the bare event.</b> The first version of this rule placed any
    /// condition-free spell-cast trigger and the audit immediately admitted Warmth, "Whenever an
    /// opponent casts a red spell, you gain 2 life." - a trigger the reader stores with zero
    /// conditions, because neither "an opponent" nor "red" is represented. Admitted, it would have
    /// paid its life for every spell anybody cast. A qualifier the engine cannot read is not a
    /// qualifier it may ignore, so the header must match the bare wording and nothing else.
    /// </para>
    /// </remarks>
    private static bool IsSurvivingSourceCastTrigger(TriggeredAbility ability) =>
        IsKindedCastTrigger(ability) || ability.Trigger == TriggerType.OnSpellCast
        && BareCastTriggerText().IsMatch(ability.Text)
        && ability.Effects.Count == 1
        // A named sacrifice was tried here on 2026-11-05 and taken back. It looked as if the effect
        // did nothing: the trigger resolved and the permanent was still on the battlefield. Reading
        // SacrificeEffect.Apply explains why - it always opens a ChooseCard decision, even when the
        // effect names the card, so an unanswered question, not a failed rule. That still disqualifies
        // it from this path, which asks nothing, but for the honest reason: a forced sacrifice of a
        // named permanent would prompt the player to choose between one option.
        && ability.Effects[0] is DrawCardsEffect or ChangeLifeEffect
        && !ability.Text.Contains("you may", StringComparison.OrdinalIgnoreCase);

    // "Whenever you cast a noncreature spell, draw a card." The kind and the caster are both carried as event conditions; the
    // body is one mandatory effect that does not depend on a choice (draw, own life change, damage to each opponent, plain tokens).
    private static bool IsKindedCastTrigger(TriggeredAbility ability) =>
        ability is { Trigger: TriggerType.OnSpellCast, Costs.Count: 0, Targets.Count: 0, NeedsOnBattlefield: true, Step.Length: 0 }
        && CastSpellKindCondition.KindOf(ability.Text) is { } kind
        && ability.Conditions is [SpellCasterCondition { Watcher: SpellCastWatcher.You }, CastSpellKindCondition { Kind: var carried }]
        && carried == kind
        && !ability.Text.Contains("you may", StringComparison.OrdinalIgnoreCase)
        && !ability.Text.Contains(" if ", StringComparison.OrdinalIgnoreCase)
        && (ability.Effects is [var effect]
                && KindedCastBodyMatches(ability.Text[(ability.Text.IndexOf(" spell, ", StringComparison.Ordinal) + " spell, ".Length)..].Trim(), effect)
            || ExactTriggerBody.BodyAfter(ability.Text, " spell, ") is { } body
                && ExactTriggerBody.Matches(body, NameIn(ability.Text), ability.Effects));

    // The source name as printed in the body ("Firebrand Archer deals 1 damage ..."): the reader keeps the card name in the text.
    private static string NameIn(string text) => ExactTriggerBody.BodyAfter(text, " spell, ") is { } body
        && body.IndexOf(" deals ", StringComparison.Ordinal) is > 0 and var at ? body[..at] : string.Empty;

    // The whole printed body has to be the one effect: the shared body reader drops a second clause ("you gain 1 life and draw a
    // card" reads as the life alone), so any "and" outside the instruction itself refuses the card.
    private static bool KindedCastBodyMatches(string body, IEffect effect)
    {
        if (body.Contains(" and ", StringComparison.Ordinal)) return false;
        static int? Number(string word) => word switch
        {
            "a" or "an" or "one" => 1, "two" => 2, "three" => 3, "four" => 4, "five" => 5,
            _ => int.TryParse(word, System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out var n) ? n : null,
        };
        return effect switch
        {
            DrawCardsEffect { Who: null, Value: StaticValue { Value: 1 } } => body == "draw a card.",
            ChangeLifeEffect { Who: null, Value: StaticValue { Value: var gain } } =>
                KindedLife().Match(body) is { Success: true } life && Number(life.Groups["n"].Value) == gain && gain > 0,
            DamagePlayerEffect { Who: "each opponent", Amount: var damage } =>
                KindedDamage().Match(body) is { Success: true } hit && Number(hit.Groups["n"].Value) == damage && damage > 0,
            CreateTokenEffect { Amount: StaticValue { Value: var count }, Tapped: false, CounterType: null } =>
                KindedToken().Match(body) is { Success: true } token && Number(token.Groups["n"].Value) == count && count > 0,
            _ => false,
        };
    }

    [GeneratedRegex(@"\Ayou gain (?<n>\d+) life\.\z", RegexOptions.CultureInvariant)]
    private static partial Regex KindedLife();

    [GeneratedRegex(@"\A[^,.]+? deals (?<n>\d+) damage to each opponent\.\z", RegexOptions.CultureInvariant)]
    private static partial Regex KindedDamage();

    [GeneratedRegex(@"\A(?:create|put) (?<n>a|an|one|two|three|\d+) \d+/\d+ [^.""]*? creature tokens?(?: with [a-z, ]+?)?(?: onto the battlefield)?\.\z",
        RegexOptions.CultureInvariant)]
    private static partial Regex KindedToken();

    [GeneratedRegex(@"\A(?:When|Whenever) you cast a spell,", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex BareCastTriggerText();

    private static string TriggerOrderPrompt(IReadOnlyList<TriggerEngine.Pending> batch) =>
        batch.Any(pending => pending.Ability.Trigger != TriggerType.OnEnterBattlefield)
            ? BeginningStepTriggerOrderPrompt : EntryTriggerOrderPrompt;

    private IEnumerable<PlayerId> EntryTriggerControllers(MatchState state) =>
        state.TurnOrder.SkipWhile(player => player != state.ActivePlayer)
            .Concat(state.TurnOrder.TakeWhile(player => player != state.ActivePlayer))
            .Where(player => _waitingTriggers.Any(pending => pending.Controller == player));

    /// <summary>Places supported entry and mandatory step-draw batches in APNAP order.</summary>
    // A once-each-turn trigger that already triggered this turn, or a second copy waiting beside its first, never triggered.
    private void PruneOncePerTurnTriggers(MatchState state)
    {
        var seen = new HashSet<(CardInstanceId, string)>();
        _waitingTriggers.RemoveAll(pending => TriggerOncePerTurn.IsLimited(pending.Ability)
            && (state.Cards.TryGet(pending.Source) is { } source && TriggerOncePerTurn.UsedThisTurn(state, source, pending.Ability)
                || !seen.Add((pending.Source, pending.Ability.Id))));
    }

    public bool PlacePendingTriggers(MatchState state, IEffectRuntime runtime)
    {
        // The preceding state-based actions may have ended the match. A multiplayer result
        // need not have a duel outcome, and no player gets priority to place triggers now.
        if (IsMatchConcluded(state)) return false;
        DetectCrimes(state, runtime);
        // CR 707.10c: the copies the last resolution put on the stack get their targets before anybody has priority.
        if (OfferCopyTargets(state, runtime)) return true;

        if (_cleanup is { Stage: CleanupStage.Checking } cleanup && _waitingTriggers.Count != 0)
        {
            ForgetUnplaceableCleanupTriggers(state, runtime);
            cleanup.Exceptional |= _waitingTriggers.Count != 0;
        }
        // CR 603.3b: in a Planechase game the planar abilities join their controller's batch (MagicRules.PlanechaseTriggerOrder.cs).
        var placed = _planechase ? PlaceTriggersWithPlanar(state, runtime) : PlaceSupportedEntryTriggers(state, runtime);
        placed |= PlaceUndercityRooms(state, runtime);
        return FinishCleanupAfterPlacement(state, runtime) || placed;
    }

    private bool PlaceSupportedEntryTriggers(MatchState state, IEffectRuntime runtime)
    {
        PruneOncePerTurnTriggers(state);
        // Do not consume a mixed/unsupported batch or silently invent its targets and choices.
        if (state.PendingDecisions.Count != 0 || _waitingTriggers.Count == 0
            || state.Phase == nameof(MagicPhase.Untap))
            return false;
        if (_waitingTriggers.Any(pending => !IsSupportedAutomaticTrigger(state, pending)
            || !state.TryGetPlayer(pending.Controller, out var controller) || controller.HasLost
            || !state.TurnOrder.Contains(pending.Controller)))
            return false;

        foreach (var player in EntryTriggerControllers(state).ToArray())
        {
            var batch = _waitingTriggers.Where(pending => pending.Controller == player).ToArray();
            if (batch.Length > 1 && !batch.All(pending => pending.PlacementOrder.HasValue))
            {
                runtime.CreateDecision(new DecisionRequest(runtime.NewDecisionId(), player, DecisionKind.OrderCards,
                    TriggerOrderPrompt(batch), batch.Select(pending =>
                        new DecisionOption(pending.Id, pending.Ability.Name, pending.Source)).ToArray(),
                    batch.Length, batch.Length, EntryTriggerOrderAbility) { RequiresOrdering = true });
                return true;
            }
            foreach (var pending in batch.OrderBy(pending => pending.PlacementOrder ?? 0))
            {
                if (TargetedEntryPrograms.IsTargeted(pending.Ability))
                {
                    var options = EntryTargetOptions(state, pending);
                    // CR603.3d: no legal required target means this trigger cannot be stacked.
                    if (options.Length == 0) { _waitingTriggers.Remove(pending); continue; }
                    // "up to one target" with nothing to choose: the trigger is put on the stack with no target.
                    if (options is [{ Id: NoTargetOption }]) { PlaceEntryTrigger(state, runtime, pending, []); continue; }
                    CreateEntryReturnTargetDecision(runtime, pending, options);
                    return true;
                }
                PlaceEntryTrigger(state, runtime, pending);
            }
        }
        return true;
    }

    private void PlaceEntryTrigger(MatchState state, IEffectRuntime runtime, TriggerEngine.Pending pending,
        IReadOnlyList<CardInstanceId>? targets = null, IReadOnlyList<PlayerId>? playerTargets = null, IReadOnlyList<StackItemId>? stackTargets = null)
    {
        var result = PutWaitingTriggerOnStack(state, runtime, pending, targets, playerTargets, stackTargets);
        if (!result.Accepted) throw new InvalidOperationException("An eligible entry trigger could not be placed.");
        state.PriorityChainStart = state.PriorityPlayer;
        state.PriorityPassedTwice = false;
    }

    private DecisionValidation ValidateEntryTriggerOrder(MatchState state, DecisionRequest request, DecisionAnswer answer)
    {
        var shape = DecisionValidator.Validate(request, answer);
        return shape.Success ? ValidateEntryTriggerOrderRequest(state, request) : shape;
    }

    private DecisionValidation ValidateEntryTriggerOrderRequest(MatchState state, DecisionRequest request)
    {
        var batch = _waitingTriggers.Where(pending => pending.Controller == request.Player).ToArray();
        if (request.Kind != DecisionKind.OrderCards || request.Prompt != TriggerOrderPrompt(batch)
            || !request.RequiresOrdering || request.MoveToZone is not null || request.TapOnArrival
            || batch.Length < 2 || request.MinSelections != batch.Length || request.MaxSelections != batch.Length
            || request.Options.Count != batch.Length || EntryTriggerControllers(state).FirstOrDefault(PlayerId.None) != request.Player
            || batch.Any(pending => !IsSupportedAutomaticTrigger(state, pending))
            || request.Options.Select(option => option.Id).Distinct(StringComparer.Ordinal).Count() != batch.Length
            || request.Options.Any(option => !option.Enabled || option.Amount != 0 || option.Group is not null
                || !batch.Any(pending => pending.Id == option.Id && pending.Source == option.Card && pending.Ability.Name == option.Label)))
            return DecisionValidation.Fail("The entry-trigger order is no longer available.");
        return DecisionValidation.Ok;
    }

    private DecisionValidation ApplyEntryTriggerOrder(MatchState state, DecisionRequest request, DecisionAnswer answer, IEffectRuntime runtime)
    {
        var validation = ValidateEntryTriggerOrder(state, request, answer);
        if (!validation.Success) return validation;
        // Validate the complete permutation before pushing any object; selection alone never resolves it.
        var ordered = answer.SelectedOptionIds.Select(id => _waitingTriggers.Single(pending => pending.Id == id)).ToArray();
        for (var index = 0; index < ordered.Length; index++)
        {
            var pending = ordered[index];
            _waitingTriggers[_waitingTriggers.IndexOf(pending)] = pending with { PlacementOrder = index };
        }
        runtime.Emit(new DecisionMadeEvent(request.Id, request.Player, request.Kind.ToString()));
        return DecisionValidation.Ok;
    }

    private void RemoveDepartedEntryTriggers(MatchState state)
    {
        bool Departed(PlayerId player) => state.TryGetPlayer(player, out var owner) && owner.HasLost;
        foreach (var player in state.Players.Where(player => player.HasLost))
            player.Delayed.RemoveAll(effect => DelayedUpkeepDraw.IsTagged(effect) || IsBerserkDelay(effect) || EndOfCombatDelayed.IsRecord(effect));
        // CR 800.4a: these unstacked abilities cease to exist; no synthetic order answer is made.
        _waitingTriggers.RemoveAll(pending => IsSupportedAutomaticTrigger(state, pending) && Departed(pending.Controller));
        // The initiative can pass on departure and add a separate trigger before priority returns.
        // Only unstacked triggers need a fresh APNAP order (CR 603.3b). A target question from a
        // partially placed batch cannot be answered while that batch has an unordered addition.
        if (state.Players.Any(player => player.HasLost))
        {
            var changedOrders = _waitingTriggers.GroupBy(pending => pending.Controller)
                .Where(batch => batch.Any(pending => pending.PlacementOrder.HasValue)
                    && batch.Any(pending => !pending.PlacementOrder.HasValue))
                .Select(batch => batch.Key).ToHashSet();
            for (var i = 0; i < _waitingTriggers.Count; i++)
                if (changedOrders.Contains(_waitingTriggers[i].Controller))
                    _waitingTriggers[i] = _waitingTriggers[i] with { PlacementOrder = null };

            foreach (var target in state.PendingDecisions.Where(IsEntryReturnTargetQuestion).ToArray())
            {
                if (PendingEntryReturnFor(state, target) is not null) continue;
                state.RemovePendingDecision(target.Id);
                var pending = _waitingTriggers.FindIndex(trigger => trigger.TargetDecisionId == target.Id.Value);
                if (pending >= 0)
                    _waitingTriggers[pending] = _waitingTriggers[pending] with { TargetDecisionId = null };
            }
        }

        // Let normal placement re-offer a changed batch; leave valid choices alone.
        foreach (var question in state.PendingDecisions.Where(request =>
                     request.AbilityId == EntryTriggerOrderAbility
                         ? Departed(request.Player) || !ValidateEntryTriggerOrderRequest(state, request).Success
                         : Departed(request.Player) && IsOptionalEntryReturnQuestion(request)).ToArray())
            state.RemovePendingDecision(question.Id);
        RefreshDepartedEntryTargets(state, static ability => ability.Targets is [PlayerTargetSpec] || TargetedEntryPrograms.DamageEntrySource(ability) is not null);
    }
}
