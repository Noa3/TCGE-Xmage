// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>
/// Rejects explicit coverage gaps and checks the finite whole-spell forms that the
/// generic per-line reader cannot cover. This is not a universal semantic certificate.
/// </summary>
internal static partial class ImportedTextCoverage
{
    private static readonly string[] PermanentTypes =
        { "Creature", "Land", "Artifact", "Enchantment", "Planeswalker", "Battle" };
    private const string ChosenTypeDraw = "Choose a creature type. Draw a card for each permanent you control of that type.";
    private const string GraveyardDraw = "Draw cards equal to the number of instant and sorcery cards in your graveyard.";
    private const string FixedAttackTaxPrefix = "Creatures can't attack you unless their controller pays {";
    private const string FixedAttackTaxSuffix = "} for each creature they control that's attacking you";
    private const string SharedCreatureTypeRule = "Each creature gets +1/+1 for each other creature on the battlefield that shares at least one creature type with it.";
    private const string SharedCreatureTypeReminder = " (For example, if two Goblin Warriors and a Goblin Shaman are on the battlefield, each gets +2/+2.)";

    internal static bool Accept(MagicCardPool pool, CardDefinition definition, int unreadableLines)
    {
        if (definition.Name == TheHiveRecipe.Name)
            return unreadableLines == 0 && TheHiveRecipe.Accept(pool, definition);
        if (definition.Name == NevinyrralsDiskRecipe.Name)
            return unreadableLines == 0 && NevinyrralsDiskRecipe.Accept(pool, definition);
        if (FearAuraRecipe.IsCandidate(definition))
            return unreadableLines == 0 && FearAuraRecipe.Accept(pool, definition);
        if (ElementalBlastRecipe.Candidate(definition) is { } blast)
            return unreadableLines == 0 && blast.Accept(pool, definition);
        if (ModalSpells.IsModalSpell(definition) && pool.SpellEntryOf(definition.Id) is ActivatedAbility { Effects: [ModalSpellAnnouncement] })
            return unreadableLines == 0 && pool.ModalSpellModes(definition) is not null
                && pool.GetAbilities(definition).Count == 0 && pool.GetTargetSpecs(definition).Count == 0;
        if (AlphaColorCounterRecipe.IsCandidate(definition.Name, definition.SetCode))
            return unreadableLines == 0 && AlphaColorCounterRecipe.Accept(pool, definition);
        if (AnkhOfMishraRecipe.IsCandidate(definition.Name, definition.SetCode))
            return unreadableLines == 0 && AcceptLandControllerDamage(pool, definition, AnkhOfMishraRecipe.Supports, 2);
        if (DingusEggRecipe.IsCandidate(definition.Name, definition.SetCode))
            return unreadableLines == 0 && AcceptLandControllerDamage(pool, definition, DingusEggRecipe.Supports, 4);
        if (FastbondRecipe.IsCandidate(definition.Name, definition.SetCode))
            return unreadableLines == 0 && AcceptFastbond(pool, definition);
        if (BasiliskCombatRecipe.IsCandidate(definition.Name, definition.SetCode))
            return unreadableLines == 0 && AcceptBasiliskCombat(pool, definition);
        if (CopperTabletRecipe.IsCandidate(definition.Name, definition.SetCode))
            return unreadableLines == 0 && CopperTabletRecipe.Accept(pool, definition);
        if (definition.Name == OathOfDruidsRecipe.Name)
            return OathOfDruidsRecipe.Accept(pool, definition);
        if (HowlingMineRecipe.IsCandidate(definition.Name, definition.SetCode))
            return unreadableLines == 0 && HowlingMineRecipe.Accept(pool, definition);
        if (MeekstoneRecipe.IsCandidate(definition.Name, definition.SetCode))
            return unreadableLines == 0 && MeekstoneRecipe.Accept(pool, definition);
        if (KarmaRecipe.IsCandidate(definition.Name, definition.SetCode))
            return unreadableLines == 0 && KarmaRecipe.Accept(pool, definition);
        if (VerduranEnchantressRecipe.IsCandidate(definition.Name, definition.SetCode))
            return unreadableLines == 0 && VerduranEnchantressRecipe.Accept(pool, definition);
        if (definition.Name == SolemnSimulacrumRecipe.Name)
            return unreadableLines == 0 && SolemnSimulacrumRecipe.Accept(pool, definition);
        if (AlphaLuckyCharmRecipe.IsCandidate(definition.Name, definition.SetCode))
            return unreadableLines == 0 && AlphaLuckyCharmRecipe.Accept(pool, definition);
        if (definition.Name == SoulNetRecipe.Name)
            return unreadableLines == 0 && SoulNetRecipe.Accept(pool, definition);
        if (ForceOfNatureRecipe.IsCandidate(definition.Name, definition.SetCode))
            return unreadableLines == 0 && ForceOfNatureRecipe.Accept(pool, definition);
        if (PhantasmalForcesRecipe.IsCandidate(definition.Name, definition.SetCode))
            return unreadableLines == 0 && PhantasmalForcesRecipe.Accept(pool, definition);
        if (GaeasLiegeRecipe.IsCandidate(definition.Name, definition.SetCode))
            return unreadableLines == 0 && GaeasLiegeRecipe.Accept(pool, definition);
        if (PlagueRatsRecipe.IsCandidate(definition.Name, definition.SetCode))
            return unreadableLines == 0 && PlagueRatsRecipe.Accept(pool, definition);
        if (KeldonWarlordRecipe.IsCandidate(definition.Name, definition.SetCode))
            return unreadableLines == 0 && KeldonWarlordRecipe.HasCastProgram(pool, definition);
        if (FungusaurRecipe.IsCandidate(definition.Name, definition.SetCode))
            return unreadableLines == 0 && FungusaurRecipe.Accept(pool, definition);
        if (AlphaWallRemovalRecipe.IsCandidate(definition.Name, definition.SetCode))
            return unreadableLines == 0 && AlphaWallRemovalRecipe.Accept(pool, definition);
        if (BraingeyserRecipe.IsCandidate(definition))
            return unreadableLines == 0 && BraingeyserRecipe.Accept(pool, definition);
        if (SpellBlastRecipe.IsCandidate(definition.Name, definition.SetCode))
            return unreadableLines == 0 && SpellBlastRecipe.Accept(pool, definition);
        if (StreamOfLifeRecipe.IsCandidate(definition))
            return unreadableLines == 0 && StreamOfLifeRecipe.Accept(pool, definition);
        if (HowlFromBeyondRecipe.IsCandidate(definition))
            return unreadableLines == 0 && HowlFromBeyondRecipe.Accept(pool, definition);
        if (TwiddleRecipe.IsCandidate(definition.Name, definition.SetCode))
            return unreadableLines == 0 && TwiddleRecipe.Accept(pool, definition);
        if (ManaShortRecipe.IsCandidate(definition.Name, definition.SetCode))
            return unreadableLines == 0 && ManaShortRecipe.Accept(pool, definition);
        if (RoyalAssassinRecipe.IsCandidate(definition.Name, definition.SetCode))
            return unreadableLines == 0 && RoyalAssassinRecipe.Accept(pool, definition);
        if (NorthernPaladinRecipe.IsCandidate(definition.Name, definition.SetCode))
            return unreadableLines == 0 && NorthernPaladinRecipe.Accept(pool, definition);
        if (DwarvenWarriorsRecipe.IsCandidate(definition.Name, definition.SetCode))
            return unreadableLines == 0 && DwarvenWarriorsRecipe.Accept(pool, definition);
        if (AlphaRegenerationRecipe.IsCandidate(definition.Name, definition.SetCode))
            return unreadableLines == 0 && AlphaRegenerationRecipe.Accept(pool, definition);
        if (LowPowerBlockerCreatureRecipe.Knows(definition.Name))
            return unreadableLines == 0 && AcceptLowPowerBlockerCreature(pool, definition);
        if (MinimumPowerBlockerRecipe.KnowsEdition(definition.Name, definition.SetCode))
            return unreadableLines == 0 && AcceptMinimumPowerBlocker(pool, definition);
        if (AlphaAnthemRecipe.IsCandidate(definition.Name, definition.SetCode))
            return AcceptAlphaAnthem(pool, definition);
        if (AlphaSubtypeLandwalkRecipe.IsCandidate(definition.Name, definition.SetCode))
            return AcceptAlphaSubtypeLandwalk(pool, definition);
        if (ControllerAnthemRecipe.Knows(definition.Name))
            return AcceptControllerAnthem(pool, definition);
        if (BenalishHeroRecipe.Owns(definition.Name, definition.SetCode))
            return unreadableLines == 0 && BenalishHeroRecipe.Matches(definition)
                && pool.GetAbilities(definition).Count == 0 && pool.GetTargetSpecs(definition).Count == 0
                && pool.SpellEntryOf(definition.Id) is ActivatedAbility { IsManaAbility: false, CanActivateOnSelf: true,
                    Activation.Count: 0, Targets.Count: 0, Effects.Count: 0 } hero
                && hero.Id == definition.Id + ":spell" && hero.Text == definition.OracleText
                && PriceMatches(pool, definition, hero, 0, [MagicColors.White]);
        if (BerserkRecipe.IsAlphaCandidate(definition))
            return unreadableLines == 0 && AcceptBerserk(pool, definition);
        if (BlazeOfGloryRecipe.IsCandidate(definition))
            return unreadableLines == 0 && BlazeOfGloryRecipe.Accept(pool, definition);
        if (BlackViseRecipe.IsCandidate(definition))
            return unreadableLines == 0 && BlackViseRecipe.Accept(pool, definition);
        if (OtherworldlyJourneyRecipe.Knows(definition.Name))
            return unreadableLines == 0 && AcceptOtherworldlyJourney(pool, definition);
        if (definition.Name == TawnosEnduresRecipe.Name)
            return unreadableLines == 0 && TawnosEnduresRecipe.Accept(pool, definition);
        if (definition.Name == VoyagerStaffRecipe.Name)
            return unreadableLines == 0 && VoyagerStaffRecipe.Accept(pool, definition);
        if (definition.Name == BrackishBlunderRecipe.Name)
            return BrackishBlunderRecipe.Accept(pool, definition);
        if (definition.Name == DivertDisasterRecipe.Name)
            return DivertDisasterRecipe.Accept(pool, definition);
        if (FixedDeathTokenRecipe.Knows(definition.Name))
            return FixedDeathTokenRecipe.Accept(pool, definition);
        if (SmallCreatureReanimationRecipe.Knows(definition.Name))
            return unreadableLines == 0 && SmallCreatureReanimationRecipe.Accept(pool, definition);
        if (RaidEntryRecipe.Knows(definition.Name))
            return unreadableLines == 0 && RaidEntryRecipe.Accept(pool, definition);
        if (OpponentDiscardEntryRecipe.Knows(definition.Name))
            return unreadableLines == 0 && OpponentDiscardEntryRecipe.Accept(pool, definition);
        if (ArtifactEntryGraveyardDrawRecipe.Knows(definition.Name))
            return unreadableLines == 0 && ArtifactEntryGraveyardDrawRecipe.Accept(pool, definition);
        if (FoodDrawArtifactRecipe.Knows(definition.Name))
            return unreadableLines == 0 && FoodDrawArtifactRecipe.Accept(pool, definition);
        if (ScrySacrificeArtifactRecipe.Knows(definition.Name))
            return unreadableLines == 0 && ScrySacrificeArtifactRecipe.Accept(pool, definition);
        if (definition.Name == MyrIncubatorRecipe.Name)
            return unreadableLines == 0 && MyrIncubatorRecipe.Accept(pool, definition);
        if (definition.Name == OriqLoremageRecipe.Name)
            return unreadableLines == 0 && OriqLoremageRecipe.Accept(pool, definition);
        if (definition.Name == VileEntomberRecipe.Name)
            return unreadableLines == 0 && VileEntomberRecipe.Accept(pool, definition);
        if (definition.Name == DisciplesOfGixRecipe.Name)
            return unreadableLines == 0 && DisciplesOfGixRecipe.Accept(pool, definition);
        if (EntryCreatureAdjustmentRecipe.Knows(definition.Name))
            return unreadableLines == 0 && EntryCreatureAdjustmentRecipe.Accept(pool, definition);
        if (EntryTeamBoostRecipe.Knows(definition.Name))
            return unreadableLines == 0 && EntryTeamBoostRecipe.Accept(pool, definition);
        if (EntryOtherCreatureCountersRecipe.Knows(definition.Name))
            return unreadableLines == 0 && EntryOtherCreatureCountersRecipe.Accept(pool, definition);
        if (EntryGroupUntapRecipe.Knows(definition.Name))
            return unreadableLines == 0 && EntryGroupUntapRecipe.Accept(pool, definition);
        if (EntrySurveilOneCreatureRecipe.Knows(definition.Name))
            return unreadableLines == 0 && EntrySurveilOneCreatureRecipe.Accept(pool, definition);
        if (EntrySeekRecipe.Knows(definition.Name))
            return unreadableLines == 0 && EntrySeekRecipe.Accept(pool, definition);
        if (EntrySelfMillRecipe.Knows(definition.Name))
            return unreadableLines == 0 && EntrySelfMillRecipe.Accept(pool, definition);
        if (EntryPlayerMillRecipe.Knows(definition.Name))
            return unreadableLines == 0 && EntryPlayerMillRecipe.Accept(pool, definition);
        if (EntryLifeChangeRecipe.Knows(definition.Name))
            return unreadableLines == 0 && EntryLifeChangeRecipe.Accept(pool, definition);
        if (EntryLifeDrawRecipe.IsCandidate(definition.Name, definition.SetCode))
            return unreadableLines == 0 && EntryLifeDrawRecipe.Accept(pool, definition);
        if (EntryLootRecipe.Knows(definition.Name))
            return unreadableLines == 0 && EntryLootRecipe.Accept(pool, definition);
        if (EntryRummageRecipe.Knows(definition.Name))
            return unreadableLines == 0 && EntryRummageRecipe.Accept(pool, definition);
        if (EntryExploreRecipe.Knows(definition.Name))
            return unreadableLines == 0 && EntryExploreRecipe.Accept(pool, definition);
        if (EntryOneDamageRecipe.Knows(definition.Name))
            return unreadableLines == 0 && EntryOneDamageRecipe.Accept(pool, definition);
        if (OmenEnchantmentRecipe.Knows(definition.Name))
            return unreadableLines == 0 && OmenEnchantmentRecipe.Accept(pool, definition);
        if (SupplyArtifactRecipe.Knows(definition.Name))
            return unreadableLines == 0 && SupplyArtifactRecipe.Accept(pool, definition);
        if (ManaConversionArtifactRecipe.Knows(definition.Name))
            return unreadableLines == 0 && ManaConversionArtifactRecipe.Accept(pool, definition);
        if (CreatureControlArtifactRecipe.Knows(definition.Name))
            return unreadableLines == 0 && CreatureControlArtifactRecipe.Accept(pool, definition);
        if (DistinctManaArtifactRecipe.Knows(definition.Name))
            return unreadableLines == 0 && DistinctManaArtifactRecipe.Accept(pool, definition);
        if (SpellCastGrowthRecipe.Knows(definition.Name))
            return unreadableLines == 0 && SpellCastGrowthRecipe.Accept(pool, definition);
        if (BattleCryRecipe.Knows(definition.Name))
            return unreadableLines == 0 && BattleCryRecipe.Accept(pool, definition);
        if (definition.Name == AngelicGuardianRecipe.Name)
            return unreadableLines == 0 && AngelicGuardianRecipe.Accept(pool, definition);
        if (DeathCounterDrawRecipe.Knows(definition.Name))
            return unreadableLines == 0 && DeathCounterDrawRecipe.Accept(pool, definition);
        if (CorpseAugurRecipe.Knows(definition.Name))
            return unreadableLines == 0 && CorpseAugurRecipe.Accept(pool, definition);
        if (TreasureSpellRecipe.Knows(definition.Name))
            return AcceptTreasureSpell(pool, definition);
        if (NoRegenerationDestructionRecipe.Knows(definition.Name))
            return NoRegenerationDestructionRecipe.Accept(pool, definition);
        if (GraveyardExileSpellRecipe.Knows(definition.Name))
            return GraveyardExileSpellRecipe.Accept(pool, definition);
        if (UpToTwoGraveyardReturnRecipe.Knows(definition.Name))
            return unreadableLines == 0 && UpToTwoGraveyardReturnRecipe.Accept(pool, definition);
        if (ArtifactReanimationRecipe.Knows(definition.Name))
            return unreadableLines == 0 && ArtifactReanimationRecipe.Accept(pool, definition);
        if (OwnGraveyardLibraryTopRecipe.Knows(definition.Name))
            return unreadableLines == 0 && OwnGraveyardLibraryTopRecipe.Accept(pool, definition);
        if (RestrictedCounterspellRecipe.Knows(definition.Name))
            return RestrictedCounterspellRecipe.Accept(pool, definition);
        if (GroundBlockSpellRecipe.Knows(definition.Name))
            return GroundBlockSpellRecipe.Accept(pool, definition);
        if (FilteredCreatureSweepRecipe.Knows(definition.Name))
            return FilteredCreatureSweepRecipe.Accept(pool, definition);
        if (FilteredPermanentSweepRecipe.Knows(definition.Name))
            return FilteredPermanentSweepRecipe.Accept(pool, definition);
        if (ExileSweepRecipe.Knows(definition.Name))
            return ExileSweepRecipe.Accept(pool, definition);
        if (ModalExileSweepRecipe.Knows(definition.Name))
            return ModalExileSweepRecipe.AcceptedEffect(pool, definition) is not null;
        if (SpellRestrictionRecipe.Knows(definition.Name))
            return SpellRestrictionRecipe.Accept(pool, definition);
        if (VariableDamageSpellRecipe.Knows(definition.Name))
            return VariableDamageSpellRecipe.Accept(pool, definition);
        if (FixedDamageSweepRecipe.Knows(definition.Name))
            return unreadableLines == 0 && FixedDamageSweepRecipe.Accept(pool, definition);
        if (definition.Name == GoblinGatheringRecipe.Name)
            return unreadableLines == 0 && GoblinGatheringRecipe.Accept(pool, definition);
        if (definition.Name == ConfrontTheAssaultRecipe.Name)
            return unreadableLines == 0 && ConfrontTheAssaultRecipe.Accept(pool, definition);
        if (definition.Name == FlurryOfWingsRecipe.Name)
            return unreadableLines == 0 && FlurryOfWingsRecipe.Accept(pool, definition);
        if (ControlledLandCountDamageRecipe.Knows(definition.Name))
            return unreadableLines == 0 && ControlledLandCountDamageRecipe.Accept(pool, definition);
        if (LavaDamageRecipe.Knows(definition.Name))
            return unreadableLines == 0 && LavaDamageRecipe.Accept(pool, definition);
        if (AttackingCreatureBoostRecipe.Knows(definition.Name))
            return unreadableLines == 0 && AttackingCreatureBoostRecipe.Accept(pool, definition);
        if (SelfExtraTurnRecipe.Knows(definition.Name))
            return unreadableLines == 0 && SelfExtraTurnRecipe.Accept(pool, definition);
        if (definition.Name == SummerBloomRecipe.Name)
            return unreadableLines == 0 && SummerBloomRecipe.Accept(pool, definition);
        if (definition.Name == ExploreSpellRecipe.Name)
            return unreadableLines == 0 && ExploreSpellRecipe.Accept(pool, definition);
        if (VariableEntryCreatureRecipe.Knows(definition.Name))
            return VariableEntryCreatureRecipe.Accept(pool, definition);
        if (FlailingCreatureRecipe.Knows(definition.Name))
            return unreadableLines == 0 && FlailingCreatureRecipe.Accept(pool, definition);
        if (PublicKeywordLossRecipe.Knows(definition.Name))
            return unreadableLines == 0 && PublicKeywordLossRecipe.Accept(pool, definition);
        if (SelfFlyingRecipe.Knows(definition.Name, definition.SetCode))
            return unreadableLines == 0 && SelfFlyingRecipe.Accept(pool, definition);
        if (GlitteringCatRecipe.Knows(definition.Name))
            return unreadableLines == 0 && GlitteringCatRecipe.Accept(pool, definition);
        if (definition.Name == InfiniteHourglassRecipe.Name)
            return unreadableLines == 0 && InfiniteHourglassRecipe.Accept(pool, definition);
        if (definition.Name == ArmageddonClockRecipe.Name)
            return unreadableLines == 0 && ArmageddonClockRecipe.Accept(pool, definition);
        if (definition.Name == OneRingRecipe.Name)
            return unreadableLines == 0 && OneRingRecipe.Accept(pool, definition);
        if (MongerDamageRecipe.Knows(definition.Name))
            return unreadableLines == 0 && MongerDamageRecipe.Accept(pool, definition);
        if (definition.Name == SailmongerRecipe.Name)
            return unreadableLines == 0 && SailmongerRecipe.Accept(pool, definition);
        if (PublicDefensiveActivationRecipe.Knows(definition.Name))
            return unreadableLines == 0 && PublicDefensiveActivationRecipe.Accept(pool, definition);
        if (PublicDiscardActivationRecipe.Knows(definition.Name))
            return unreadableLines == 0 && PublicDiscardActivationRecipe.Accept(pool, definition);
        if (PublicTimedActivationRecipe.Knows(definition.Name, definition.SetCode))
            return unreadableLines == 0 && PublicTimedActivationRecipe.Accept(pool, definition);
        if (PublicLandAndGraveyardActivationRecipe.Knows(definition.Name))
            return unreadableLines == 0 && PublicLandAndGraveyardActivationRecipe.Accept(pool, definition);
        if (RemovalTokenSpellRecipe.Knows(definition.Name))
            return RemovalTokenSpellRecipe.Accept(pool, definition);
        if (definition.Name == GraveyardSweepRecipe.Crypt)
            return unreadableLines == 0 && GraveyardSweepRecipe.AcceptCrypt(pool, definition);
        if (GraveyardSweepRecipe.KnowsSpell(definition.Name))
            return GraveyardSweepRecipe.AcceptSpell(pool, definition);
        if (definition.Name == SentinelTotemRecipe.Name)
            return unreadableLines == 0 && SentinelTotemRecipe.Accept(pool, definition);
        if (definition.Name == RelicOfProgenitusRecipe.Name)
            return unreadableLines == 0 && RelicOfProgenitusRecipe.Accept(pool, definition);
        if (definition.Name == CrookOfCondemnationRecipe.Name)
            return unreadableLines == 0 && CrookOfCondemnationRecipe.Accept(pool, definition);
        if (definition.Name == ScrabblingClawsRecipe.Name)
            return unreadableLines == 0 && ScrabblingClawsRecipe.Accept(pool, definition);
        if (definition.Name == PhyrexianFurnaceRecipe.Name)
            return unreadableLines == 0 && PhyrexianFurnaceRecipe.Accept(pool, definition);
        if (definition.Name == LanternOfTheLostRecipe.Name)
            return unreadableLines == 0 && LanternOfTheLostRecipe.Accept(pool, definition);
        if (definition.Name == NihilSpellbombRecipe.Name)
            return unreadableLines == 0 && NihilSpellbombRecipe.Accept(pool, definition);
        if (definition.Name == AetherSpellbombRecipe.Name)
            return unreadableLines == 0 && AetherSpellbombRecipe.Accept(pool, definition);
        if (definition.Name == DarksteelForgeRecipe.Name)
            return unreadableLines == 0 && DarksteelForgeRecipe.Accept(pool, definition);
        if (definition.Name == SoulGuideLanternRecipe.Name)
            return unreadableLines == 0 && SoulGuideLanternRecipe.Accept(pool, definition);
        if (definition.Name == RiverguardReflexesRecipe.Name)
            return unreadableLines == 0 && RiverguardReflexesRecipe.Accept(pool, definition);
        if (AdditionalDiscardTreasureRecipe.Knows(definition.Name))
            return AcceptAdditionalDiscardTreasure(pool, definition);
        if (AdditionalDiscardDrawRecipe.Knows(definition.Name))
            return AcceptAdditionalDiscardDraw(pool, definition);
        if (AdditionalSacrificeDrawRecipe.Knows(definition.Name))
            return AcceptAdditionalSacrificeDraw(pool, definition);
        if (AdditionalSacrificeDamageRecipe.Knows(definition.Name))
            return AdditionalSacrificeDamageRecipe.Accept(pool, definition);
        if (SacrificeManaValueDrawRecipe.Knows(definition.Name))
            return AcceptSacrificeManaValueDraw(pool, definition);
        if (SacrificeManaArtifactRecipe.Knows(definition.Name))
            return unreadableLines == 0 && SacrificeManaArtifactRecipe.Accept(pool, definition);
        if (CreatureSacrificeAltarRecipe.Knows(definition.Name))
            return unreadableLines == 0 && CreatureSacrificeAltarRecipe.Accept(pool, definition);
        if (MonolithArtifactRecipe.Knows(definition.Name))
            return unreadableLines == 0 && MonolithArtifactRecipe.Accept(pool, definition);
        if (ArtifactCountManaRecipe.Knows(definition.Name))
            return unreadableLines == 0 && ArtifactCountManaRecipe.Accept(pool, definition);
        if (definition.Name == MoxAmberRecipe.Name)
            return unreadableLines == 0 && MoxAmberRecipe.Accept(pool, definition);
        if (definition.Name == ManaCryptRecipe.Name)
            return unreadableLines == 0 && ManaCryptRecipe.Accept(pool, definition);
        if (AscendRecipe.Knows(definition.Name))
            return AscendRecipe.Accept(pool, definition);
        if (CreatureSelfPowerDamageRecipe.Knows(definition.Name))
            return CreatureSelfPowerDamageRecipe.Accept(pool, definition);
        if (FightSpellRecipe.Knows(definition.Name))
            return FightSpellRecipe.Accept(pool, definition);
        if (CreaturePowerDamageSpellRecipe.Knows(definition.Name))
            return CreaturePowerDamageSpellRecipe.Accept(pool, definition);
        if (ControlledCreatureCounterSpellRecipe.Knows(definition.Name))
            return ControlledCreatureCounterSpellRecipe.Accept(pool, definition);
        if (SwampCreatureStatsRecipe.Knows(definition.Name))
            return unreadableLines == 0 && SwampCreatureStatsRecipe.Accept(pool, definition);
        if (InstillEnergyRecipe.IsCandidate(definition.Name, definition.SetCode))
            return unreadableLines == 0 && AcceptInstillEnergy(pool, definition);
        if (CountedAuraRecipe.Knows(definition.Name))
            return unreadableLines == 0 && CountedAuraRecipe.Accept(pool, definition);
        if (definition.Name == AnimateWallRecipe.Name)
            return unreadableLines == 0 && AnimateWallRecipe.Accept(pool, definition);
        if (AnimateArtifactRecipe.IsCandidate(definition))
            return unreadableLines == 0 && AnimateArtifactRecipe.Accept(pool, definition);
        if (AnimateDeadRecipe.IsCandidate(definition))
            return unreadableLines == 0 && AnimateDeadRecipe.Accept(pool, definition);
        if (WardRecipe.Candidate(definition) is { } ward)
            return unreadableLines == 0 && ward.Accept(pool, definition);
        // Keep catalogue admission closed: other admitted legacy searches (e.g. Entomb
        // and Moon-Blessed Cleric) incorrectly attempt raw battlefield placement.
        if (BlessingRecipe.IsAlphaCandidate(definition))
            return false;
        if (BurrowingRecipe.IsCandidate(definition))
            return unreadableLines == 0 && BurrowingRecipe.Accept(pool, definition);
        if (definition.Id == BalanceRecipe.Printing)
            return BalanceRecipe.Accept(pool, definition);
        if (CreatureEntryCountDrawRecipe.Knows(definition.Name))
            return unreadableLines == 0 && CreatureEntryCountDrawRecipe.Accept(pool, definition);
        if (definition.Name == PrismaticOmenRecipe.Name)
            return PrismaticOmenRecipe.Accept(pool, definition);
        if (BloodMoonStatics.IsSource(definition))
            return unreadableLines == 0 && BloodMoonStatics.Accept(pool, definition);
        if (EntryTriggerDoubling.IsWholeText(definition))
            return unreadableLines == 0 && EntryTriggerDoubling.Accept(pool, definition);
        if (ArtifactActivationBan.IsSource(definition))
            return unreadableLines == 0 && ArtifactActivationBan.Accept(pool, definition);
        if (ConversionStatics.IsSource(definition))
            return ConversionStatics.Accept(pool, definition);
        if (WinterOrbStatics.IsSource(definition))
            return WinterOrbStatics.Accept(pool, definition);
        if (TorporOrbStatics.IsSource(definition))
            return unreadableLines == 0 && TorporOrbStatics.Accept(pool, definition);
        if (SmokeStatics.IsSource(definition))
            return SmokeStatics.Accept(pool, definition);
        if (ActivatedAbilityTax.IsSource(definition))
            return ActivatedAbilityTax.Accept(pool, definition);
        if (EnsnaringBridgeStatics.IsSource(definition))
            return EnsnaringBridgeStatics.Accept(pool, definition);
        if (AvacynStatics.IsSource(definition))
            return AvacynStatics.Accept(pool, definition);
        if (TelepathyStatics.IsSource(definition))
            return TelepathyStatics.Accept(pool, definition);
        if (IslandSanctuaryStatics.IsSource(definition))
            return IslandSanctuaryStatics.Accept(pool, definition);
        if (HeliodStatics.IsSource(definition))
            return HeliodStatics.Accept(pool, definition);
        if (Abundance.IsSource(definition))
            return Abundance.Accept(pool, definition);
        if (DoomsdayRecipe.Matches(definition))
            return AcceptDoomsday(pool, definition);
        if (LibraryOfLengStatics.IsSource(definition))
            return LibraryOfLengStatics.Accept(pool, definition);
        if (Soulbond.HasSoulbond(definition))
            return unreadableLines == 0 && Soulbond.Accept(pool, definition);
        if (LivingLandsStatics.IsSource(definition))
            return unreadableLines == 0 && LivingLandsStatics.Accept(pool, definition);
        if (TitaniaSongStatics.IsSource(definition))
            return unreadableLines == 0 && TitaniaSongStatics.Accept(pool, definition);
        if (definition.Name == DryadAdditionalLandRecipe.Name)
            return DryadAdditionalLandRecipe.Accept(pool, definition);
        if (StaticLandPlayRecipe.Knows(definition.Name))
            return StaticLandPlayRecipe.Accept(pool, definition);
        if (definition.Name == OptionalLandAbility.Ranger)
            return unreadableLines == 0 && OptionalLandAbility.AcceptRanger(pool, definition);
        if (EntryGainDualLandRecipe.Knows(definition.Name))
            return EntryGainDualLandRecipe.Accept(pool, definition);
        if (TwoLifeEntryLandRecipe.Knows(definition.Name))
            return TwoLifeEntryLandRecipe.Accept(pool, definition);
        if (definition.Name == PiranhaMarshRecipe.Name)
            return PiranhaMarshRecipe.Accept(pool, definition);
        if (definition.Name == BojukaBogRecipe.Name)
            return BojukaBogRecipe.Accept(pool, definition);
        if (definition.Name == GontiRecipe.Name)
            return GontiRecipe.Accept(pool, definition);
        if (definition.Name is NettlingImpRecipe.ImpName or NettlingImpRecipe.NorrittName)
            return NettlingImpRecipe.Accept(pool, definition);
        if (definition.Name == ThunderstaffStatics.Name)
            return ThunderstaffStatics.Accept(pool, definition);
        if (definition.Name == DandanStatics.Name)
            return DandanStatics.Accept(pool, definition);
        if (EntryCombatLandRecipe.Knows(definition.Name))
            return unreadableLines == 0 && EntryCombatLandRecipe.Accept(pool, definition);
        if (EntryTokenLandRecipe.Knows(definition.Name))
            return unreadableLines == 0 && EntryTokenLandRecipe.Accept(pool, definition);
        if (ThunderJunctionDesertRecipe.Knows(definition.Name))
            return ThunderJunctionDesertRecipe.Accept(pool, definition);
        if (definition.Name == ScavengerGroundsRecipe.Name)
            return unreadableLines == 0 && ScavengerGroundsRecipe.Accept(pool, definition);
        if (SelfSacrificeLandDestructionRecipe.Knows(definition.Name))
            return SelfSacrificeLandDestructionRecipe.Accept(pool, definition);
        if (MemorialDrawAndTokensRecipe.Knows(definition.Name))
            return MemorialDrawAndTokensRecipe.Accept(pool, definition);
        if (GraveyardSalvageLandRecipe.Knows(definition.Name))
            return unreadableLines == 0 && GraveyardSalvageLandRecipe.Accept(pool, definition);
        if (definition.Name == CommandBeaconRecipe.Name)
            return unreadableLines == 0 && CommandBeaconRecipe.Accept(pool, definition);
        if (FlyingTokenLandRecipe.Knows(definition.Name))
            return unreadableLines == 0 && FlyingTokenLandRecipe.Accept(pool, definition);
        if (FixedTokenLandRecipe.Knows(definition.Name))
            return unreadableLines == 0 && FixedTokenLandRecipe.Accept(pool, definition);
        if (BlightedDamageLifeLandRecipe.Knows(definition.Name))
            return unreadableLines == 0 && BlightedDamageLifeLandRecipe.Accept(pool, definition);
        if (SacrificeDrawLandRecipe.Knows(definition.Name))
            return unreadableLines == 0 && SacrificeDrawLandRecipe.Accept(pool, definition);
        if (CreatureSacrificeLandRecipe.Knows(definition.Name))
            return unreadableLines == 0 && CreatureSacrificeLandRecipe.Accept(pool, definition);
        if (CreatureSacrificeCreatureRecipe.Knows(definition.Name))
            return unreadableLines == 0 && CreatureSacrificeCreatureRecipe.Accept(pool, definition);
        if (CreatureSacrificePumpRecipe.Knows(definition.Name))
            return unreadableLines == 0 && CreatureSacrificePumpRecipe.Accept(pool, definition);
        if (PaidTeamBoostRecipe.Knows(definition.Name))
            return unreadableLines == 0 && PaidTeamBoostRecipe.Accept(pool, definition);
        if (CreatureSacrificeCounterRecipe.Knows(definition.Name))
            return unreadableLines == 0 && CreatureSacrificeCounterRecipe.Accept(pool, definition);
        if (definition.Name == VampiricRitesRecipe.Name)
            return unreadableLines == 0 && VampiricRitesRecipe.Accept(pool, definition);
        if (definition.Name == GoblinBombardmentRecipe.Name)
            return unreadableLines == 0 && GoblinBombardmentRecipe.Accept(pool, definition);
        if (definition.Name == AttritionRecipe.Name)
            return unreadableLines == 0 && AttritionRecipe.Accept(pool, definition);
        if (definition.Name == SealOfDoomRecipe.Name)
            return unreadableLines == 0 && SealOfDoomRecipe.Accept(pool, definition);
        if (definition.Name == ExecutionersCapsuleRecipe.Name)
            return unreadableLines == 0 && ExecutionersCapsuleRecipe.Accept(pool, definition);
        if (definition.Name == StrongholdAssassinRecipe.Name)
            return unreadableLines == 0 && StrongholdAssassinRecipe.Accept(pool, definition);
        if (definition.Name == HaywireMiteRecipe.Name)
            return unreadableLines == 0 && HaywireMiteRecipe.Accept(pool, definition);
        if (GraveyardSacrificeExileRecipe.Knows(definition.Name))
            return unreadableLines == 0 && GraveyardSacrificeExileRecipe.Accept(pool, definition);
        if (RepeatableGraveyardExileRecipe.Knows(definition.Name))
            return unreadableLines == 0 && RepeatableGraveyardExileRecipe.Accept(pool, definition);
        if (GoblinSacrificePumpRecipe.Knows(definition.Name))
            return unreadableLines == 0 && GoblinSacrificePumpRecipe.Accept(pool, definition);
        if (definition.Name == SkirkProspectorRecipe.Name)
            return unreadableLines == 0 && SkirkProspectorRecipe.Accept(pool, definition);
        if (ConditionalDrawLandRecipe.Knows(definition.Name))
            return unreadableLines == 0 && ConditionalDrawLandRecipe.Accept(pool, definition);
        if (ThresholdLandRecipe.Knows(definition.Name))
            return unreadableLines == 0 && ThresholdLandRecipe.Accept(pool, definition);
        if (PanoramaLandRecipe.Knows(definition.Name))
            return unreadableLines == 0 && PanoramaLandRecipe.Accept(pool, definition);
        if (definition.Name == BlightedWoodlandRecipe.Name)
            return unreadableLines == 0 && BlightedWoodlandRecipe.Accept(pool, definition);
        if (definition.Name == KhalniHeartExpeditionRecipe.Name)
            return unreadableLines == 0 && KhalniHeartExpeditionRecipe.Accept(pool, definition);
        if (GenericBasicFetchLandRecipe.Knows(definition.Name))
            return unreadableLines == 0 && GenericBasicFetchLandRecipe.Accept(pool, definition);
        if (definition.Name == FabledPassageRecipe.Name)
            return unreadableLines == 0 && FabledPassageRecipe.Accept(pool, definition);
        if (definition.Name == EscapeTunnelRecipe.Name)
            return unreadableLines == 0 && EscapeTunnelRecipe.Accept(pool, definition);
        if (MirageFetchLandRecipe.Knows(definition.Name))
            return unreadableLines == 0 && MirageFetchLandRecipe.Accept(pool, definition);
        if (LifePaymentFetchLandRecipe.Knows(definition.Name))
            return unreadableLines == 0 && LifePaymentFetchLandRecipe.Accept(pool, definition);
        if (LandCountDualRecipe.Knows(definition.Name))
            return LandCountDualRecipe.Accept(pool, definition);
        if (BattleLandRecipe.Knows(definition.Name))
            return BattleLandRecipe.Accept(pool, definition);
        if (TurbulentLandRecipe.Knows(definition.Name))
            return TurbulentLandRecipe.Accept(pool, definition);
        if (PlaneswalkerDualLandRecipe.Knows(definition.Name))
            return PlaneswalkerDualLandRecipe.Accept(pool, definition);
        if (DuskmournLifeLandRecipe.Knows(definition.Name))
            return DuskmournLifeLandRecipe.Accept(pool, definition);
        if (CheckLandRecipe.Knows(definition.Name))
            return CheckLandRecipe.Accept(pool, definition);
        if (TaintedLandRecipe.Knows(definition.Name))
            return TaintedLandRecipe.Accept(pool, definition);
        if (VergeLandRecipe.Knows(definition.Name))
            return VergeLandRecipe.Accept(pool, definition);
        if (HybridFilterLandRecipe.Knows(definition.Name))
            return HybridFilterLandRecipe.Accept(pool, definition);
        if (DepletionLandRecipe.Knows(definition.Name))
            return DepletionLandRecipe.Accept(pool, definition);
        if (VividLandRecipe.Knows(definition.Name))
            return VividLandRecipe.Accept(pool, definition);
        if (MiningAndChargeLandRecipe.Knows(definition.Name))
            return MiningAndChargeLandRecipe.Accept(pool, definition);
        if (IceAgeDepletionLandRecipe.Knows(definition.Name))
            return IceAgeDepletionLandRecipe.Accept(pool, definition);
        if (TempestSkipUntapLandRecipe.Knows(definition.Name))
            return TempestSkipUntapLandRecipe.Accept(pool, definition);
        if (SwampCountManaRecipe.Knows(definition.Name))
            return SwampCountManaRecipe.Accept(pool, definition);
        if (CampusLandRecipe.Knows(definition.Name))
            return CampusLandRecipe.Accept(pool, definition);
        if (ActivatedSurveilLandRecipe.Knows(definition.Name))
            return ActivatedSurveilLandRecipe.Accept(pool, definition);
        if (PaidLootLandRecipe.Knows(definition.Name))
            return PaidLootLandRecipe.Accept(pool, definition);
        if (definition.Name == TerrainGeneratorRecipe.Name)
            return unreadableLines == 0 && TerrainGeneratorRecipe.Accept(pool, definition);
        if (CreatureCounterLandRecipe.Knows(definition.Name))
            return CreatureCounterLandRecipe.Accept(pool, definition);
        if (IndestructibleArtifactLandRecipe.Knows(definition.Name))
            return IndestructibleArtifactLandRecipe.Accept(pool, definition);
        if (SurveilLandRecipe.Knows(definition.Name))
            return SurveilLandRecipe.Accept(pool, definition);
        if (TapDrawDiscardRecipe.Knows(definition.Name))
            return TapDrawDiscardRecipe.Accept(pool, definition);
        if (ManaTapLootRecipe.Knows(definition.Name))
            return unreadableLines == 0 && ManaTapLootRecipe.Accept(pool, definition);
        if (TargetTapDrawDiscardRecipe.Knows(definition.Name))
            return TargetTapDrawDiscardRecipe.Accept(pool, definition);
        if (PaidTapDrawRecipe.Knows(definition.Name))
            return PaidTapDrawRecipe.Accept(pool, definition);

        // The basic-land reader derives mana from types and returns before examining text.
        // An empty unread list on that path therefore cannot cover an extra printed ability.
        if (definition.HasType(MagicCardTypes.Land)
            && definition.Types.Contains("Basic", StringComparer.OrdinalIgnoreCase))
            return AcceptBasicLand(pool, definition);

        if ((definition.HasType(MagicCardTypes.Land)
            || definition.Types.Contains("Legendary", StringComparer.OrdinalIgnoreCase))
            && MentionsAdditiveLandRule(definition))
            return AcceptAdditiveLand(pool, definition);

        if (MentionsOpponentCountLand(definition))
            return AcceptOpponentCountLand(pool, definition);

        if (PrintedCannotBlockCreatures.Knows(definition.Name))
            return AcceptPrintedCannotBlockCreature(pool, definition);

        if (SingleBlockerCreatures.ContainsKey(definition.Name))
            return AcceptSingleBlockerCreature(pool, definition);

        if (PrintedUnblockableCreatures.Knows(definition.Name))
            return AcceptUnblockableCreature(pool, definition);

        if (PrintedFlyingOnlyBlockers.Knows(definition.Name))
            return AcceptFlyingOnlyBlocker(pool, definition);

        if (OpponentLandManaSources.Knows(definition.Name))
            return AcceptOpponentLandManaSource(pool, definition);

        if (definition.Name == "Reflecting Pool")
            return AcceptReflectingPool(pool, definition);

        if (PainManaLands.Knows(definition.Name))
            return AcceptPainland(pool, definition);

        if (definition.Name == "Ancient Tomb")
            return AcceptAncientTomb(pool, definition);

        if (PrismaticPainlands.Knows(definition.Name))
            return AcceptPrismaticPainland(pool, definition);

        if (definition.Name == "City of Brass")
            return AcceptCityOfBrass(pool, definition);

        if (definition.Name == "Icy Manipulator")
            return AcceptIcyManipulator(pool, definition);

        if (definition.Name == "Black Market")
            return AcceptBlackMarket(pool, definition);

        if (definition.Name == "Spellbook")
            return AcceptSpellbook(pool, definition);

        if (NextUpkeepCantripRecipe.Knows(definition.Name))
            return AcceptNextUpkeepCantrip(pool, definition);

        if (definition.Name == "Rishadan Port")
            return AcceptRishadanPort(pool, definition);

        if (definition.Name == "Rishadan Dockhand")
            return AcceptRishadanDockhand(pool, definition);

        if (EntryGraveyardReturnRecipe.Knows(definition.Name))
            return AcceptEntryGraveyardReturn(pool, definition);

        if (EntryDestructionRecipe.Knows(definition.Name))
            return AcceptEntryDestruction(pool, definition);

        if (EntryBounceRecipe.Knows(definition.Name))
            return AcceptEntryBounce(pool, definition);

        if (RoyalEntryRecipe.Knows(definition.Name)) return AcceptRoyalEntry(pool, definition);

        if (OptionalCreatureTapRecipe.Knows(definition.Name))
            return unreadableLines == 0 && OptionalCreatureTapRecipe.Accept(pool, definition);

        if (FixedEntryManaRecipe.Knows(definition.Name))
            return unreadableLines == 0 && AcceptFixedEntryMana(pool, definition);
        if (EachOpponentDiscardEntryRecipe.Knows(definition.Name))
            return unreadableLines == 0 && AcceptEachOpponentDiscard(pool, definition);
        if (DefenderIslandAttackRecipe.Knows(definition.Name))
            return unreadableLines == 0 && AcceptDefenderIslandAttack(pool, definition);

        if (BestowRecipe.Knows(definition))
            return unreadableLines == 0 && BestowRecipe.Accept(pool, definition);

        if (AttackAloneCreatureRecipe.Knows(definition.Name, definition.SetCode, definition.CollectorNumber))
            return unreadableLines == 0 && AcceptAttackAloneCreature(pool, definition);

        if (FixedEntryLifeGainRecipe.Knows(definition.Name))
            return AcceptFixedEntryLifeGain(pool, definition);

        if (EntryScryRecipe.Knows(definition.Name))
            return AcceptEntryScry(pool, definition);
        if (AttackSelfPumpRecipe.Knows(definition.Name))
            return AcceptAttackSelfPump(pool, definition);
        if (EntryBounceManaLandRecipe.Knows(definition.Name))
            return EntryBounceManaLandRecipe.Accept(pool, definition);
        if (EntryPaymentLandRecipe.Knows(definition.Name))
            return EntryPaymentLandRecipe.Accept(pool, definition);
        if (UrzaTronRecipe.Knows(definition.Name))
            return UrzaTronRecipe.Accept(pool, definition);
        if (definition.Name == TempleOfTheFalseGodRecipe.Name)
            return TempleOfTheFalseGodRecipe.Accept(pool, definition);
        if (LocusLandRecipe.Knows(definition.Name))
            return LocusLandRecipe.Accept(pool, definition);
        if (definition.Name == PlanarNexusRecipe.Name)
            return PlanarNexusRecipe.Accept(pool, definition);
        if (UnblockableLandRecipe.Knows(definition.Name))
            return UnblockableLandRecipe.Accept(pool, definition);
        if (EntryScryManaLandRecipe.Knows(definition.Name))
            return EntryScryManaLandRecipe.Accept(pool, definition);

        if (FixedEntryTokenRecipe.Knows(definition.Name))
            return AcceptFixedEntryToken(pool, definition);

        if (InvestigateRecipe.Knows(definition.Name))
            return AcceptInvestigate(pool, definition);

        if (EntryLibrarySearchRecipe.Knows(definition.Name, definition.SetCode))
            return AcceptEntryLibrarySearch(pool, definition);

        if (HandTutorSpellRecipe.Knows(definition.Name))
            return AcceptHandTutorSpell(pool, definition);
        if (PrivateTopTutorRecipe.Matches(definition))
            return PrivateTopTutorRecipe.Accept(pool, definition);
        if (TopTutorSpellRecipe.Knows(definition.Name))
            return AcceptTopTutorSpell(pool, definition);
        if (LifeLossTopTutorRecipe.Knows(definition.Name))
            return AcceptLifeLossTopTutor(pool, definition);
        if (LongTermPlansRecipe.Knows(definition.Name))
            return AcceptLongTermPlans(pool, definition);
        if (ForesightRecipe.Knows(definition.Name))
            return AcceptForesight(pool, definition);
        if (ManipulateFateRecipe.Knows(definition.Name))
            return AcceptManipulateFate(pool, definition);
        // LibrarySearchDestinationRecipe owns the exact Entomb printings and is accepted further down; any other
        // row named Entomb is refused rather than falling back to a generic library search.
        if (EntombRecipe.Knows(definition.Name) && !LibrarySearchDestinationRecipe.IsEntomb(definition))
            return false;
        if (PathToExileRecipe.Knows(definition.Name))
            return AcceptPathToExile(pool, definition);

        if (LandSearchSpellRecipe.Knows(definition.Name))
            return AcceptLandSearchSpell(pool, definition);

        if (LandSearchActivationRecipe.Knows(definition.Name))
            return AcceptLandSearchActivation(pool, definition);

        var isSpell = (definition.HasType(MagicCardTypes.Instant) || definition.HasType(MagicCardTypes.Sorcery))
            && !definition.Types.Any(type => PermanentTypes.Contains(type, StringComparer.OrdinalIgnoreCase));
        if (!isSpell && MentionsNoHandLimitManaPermanent(definition))
            return AcceptNoHandLimitManaPermanent(pool, definition);
        if (!isSpell && unreadableLines == 0 && GenericAura.Of(definition) is { } genericAura
            && AcceptGenericAura(pool, definition, genericAura))
            return true;
        if (!isSpell && AuraAttachment.ReadPacification(definition) is not null)
            return AcceptPacificationAura(pool, definition);
        if (!isSpell && AuraAttachment.ReadVigilance(definition) is not null)
            return AcceptVigilanceAura(pool, definition);
        if (!isSpell && AuraAttachment.ReadHaste(definition) is not null)
            return AcceptHasteAura(pool, definition);
        if (!isSpell && AuraAttachment.ReadReach(definition) is not null)
            return AcceptReachAura(pool, definition);
        if (!isSpell && AuraAttachment.ReadKeywordGrant(definition) is { Keywords: [MagicKeywords.FirstStrike or MagicKeywords.DoubleStrike or MagicKeywords.Lifelink]
                or [MagicKeywords.Trample, MagicKeywords.Lifelink] })
            return AcceptCombatKeywordAura(pool, definition) || AcceptKeywordGrantAura(pool, definition);
        if (!isSpell && AuraAttachment.ReadKeywordGrant(definition) is not null)
            return AcceptKeywordGrantAura(pool, definition);
        if (!isSpell)
            return (unreadableLines == 0 && !IsStaticOnlyAura(pool, definition)) || AcceptCastSacrificePermanent(pool, definition, unreadableLines) || AcceptFixedAttackTax(pool, definition)
                || AcceptSharedCreatureTypeBonus(pool, definition) || AcceptFlyingAura(pool, definition)
                || AcceptEquipment(pool, definition) || AcceptPlainStatAura(pool, definition)
                || AcceptAttackOnlyAura(pool, definition) || AcceptUnblockableAura(pool, definition)
                || AcceptControllerRestrictionAura(pool, definition);

        // Independently check these two complete forms, including their executable payload.
        // Other spell families retain their existing reader policy; this bounded correction
        // does not certify their semantics or waive the separate whole-admission review.
        var text = definition.OracleText.Trim();
        if (text.StartsWith("Choose a creature type. Draw", StringComparison.OrdinalIgnoreCase)
            || text.StartsWith("Draw cards equal to the number of instant and sorcery", StringComparison.OrdinalIgnoreCase))
            return AcceptWholeDrawSpell(pool, definition);
        return true;
    }

    /// <summary>
    /// An Aura whose whole text is static fields (no keyword, no registered ability): nothing but the exact Aura checks may admit
    /// it. A line the readers consumed (zero unread lines) does not say that the registered program does what the field says.
    /// </summary>
    private static bool IsStaticOnlyAura(MagicCardPool pool, CardDefinition definition) =>
        definition.Types.SequenceEqual(new[] { MagicCardTypes.Enchantment, "Aura" }, StringComparer.OrdinalIgnoreCase)
        && !string.IsNullOrEmpty(definition.PrintedManaCost) // a back face has no cost of its own and is read with its front
        && definition.Keywords.Count == 0 && definition.Abilities.Count == 0 && pool.GetAbilities(definition).Count == 0
        && definition.OracleText.Split('$').Select(field => field.Trim()).ToArray() is [var enchant, ..]
        && (enchant.StartsWith("Enchant creature", StringComparison.OrdinalIgnoreCase))
        && definition.OracleText.Contains("Enchanted creature ", StringComparison.Ordinal)
        // Goad and "must be blocked" compose extra effects the stat-bonus shape does not describe; they keep their reader-only admission.
        && GenericAura.Of(definition) is not { Goaded: true } and not { MustBeBlocked: true };

    private static bool AcceptWholeDrawSpell(MagicCardPool pool, CardDefinition definition)
    {
        if (!definition.Types.SequenceEqual(new[] { MagicCardTypes.Sorcery }, StringComparer.Ordinal)
            || definition.Keywords.Count != 0 || definition.Abilities.Count != 0
            || pool.GetAbilities(definition).Count != 0 || pool.TargetsEntryOf(definition.Id).Count != 0
            || pool.SpellEntryOf(definition.Id) is not ActivatedAbility spell
            || spell.Id != definition.Id + ":spell" || spell.Targets.Count != 0
            || spell.Activation.Count != 0 || spell.IsManaAbility || !spell.CanActivateOnSelf
            || spell.Effects.Count != 1)
            return false;

        // These expectations are independent of the producer's success flag and effect descriptions.
        // Match every printed clause, the live program's concrete effect/value, and its actual price.
        if (TextEquals(definition, ChosenTypeDraw) && spell.Effects[0] is ChooseCreatureTypeDrawEffect)
            return definition.PrintedManaCost == "{3}{U}"
                && PriceMatches(pool, definition, spell, 3, new[] { MagicColors.Blue });

        if (TextEquals(definition, GraveyardDraw)
            && spell.Effects[0] is DrawCardsEffect { Value: CountInstantOrSorceryCardsInYourGraveyard, Who: null })
            return definition.PrintedManaCost == "{4}{U}{U}"
                && PriceMatches(pool, definition, spell, 4, new[] { MagicColors.Blue, MagicColors.Blue });

        return false;
    }

    private static bool TextEquals(CardDefinition definition, string expected) =>
        string.Equals(definition.OracleText.Trim(), expected, StringComparison.OrdinalIgnoreCase)
        && string.Equals(definition.RulesText.Trim(), expected, StringComparison.OrdinalIgnoreCase);

    private static bool AcceptAlphaAnthem(MagicCardPool pool, CardDefinition definition) =>
        AlphaAnthemRecipe.VerifiedPrice(definition) is { } price
        && pool.GetAbilities(definition).Count == 0 && pool.TargetsEntryOf(definition.Id).Count == 0
        && pool.GetTargetSpecs(definition).Count == 0
        && pool.SpellEntryOf(definition.Id) is ActivatedAbility spell
        && spell.Id == definition.Id + ":spell" && spell.Text == definition.OracleText
        && spell.Targets.Count == 0 && spell.Activation.Count == 0 && !spell.IsManaAbility && spell.CanActivateOnSelf
        && AlphaAnthemRecipe.MatchesEffect(definition, spell.Effects)
        && AlphaAnthemRecipe.MatchesEffect(definition, MagicCardPool.StaticEffectsOf(definition))
        && PriceMatches(pool, definition, spell, price.Value, price.Colors);

    internal static bool AcceptAlphaSubtypeLandwalk(MagicCardPool pool, CardDefinition definition) =>
        AlphaSubtypeLandwalkRecipe.VerifiedPrice(definition) is { } price
        && pool.GetAbilities(definition).Count == 0 && pool.TargetsEntryOf(definition.Id).Count == 0
        && pool.GetTargetSpecs(definition).Count == 0
        && pool.SpellEntryOf(definition.Id) is ActivatedAbility spell
        && spell.Id == definition.Id + ":spell" && spell.Text == definition.OracleText
        && spell.Targets.Count == 0 && spell.Activation.Count == 0 && !spell.IsManaAbility && spell.CanActivateOnSelf
        && AlphaSubtypeLandwalkRecipe.MatchesEffect(definition, spell.Effects)
        && AlphaSubtypeLandwalkRecipe.MatchesEffect(definition, MagicCardPool.StaticEffectsOf(definition))
        && PriceMatches(pool, definition, spell, price.Value, price.Colors);

    private static bool AcceptDoomsday(MagicCardPool pool, CardDefinition definition) =>
        pool.GetAbilities(definition).Count == 0 && pool.GetTargetSpecs(definition).Count == 0
        && pool.SpellEntryOf(definition.Id) is ActivatedAbility spell
        && spell.Id == definition.Id + ":spell" && spell.Text == definition.OracleText
        && spell.Targets.Count == 0 && spell.Activation.Count == 0 && !spell.IsManaAbility && spell.CanActivateOnSelf
        && spell.Effects is [DoomsdayEffect]
        && PriceMatches(pool, definition, spell, 0, [MagicColors.Black, MagicColors.Black, MagicColors.Black]);

    private static bool AcceptControllerAnthem(MagicCardPool pool, CardDefinition definition) =>
        ControllerAnthemRecipe.VerifiedPrice(definition) is { } price
        && pool.GetAbilities(definition).Count == 0 && pool.TargetsEntryOf(definition.Id).Count == 0
        && pool.GetTargetSpecs(definition).Count == 0
        && pool.SpellEntryOf(definition.Id) is ActivatedAbility spell
        && spell.Id == definition.Id + ":spell" && spell.Text == definition.OracleText
        && spell.Targets.Count == 0 && spell.Activation.Count == 0 && !spell.IsManaAbility && spell.CanActivateOnSelf
        && ControllerAnthemRecipe.MatchesEffect(definition, spell.Effects)
        && ControllerAnthemRecipe.MatchesEffect(definition, MagicCardPool.StaticEffectsOf(definition))
        && PriceMatches(pool, definition, spell, price.Value, price.Colors);

    private static bool AcceptSharedCreatureTypeBonus(MagicCardPool pool, CardDefinition definition)
    {
        // This complete static rule is not understood by the per-line ability reader.
        // Check its printed contract independently, then both concrete execution paths:
        // the registered cast program and the live board-stat consumer's static effect.
        if (!definition.Types.SequenceEqual(new[] { MagicCardTypes.Artifact }, StringComparer.Ordinal)
            || (!TextEquals(definition, SharedCreatureTypeRule)
                && !TextEquals(definition, SharedCreatureTypeRule + SharedCreatureTypeReminder))
            || definition.PrintedManaCost != "{5}" || definition.ManaValue != 5
            || definition.Keywords.Count != 0 || definition.Abilities.Count != 0
            || pool.GetAbilities(definition).Count != 0 || pool.GetTargetSpecs(definition).Count != 0
            || pool.SpellEntryOf(definition.Id) is not ActivatedAbility spell
            || spell.Id != definition.Id + ":spell" || spell.Targets.Count != 0
            || spell.Activation.Count != 0 || spell.IsManaAbility || !spell.CanActivateOnSelf
            || spell.Effects is not [SharedCreatureTypeStatBonus { PerPartner: 1 }]
            || MagicCardPool.StaticEffectsOf(definition) is not [SharedCreatureTypeStatBonus { PerPartner: 1 }])
            return false;

        return PriceMatches(pool, definition, spell, 5, Array.Empty<MagicColors>());
    }

    private static bool AcceptFixedAttackTax(MagicCardPool pool, CardDefinition definition) =>
        definition.HasType(MagicCardTypes.Enchantment) && WholeFixedAttackTaxText(definition)
        && definition.Keywords.Count == 0 && definition.Abilities.Count == 0
        && pool.GetAbilities(definition).Count == 0 && pool.SpellEntryOf(definition.Id) is null
        && pool.TargetsEntryOf(definition.Id).Count == 0;

    private static bool WholeFixedAttackTaxText(CardDefinition definition)
    {
        var text = definition.OracleText.Trim();
        if (!TextEquals(definition, text)) return false;
        var sentence = text.EndsWith(".", StringComparison.Ordinal) ? text[..^1] : text;
        if (!sentence.StartsWith(FixedAttackTaxPrefix, StringComparison.OrdinalIgnoreCase)
            || !sentence.EndsWith(FixedAttackTaxSuffix, StringComparison.OrdinalIgnoreCase)
            || sentence.Length <= FixedAttackTaxPrefix.Length + FixedAttackTaxSuffix.Length)
            return false;
        var digits = sentence.AsSpan(FixedAttackTaxPrefix.Length,
            sentence.Length - FixedAttackTaxPrefix.Length - FixedAttackTaxSuffix.Length);
        // The runtime uses a nonnegative Int32 fixed amount; do not certify overflow or fragments.
        return int.TryParse(digits, System.Globalization.NumberStyles.None,
            System.Globalization.CultureInfo.InvariantCulture, out _);
    }

    private static bool AcceptMinimumPowerBlocker(MagicCardPool pool, CardDefinition definition) =>
        MinimumPowerBlockerRecipe.VerifiedPrice(definition) is { } price
        && pool.GetAbilities(definition).Count == 0 && pool.AbilitiesEntryOf(definition.Id).Count == 0
        && pool.GetTargetSpecs(definition).Count == 0 && pool.TargetsEntryOf(definition.Id).Count == 0
        && pool.SpellEntryOf(definition.Id) is ActivatedAbility spell
        && spell.Id == definition.Id + ":spell" && spell.Text == definition.OracleText
        && !spell.IsManaAbility && spell.CanActivateOnSelf && spell.Activation.Count == 0 && spell.Targets.Count == 0
        && spell.Effects is [MinimumPowerBlockerRestriction]
        && MagicCardPool.StaticEffectsOf(definition) is [MinimumPowerBlockerRestriction]
        && PriceMatches(pool, definition, spell, price.Value, price.Colors);

    private static bool PriceMatches(MagicCardPool pool, CardDefinition definition, ActivatedAbility spell,
        int generic, IReadOnlyList<MagicColors> colors)
    {
        if (spell.Costs is not [MagicManaCost price] || price.Cost.Value != generic
            || !price.Cost.Colors.SequenceEqual(colors))
            return false;
        var livePrice = pool.GetManaCost(definition);
        if (livePrice.Value != generic || !livePrice.Colors.SequenceEqual(colors)) return false;
        var extraCosts = pool.CostsEntryOf(definition.Id);
        // XmageCardText.CostsOf retains its legacy definition-cost representation.
        // The actual spell payment above must still match the full printed price.
        return extraCosts is [MagicManaCost extra]
            && extra.Cost.Value == Math.Max(0, generic - colors.Count)
            && extra.Cost.Colors.SequenceEqual(colors);
    }

    private static bool AcceptBasicLand(MagicCardPool pool, CardDefinition definition)
    {
        var basicTypes = new[] {
            (Name: "Plains", Symbol: "W", Color: MagicColors.White),
            (Name: "Island", Symbol: "U", Color: MagicColors.Blue),
            (Name: "Swamp", Symbol: "B", Color: MagicColors.Black),
            (Name: "Mountain", Symbol: "R", Color: MagicColors.Red),
            (Name: "Forest", Symbol: "G", Color: MagicColors.Green) };
        var matches = basicTypes.Where(t => definition.Types.Contains(t.Name, StringComparer.OrdinalIgnoreCase)).ToArray();
        if (matches.Length > 1) return false;
        var symbol = matches.Length == 0 ? "C" : matches[0].Symbol;
        var color = matches.Length == 0 ? MagicColors.Colorless : matches[0].Color;
        // Subtype-less basics have no inferred mana: require their complete printed ability.
        var oracleCovered = matches.Length == 0 ? ExplicitManaText(definition.OracleText, symbol)
            : IntrinsicText(definition.OracleText, symbol);
        var rulesCovered = matches.Length == 0 ? ExplicitManaText(definition.RulesText, symbol)
            : IntrinsicText(definition.RulesText, symbol);
        if (!oracleCovered || !rulesCovered
            || definition.Keywords.Count != 0 || definition.Abilities.Count != 0
            || pool.SpellEntryOf(definition.Id) is not null || pool.TargetsEntryOf(definition.Id).Count != 0
            || pool.CostsEntryOf(definition.Id).Count != 0)
            return false;

        return pool.GetAbilities(definition) is [ActivatedAbility ability]
            && ability.IsManaAbility && ability.CanActivateOnSelf && ability.Activation.Count == 0
            && ability.Targets.Count == 0 && ability.Costs is [TapCost]
            && ability.Effects is [AddManaEffect mana]
            && mana.Amount == 1 && mana.Color == color;
    }

    private static bool ExplicitManaText(string text, string symbol) =>
        string.Equals(text.Trim(), "{T}: Add {" + symbol + "}.", StringComparison.OrdinalIgnoreCase)
        || string.Equals(text.Trim(), "({T}: Add {" + symbol + "}.)", StringComparison.OrdinalIgnoreCase)
        || string.Equals(text.Trim(), "{tap}: Add {" + symbol + "}.", StringComparison.OrdinalIgnoreCase)
        || string.Equals(text.Trim(), "({tap}: Add {" + symbol + "}.)", StringComparison.OrdinalIgnoreCase);

    private static bool IntrinsicText(string text, string symbol)
    {
        var trimmed = text.Trim();
        return trimmed.Length == 0 || string.Equals(trimmed, symbol, StringComparison.OrdinalIgnoreCase)
            || ExplicitManaText(trimmed, symbol);
    }
}
