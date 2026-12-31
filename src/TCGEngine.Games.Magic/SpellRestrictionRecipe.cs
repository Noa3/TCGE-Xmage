// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>Complete fixed-cost spell programs with exact target, damage or restriction clauses.</summary>
internal static class SpellRestrictionRecipe
{
    internal const string TacticalAdvantage = "Tactical Advantage";
    private const string FeedTheSwarm = "Feed the Swarm";
    private const string CastDown = "Cast Down";
    private const string Smother = "Smother";
    private const string Vendetta = "Vendetta";
    private const string Bedevil = "Bedevil";
    private const string Fracture = "Fracture";
    private const string Bramblecrush = "Bramblecrush";
    private const string VictimOfNight = "Victim of Night";
    private const string Reprisal = "Reprisal";
    private const string CutDown = "Cut Down";
    private const string RepelCalamity = "Repel Calamity";
    private const string StandUpForYourself = "Stand Up for Yourself";
    private const string Eliminate = "Eliminate";
    private const string UltimatePrice = "Ultimate Price";
    private const string VanishingVerse = "Vanishing Verse";
    private const string Saltblast = "Saltblast";
    private const string ClearAPath = "Clear a Path";
    private const string TripWire = "Trip Wire";
    private const string Crush = "Crush";
    private const string MakeYourMove = "Make Your Move";
    private const string WalkThePlank = "Walk the Plank";
    private const string BringToTrial = "Bring to Trial";
    private const string GhastlyDemise = "Ghastly Demise";
    private const string PuncturingLight = "Puncturing Light";
    private const string Crumble = "Crumble";
    private const string Chastise = "Chastise";
    private const string SeverSoul = "Sever Soul";
    private const string Exile = "Exile";
    private const string BileBlight = "Bile Blight";
    private const string EchoingDecay = "Echoing Decay";
    private const string EchoingCourage = "Echoing Courage";
    private const string Defenestrate = "Defenestrate";
    private const string EpicDownfall = "Epic Downfall";
    private const string PillarOfLight = "Pillar of Light";
    private const string ShootDown = "Shoot Down";
    private const string UrgentExorcism = "Urgent Exorcism";
    private const string AerialAssault = "Aerial Assault";
    private const string HerosDemise = "Hero's Demise";
    private const string Asphyxiate = "Asphyxiate";
    private const string ChillToTheBone = "Chill to the Bone";
    private const string CausticRain = "Caustic Rain";
    private const string Wallop = "Wallop";
    private const string DisdainfulStroke = "Disdainful Stroke";
    private const string SpellSnare = "Spell Snare";
    private const string Thoughtbind = "Thoughtbind";
    private const string MinorMisstep = "Minor Misstep";
    private const string SternScolding = "Stern Scolding";
    private const string Dissolve = "Dissolve";
    private const string MemoryDrain = "Memory Drain";
    private const string NoEscape = "No Escape";
    internal const string MemoryLapse = "Memory Lapse";
    internal const string Remand = "Remand";
    private const string Rewind = "Rewind";
    private const string Unwind = "Unwind";
    private const string Shatterstorm = "Shatterstorm";
    private const string WindsOfRath = "Winds of Rath";
    private const string PlagueWind = "Plague Wind";
    private const string Perish = "Perish";
    private const string RetributionOfTheMeek = "Retribution of the Meek";
    private const string FightToTheDeath = "Fight to the Death";
    private const string BlindingLight = "Blinding Light";
    private const string Deluge = "Deluge";
    private const string MetalFatigue = "Metal Fatigue";
    private const string DramaticReversal = "Dramatic Reversal";
    private const string Sleep = "Sleep";
    private const string MaelstromPulse = "Maelstrom Pulse";
    private const string Condemn = "Condemn";
    private const string Duress = "Duress";
    private const string Coercion = "Coercion";
    private const string Thoughtseize = "Thoughtseize";
    private const string InquisitionOfKozilek = "Inquisition of Kozilek";
    private const string Distress = "Distress";
    private const string Despise = "Despise";
    private const string FellTheMighty = "Fell the Mighty";
    private const string ActOfTreason = "Act of Treason";
    private const string Evacuation = "Evacuation";
    private const string Fumigate = "Fumigate";
    private const string Windfall = "Windfall";
    private const string SecretRendezvous = "Secret Rendezvous";
    private const string VolcanicFallout = "Volcanic Fallout";
    private const string SnakeskinVeil = "Snakeskin Veil";
    private const string Timetwister = "Timetwister";
    private const string DiabolicEdict = "Diabolic Edict";
    private const string Reanimate = "Reanimate";
    private const string BeaconOfUnrest = "Beacon of Unrest";
    private const string LivingDeath = "Living Death";
    private const string ImpeccableTiming = "Impeccable Timing";
    private const string Whipflare = "Whipflare";
    private const string VaporSnag = "Vapor Snag";
    private const string VinesOfTheRecluse = "Vines of the Recluse";
    private const string TolarianWinds = "Tolarian Winds";
    private const string BlessedReversal = "Blessed Reversal";
    private const string CemeteryRecruitment = "Cemetery Recruitment";
    private const string WaveOfReckoning = "Wave of Reckoning";
    private const string RiseOfTheDarkRealms = "Rise of the Dark Realms";
    private const string ReturnToTheLightRealms = "Return to the Light Realms";
    private const string BeaconOfDestruction = "Beacon of Destruction";
    private const string BeaconOfImmortality = "Beacon of Immortality";
    private const string HymnOfRebirth = "Hymn of Rebirth";
    private const string AshenPowder = "Ashen Powder";
    private const string Restore = "Restore";
    private const string InnocentBlood = "Innocent Blood";
    private const string BarterInBlood = "Barter in Blood";
    private const string CruelEdict = "Cruel Edict";
    private const string WindsOfChange = "Winds of Change";
    private const string Reminisce = "Reminisce";
    private const string TakeUpTheShield = "Take Up the Shield";
    private const string RunAmok = "Run Amok";
    private const string SarkhansRage = "Sarkhan's Rage";
    private const string Squall = "Squall";
    private const string Sunlance = "Sunlance";
    private const string CripplingChill = "Crippling Chill";
    private const string EarlyHarvest = "Early Harvest";
    private const string SuddenImpact = "Sudden Impact";
    private const string PriceOfProgress = "Price of Progress";
    private const string HurkylsRecall = "Hurkyl's Recall";
    private const string WheelOfFortune = "Wheel of Fortune";
    private const string DarkDeal = "Dark Deal";
    private const string RighteousFury = "Righteous Fury";
    private const string DeadlyTempest = "Deadly Tempest";
    private const string Aetherize = "Aetherize";
    private const string WhelmingWave = "Whelming Wave";
    private const string Upheaval = "Upheaval";
    private const string Threaten = "Threaten";
    private const string RayOfCommand = "Ray of Command";
    private const string CaughtRedHanded = "Caught Red-Handed";
    private const string AnOffer = "An Offer You Can't Refuse";
    private const string SwanSong = "Swan Song";
    private const string PsychicBarrier = "Psychic Barrier";
    private const string Dissipate = "Dissipate";
    private const string DenyExistence = "Deny Existence";
    private const string DenyTheDivine = "Deny the Divine";
    private const string Liquify = "Liquify";
    private const string SummonersBane = "Summoner's Bane";
    private const string PreciseRedaction = "Precise Redaction";
    private const string Miscast = "Miscast";
    private const string ScatterRay = "Scatter Ray";
    private const string SpectralInterference = "Spectral Interference";

    internal sealed record RestrictedCounterTax(int Amount, string FirstType, string SecondType)
    {
        internal UnlessPaymentEffect Effect { get; } = new(new UnlessPaymentCondition(PaymentPayer.TargetController,
            new StaticValue(Amount)), new CounterTargetSpellEffect());

        internal bool Accepts(IReadOnlyList<string>? types) => types is not null && (types.Contains(FirstType, StringComparer.OrdinalIgnoreCase)
            || types.Contains(SecondType, StringComparer.OrdinalIgnoreCase));
    }

    private static readonly RestrictedCounterTax InstantOrSorceryTax = new(3, MagicCardTypes.Instant, MagicCardTypes.Sorcery);
    private static readonly RestrictedCounterTax ArtifactOrCreatureTax = new(4, MagicCardTypes.Artifact, MagicCardTypes.Creature);

    internal static RestrictedCounterTax? RestrictedCounterTaxOf(ICardAbility? ability) => ability?.Effects is [var effect]
        ? ReferenceEquals(effect, InstantOrSorceryTax.Effect) ? InstantOrSorceryTax
        : ReferenceEquals(effect, ArtifactOrCreatureTax.Effect) ? ArtifactOrCreatureTax : null
        : null;
    private const string Cryoclasm = "Cryoclasm";
    private const string ChokingSands = "Choking Sands";
    private const string WordOfBlasting = "Word of Blasting";
    private const string ExtinguishTheLight = "Extinguish the Light";
    private const string Incinerate = "Incinerate";
    private const string DarkDabbling = "Dark Dabbling";
    private const string DarkDabblingSpellId = "dark-dabbling|magic-origins:spell";
    private enum CounterProtection { Always, None, SpellMastery }

    private sealed record Program(string PrintedMana, MagicMana.ManaCost Price, string Type,
        IReadOnlyList<ITargetSpec> Targets, IReadOnlyList<IEffect> Effects,
        IReadOnlyDictionary<(string Set, string Number), string> Printings)
    {
        internal CounterProtection Protection { get; init; } = CounterProtection.Always;
    }

    private const string Modern = "This spell can't be countered.";
    private const string DestroyArtifactsCreaturesAndLands = "Destroy all artifacts, creatures, and lands. They can't be regenerated.";
    private static readonly FilteredPermanentSweepEffect NoRegenerationSweep =
        new(PermanentSweepRestriction.ArtifactOrCreatureOrLand, noRegeneration: true);
    private static readonly CountInstantOrSorceryCardsInYourGraveyard SpellCards = new();
    private static readonly CountBattlefieldLands ControlledSwamps = new(MagicBasicLands.Swamp);
    private static readonly SwampDamageLifeEffect GainSwampCount = new(gainDamageDealt: false);
    private static readonly SwampDamageLifeEffect GainDealtDamage = new(gainDamageDealt: true);
    private const string CorruptLegacy = "Corrupt deals damage equal to the number of Swamps you control to any target. You gain life equal to the damage dealt this way.";
    private const string CorruptModern = "Corrupt deals damage to any target equal to the number of Swamps you control. You gain life equal to the damage dealt this way.";
    private const string SwanSongCounter = "Counter target enchantment, instant, or sorcery spell.";
    private static readonly TokenDefinitionSpec OfferTreasure = TokenDefinitionReader.Read("Create a Treasure token.")!;
    private static readonly TokenDefinitionSpec SwanSongBird = TokenDefinitionReader.Read("Create a 2/2 blue Bird creature token with flying.")!;
    private static readonly TokenDefinitionSpec SummonersBaneIllusion = TokenDefinitionReader.Read("Create a 2/2 blue Illusion creature token.")!;
    private static readonly StackTargetSpec NoncreatureSpell = new("target noncreature spell",
        (state, entry) => MagicRules.StackSpellTypes(state, entry) is { } types
            && !types.Contains(MagicCardTypes.Creature, StringComparer.OrdinalIgnoreCase));

    private static readonly TargetSpec NonlandPermanent = new("target nonland permanent", (state, id) =>
        state.Cards.TryGet(id) is { Zone.Kind: ZoneKind.Battlefield } && !MagicRules.HasCurrentType(state, id, MagicCardTypes.Land));
    private static readonly TargetSpec ArtifactOrLand = new("target artifact or land", (state, id) =>
        state.Cards.TryGet(id) is { Zone.Kind: ZoneKind.Battlefield }
        && (MagicRules.HasCurrentType(state, id, MagicCardTypes.Artifact) || MagicRules.HasCurrentType(state, id, MagicCardTypes.Land)));
    private static readonly TargetSpec CreatureOrEnchantment = new("target creature or enchantment", (state, id) =>
        state.Cards.TryGet(id)?.Zone == ZoneId.Battlefield
        && (MagicRules.HasCurrentType(state, id, MagicCardTypes.Creature) || MagicRules.HasCurrentType(state, id, MagicCardTypes.Enchantment)));
    private static readonly TargetSpec SmallNonland = new("target nonland permanent with mana value 3 or less", (state, id) =>
        state.Cards.TryGet(id) is { Zone.Kind: ZoneKind.Battlefield } card
        && !MagicRules.HasCurrentType(state, id, MagicCardTypes.Land) && MagicPermanentManaValue.Of(state, card) <= 3);
    private static readonly TargetSpec SmallCreatureOrWalker = new("target creature or planeswalker with mana value 3 or less", (state, id) =>
        IsCreatureOrPlaneswalker(state, id) && MagicPermanentManaValue.Of(state, state.Cards.Get(id)) <= 3);
    private static readonly TargetSpec CreatureOrWalker = new("target creature or planeswalker", IsCreatureOrPlaneswalker);
    private static readonly TargetSpec NonlegendaryCreature = new("target nonlegendary creature", (state, id) =>
        state.Cards.TryGet(id)?.Zone == ZoneId.Battlefield && MagicRules.HasCurrentType(state, id, MagicCardTypes.Creature)
        && !MagicRules.HasCurrentSupertype(state, id, "Legendary"));
    private static readonly TargetSpec LowManaCreature = new("target creature with mana value 3 or less", (state, id) =>
        state.Cards.TryGet(id) is { Zone.Kind: ZoneKind.Battlefield } card && MagicRules.HasCurrentType(state, id, MagicCardTypes.Creature)
        && MagicPermanentManaValue.Of(state, card) <= 3);
    private static readonly TargetSpec ArtifactCreatureOrWalker = new("target artifact, creature, or planeswalker", (state, id) =>
        state.Cards.TryGet(id)?.Zone == ZoneId.Battlefield && (MagicRules.HasCurrentType(state, id, MagicCardTypes.Artifact)
            || MagicRules.HasCurrentType(state, id, MagicCardTypes.Creature) || MagicRules.HasCurrentType(state, id, MagicCardTypes.Planeswalker)));
    private static readonly TargetSpec ArtifactEnchantmentOrWalker = new("target artifact, enchantment, or planeswalker", (state, id) =>
        state.Cards.TryGet(id)?.Zone == ZoneId.Battlefield && (MagicRules.HasCurrentType(state, id, MagicCardTypes.Artifact)
            || MagicRules.HasCurrentType(state, id, MagicCardTypes.Enchantment) || MagicRules.HasCurrentType(state, id, MagicCardTypes.Planeswalker)));
    private static readonly TargetSpec NoncreaturePermanent = new("target noncreature permanent", (state, id) =>
        state.Cards.TryGet(id)?.Zone == ZoneId.Battlefield && !MagicRules.HasCurrentType(state, id, MagicCardTypes.Creature));
    private static readonly TargetSpec NonVampireWerewolfZombie = new("target non-Vampire, non-Werewolf, non-Zombie creature", (state, id) =>
        state.Cards.TryGet(id)?.Zone == ZoneId.Battlefield && MagicRules.HasCurrentType(state, id, MagicCardTypes.Creature)
        && !MagicRules.CurrentSubtypeSymbols(state, id).Overlaps(["Vampire", "Werewolf", "Zombie"]));
    private static readonly TargetSpec PowerAtLeastFour = CreatureTarget("target creature with power 4 or greater",
        (state, card) => MagicRules.PowerOf(state, card) >= 4);
    private static readonly TargetSpec TotalStatsAtMostFive = CreatureTarget("target creature with total power and toughness 5 or less",
        (state, card) => (long)MagicRules.PowerOf(state, card) + MagicRules.ToughnessOf(state, card) <= 5);
    private static readonly TargetSpec EitherStatAtLeastFour = CreatureTarget("target creature with power or toughness 4 or greater",
        (state, card) => MagicRules.PowerOf(state, card) >= 4 || MagicRules.ToughnessOf(state, card) >= 4);
    private static readonly TargetSpec PowerAtLeastThree = CreatureTarget("target creature with power 3 or greater",
        (state, card) => MagicRules.PowerOf(state, card) >= 3);
    private static readonly TargetSpec MonocoloredCreature = CreatureTarget("target monocolored creature",
        (state, card) => IsMonocolored(state, card.Id));
    private static readonly TargetSpec MonocoloredPermanent = new("target monocolored permanent", (state, id) =>
        state.Cards.TryGet(id)?.Zone == ZoneId.Battlefield && IsMonocolored(state, id));
    private static readonly TargetSpec NonwhitePermanent = new("target nonwhite permanent", (state, id) =>
        state.Cards.TryGet(id)?.Zone == ZoneId.Battlefield && !MagicRules.HasCurrentColor(state, id, "white"));
    private static readonly TargetSpec CreatureWithDefender = CreatureTarget("target creature with defender",
        (state, card) => MagicRules.HasBlockingKeyword(state, card, MagicKeywords.Defender));
    private static readonly TargetSpec CreatureWithHorsemanship = CreatureTarget("target creature with horsemanship",
        (state, card) => MagicRules.HasBlockingKeyword(state, card, MagicKeywords.Horsemanship));
    private static readonly TargetSpec NoncreatureArtifact = new("target noncreature artifact", (state, id) =>
        state.Cards.TryGet(id)?.Zone == ZoneId.Battlefield && MagicRules.HasCurrentType(state, id, MagicCardTypes.Artifact)
        && !MagicRules.HasCurrentType(state, id, MagicCardTypes.Creature));
    private static readonly TargetSpec ArtifactEnchantmentOrLargeCreature = new("target artifact, enchantment, or creature with power 4 or greater",
        (state, id) => state.Cards.TryGet(id) is { Zone.Kind: ZoneKind.Battlefield } card
            && (MagicRules.HasCurrentType(state, id, MagicCardTypes.Artifact) || MagicRules.HasCurrentType(state, id, MagicCardTypes.Enchantment)
                || MagicRules.HasCurrentType(state, id, MagicCardTypes.Creature) && MagicRules.PowerOf(state, card) >= 4));
    private static readonly TargetSpec NonMerfolkCreature = CreatureTarget("target non-Merfolk creature",
        (state, card) => !MagicRules.HasCurrentSubtype(state, card.Id, "Merfolk"));
    private static readonly ConditionalEffect DestroyIfGraveyardMeetsToughness = new(
        new PredicateCondition("target toughness is at most the size of your graveyard", ctx =>
            ctx.TargetOrNull(0) is { } target && MagicRules.ToughnessOf(ctx.State, target)
                <= ctx.State.Zone(ZoneId.Of(ZoneKind.Graveyard, ctx.Controller)).Count), new DestroyEffect());
    private static readonly TargetSpec ColorlessCreature = new("target colorless creature", (state, id) =>
        state.Cards.TryGet(id) is { Zone.Kind: ZoneKind.Battlefield }
        && MagicRules.HasCurrentType(state, id, MagicCardTypes.Creature) && MagicRules.CurrentColorSymbols(state, id).Count == 0);
    private static readonly TargetSpec CreatureCardInOpponentsGraveyard = new("target creature card from an opponent's graveyard",
        (state, chooser, id) => state.Cards.TryGet(id) is { Zone.Kind: ZoneKind.Graveyard, IsToken: false } card
            && state.OpponentsOf(chooser).Any(opponent => opponent.Id == card.Owner)
            && state.Cards.GetDefinition(id).HasType(MagicCardTypes.Creature));
    private static readonly TargetSpec ArtifactOrCreatureCardInAnyGraveyard = new("target artifact or creature card from a graveyard",
        (state, _, id) => state.Cards.TryGet(id) is { Zone.Kind: ZoneKind.Graveyard, IsToken: false }
            && state.Cards.GetDefinition(id) is var definition
            && (definition.HasType(MagicCardTypes.Creature) || definition.HasType(MagicCardTypes.Artifact)));
    private static readonly TargetSpec LandCardInAnyGraveyard = new("target land card from a graveyard",
        (state, _, id) => state.Cards.TryGet(id) is { Zone.Kind: ZoneKind.Graveyard, IsToken: false }
            && state.Cards.GetDefinition(id).HasType(MagicCardTypes.Land));
    private static readonly TargetSpec AttackingOrBlockingCreature = CreatureTarget("target attacking or blocking creature",
        (state, card) => IsCurrentAttacker(state, card) || CurrentlyBlocking.IsMet(state, card, PlayerId.None));
    private static readonly TargetSpec CreatureCardInYourGraveyard = new("target creature card from your graveyard",
        (state, chooser, id) => state.Cards.TryGet(id) is { IsToken: false } card && card.Zone == ZoneId.Of(ZoneKind.Graveyard, chooser)
            && state.Cards.GetDefinition(id).HasType(MagicCardTypes.Creature));
    private static readonly TargetSpec OwnCreature = new("target creature you control", (state, chooser, id) =>
        state.Cards.TryGet(id) is { Zone.Kind: ZoneKind.Battlefield } card && card.Controller == chooser
        && MagicRules.HasCurrentType(state, id, MagicCardTypes.Creature));
    private static readonly TargetSpec NonwhiteCreature = new("target nonwhite creature", (state, id) =>
        state.Cards.TryGet(id) is { Zone.Kind: ZoneKind.Battlefield }
        && MagicRules.HasCurrentType(state, id, MagicCardTypes.Creature) && !MagicRules.HasCurrentColor(state, id, "white"));
    private static readonly TargetSpec WhiteOrBlueCreature = new("target white or blue creature", (state, id) =>
        state.Cards.TryGet(id) is { Zone.Kind: ZoneKind.Battlefield }
        && MagicRules.HasCurrentType(state, id, MagicCardTypes.Creature) && IsWhiteOrBlue(state, id));
    private static readonly TargetSpec FlyingCreature = new("target creature with flying", (state, id) =>
        state.Cards.TryGet(id) is { Zone.Kind: ZoneKind.Battlefield } card
        && MagicRules.HasCurrentType(state, id, MagicCardTypes.Creature) && MagicRules.HasBlockingKeyword(state, card, MagicKeywords.Flying));
    private static readonly IsBlockingPredicate CurrentlyBlocking = new();
    private static readonly TargetSpec SmallAttackingOrBlockingCreature = CreatureTarget("target attacking or blocking creature with power 3 or less",
        (state, card) => state.PhaseContext is MagicCombatContext combat && MagicRules.PowerOf(state, card) <= 3
            && ((card.IsAttacking && combat.OnAttackingSide(card.Controller) && combat.Attackers.Contains(card.Id))
                || CurrentlyBlocking.IsMet(state, card, PlayerId.None)));
    private static readonly TargetSpec Artifact = new("target artifact", (state, id) =>
        state.Cards.TryGet(id)?.Zone == ZoneId.Battlefield && MagicRules.HasCurrentType(state, id, MagicCardTypes.Artifact));
    private static readonly TargetSpec AttackingCreature = CreatureTarget("target attacking creature", IsCurrentAttacker);
    private static readonly TargetSpec NonwhiteAttackingCreature = CreatureTarget("target nonwhite attacking creature",
        (state, card) => IsCurrentAttacker(state, card) && !MagicRules.HasCurrentColor(state, card.Id, "white"));
    private static readonly TargetSpec CreatureWithoutFlying = CreatureTarget("target creature without flying",
        (state, card) => !HasFlying(state, card));
    private static readonly TargetSpec CreatureManaValueAtLeastThree = CreatureTarget("target creature with mana value 3 or greater",
        (state, card) => MagicPermanentManaValue.Of(state, card) >= 3);
    private static readonly TargetSpec ToughnessAtLeastFour = CreatureTarget("target creature with toughness 4 or greater",
        (state, card) => MagicRules.ToughnessOf(state, card) >= 4);
    private static readonly TargetSpec ArtifactEnchantmentOrFlyingCreature = new("target artifact, enchantment, or creature with flying",
        (state, id) => state.Cards.TryGet(id) is { Zone.Kind: ZoneKind.Battlefield } card
            && (MagicRules.HasCurrentType(state, id, MagicCardTypes.Artifact) || MagicRules.HasCurrentType(state, id, MagicCardTypes.Enchantment)
                || MagicRules.HasCurrentType(state, id, MagicCardTypes.Creature) && HasFlying(state, card)));
    private static readonly TargetSpec SpiritOrEnchantment = new("target Spirit or enchantment", (state, id) =>
        state.Cards.TryGet(id)?.Zone == ZoneId.Battlefield
        && (MagicRules.HasCurrentSubtype(state, id, "Spirit") || MagicRules.HasCurrentType(state, id, MagicCardTypes.Enchantment)));
    private static readonly TargetSpec TappedCreature = CreatureTarget("target tapped creature", (_, card) => card.IsTapped);
    private static readonly TargetSpec LegendaryCreature = CreatureTarget("target legendary creature",
        (state, card) => MagicRules.HasCurrentSupertype(state, card.Id, "Legendary"));
    private static readonly TargetSpec UntappedCreature = CreatureTarget("target untapped creature", (_, card) => !card.IsTapped);
    private static readonly TargetSpec NonsnowCreature = CreatureTarget("target nonsnow creature",
        (state, card) => !MagicRules.HasCurrentSupertype(state, card.Id, "Snow"));
    private static readonly TargetSpec LandForExile = new("target land", (state, id) =>
        state.Cards.TryGet(id) is { Zone.Kind: ZoneKind.Battlefield } && MagicRules.HasCurrentType(state, id, MagicCardTypes.Land));
    private static readonly TargetSpec BlueOrBlackFlier = CreatureTarget("target blue or black creature with flying",
        (state, card) => HasFlying(state, card) && (MagicRules.HasCurrentColor(state, card.Id, "blue")
            || MagicRules.HasCurrentColor(state, card.Id, "black")));
    private static readonly TargetSpec BlockingCreature = new("target blocking creature", (state, id) =>
        state.Cards.TryGet(id) is { Zone.Kind: ZoneKind.Battlefield } card
        && MagicRules.HasCurrentType(state, id, MagicCardTypes.Creature) && CurrentlyBlocking.IsMet(state, card, PlayerId.None));
    private static readonly IsBlockedPredicate CurrentlyBlocked = new();
    private static readonly TargetSpec OwnBlockingOrBlockedCreature = new("target blocking or blocked creature you control",
        (state, chooser, id) => state.Cards.TryGet(id) is { Zone.Kind: ZoneKind.Battlefield } card
            && card.Controller == chooser && MagicRules.HasCurrentType(state, id, MagicCardTypes.Creature)
            && (CurrentlyBlocking.IsMet(state, card, chooser) || CurrentlyBlocked.IsMet(state, card, chooser)));

    private static readonly CounterTargetSpellEffect CounterBeforeScry = new(0, retireImmediately: true);
    private static readonly CounterAndExileSpellEffect ExileBeforeScry = new();
    private static readonly StackTargetSpec LiveSpell = new("target spell", (_, entry) =>
        entry is { Kind: StackItemKind.Spell, Countered: false });
    private static readonly StackTargetSpec LiveNoncreatureSpell = new("target noncreature spell", (state, entry) =>
        !entry.Countered && MagicRules.StackSpellTypes(state, entry) is { } types
        && !types.Contains(MagicCardTypes.Creature, StringComparer.OrdinalIgnoreCase));
    private static readonly CounterUntapLandsEffect RewindUntaps = new(4, "four", Rewind, CounterUntapLandsEffect.RewindPrefix);
    private static readonly CounterUntapLandsEffect UnwindUntaps = new(3, "three", Unwind, CounterUntapLandsEffect.UnwindPrefix);

    internal static int CounterScryCount(ICardAbility ability) => (ability.Targets, ability.Effects) switch
    {
        ([StackTargetSpec], [var counter, ScryOneEffect]) when ReferenceEquals(counter, CounterBeforeScry)
            || ReferenceEquals(counter, ExileBeforeScry) => 1,
        ([StackTargetSpec], [var counter, ScryTwoEffect]) when ReferenceEquals(counter, CounterBeforeScry) => 2,
        _ => 0,
    };

    private static readonly Dictionary<string, Program> Programs = new(StringComparer.Ordinal)
    {
        ["Righteousness"] = Create("{W}", 0, [MagicColors.White], MagicCardTypes.Instant,
            [BlockingCreature], [new ModifyStatsEffect(7, 7, "until end of turn")],
            "Target blocking creature gets +7/+7 until end of turn.",
            ("Duel Decks: Heroes vs. Monsters", "20", ""), ("Fifth Edition", "332", ""), ("Fourth Edition", "296", ""),
            ("Limited Edition Alpha", "220", ""), ("Limited Edition Beta", "222", ""), ("Magic 2010", "27", ""),
            ("Ninth Edition", "36", ""), ("Revised Edition", "221", ""), ("Tenth Edition", "36", ""),
            ("Unlimited Edition", "221", ""), ("Throne of Eldraine", "27", ""), ("Jumpstart 2022", "235", ""))
            with { Protection = CounterProtection.None },
        [TacticalAdvantage] = Create("{W}", 0, [MagicColors.White], MagicCardTypes.Instant,
            [OwnBlockingOrBlockedCreature], [new ModifyStatsEffect(2, 2, "until end of turn")],
            "Target blocking or blocked creature you control gets +2/+2 until end of turn.",
            ("Arena Beginner Set", "22", "")) with { Protection = CounterProtection.None },
        ["Last Word"] = Create("{2}{U}{U}", 2, [MagicColors.Blue, MagicColors.Blue], MagicCardTypes.Instant,
            [new StackTargetSpec("target spell", (_, entry) => entry.Kind == StackItemKind.Spell)],
            [new CounterTargetSpellEffect()], "Counter target spell.", ("Darksteel", "23", "Last Word can't be countered.")),
        ["Overwhelming Denial"] = Create("{2}{U}{U}", 2, [MagicColors.Blue, MagicColors.Blue], MagicCardTypes.Instant,
            [new StackTargetSpec("target spell", (_, entry) => entry.Kind == StackItemKind.Spell)],
            [new CounterTargetSpellEffect()], "Counter target spell.",
            ("Oath of the Gatewatch", "61", "Surge {U}{U} (You may cast this spell for its surge cost if you or a teammate has cast another spell this turn.)$Overwhelming Denial can't be countered by spell or abilities.")),
        ["Dovin's Veto"] = Create("{W}{U}", 0, [MagicColors.White, MagicColors.Blue], MagicCardTypes.Instant,
            [new StackTargetSpec("target noncreature spell", (state, entry) => MagicRules.StackSpellTypes(state, entry) is { } types
                && !types.Contains(MagicCardTypes.Creature, StringComparer.OrdinalIgnoreCase))],
            [new CounterTargetSpellEffect()], "Counter target noncreature spell.", ("War of the Spark", "193", Modern)),
        [DisdainfulStroke] = ManaValueCounterProgram("{1}{U}", 1, "4 or greater", value => value >= 4,
            ("Friday Night Magic", "177", true), ("Khans of Tarkir", "37", true), ("Commander 2016", "88", true),
            ("Guilds of Ravnica", "37", true), ("Kaldheim", "54", true), ("Streets of New Capenna", "39", false),
            ("Wilds of Eldraine", "47", false)),
        [SpellSnare] = ManaValueCounterProgram("{U}", 0, "2", value => value == 2,
            ("Dissension", "33", true), ("Modern Masters", "64", true), ("Battlebond", "132", true), ("Lorwyn Eclipsed", "71", false)),
        [Thoughtbind] = ManaValueCounterProgram("{2}{U}", 2, "4 or less", value => value <= 4,
            ("Champions of Kamigawa", "96", true)),
        [MinorMisstep] = ManaValueCounterProgram("{U}", 0, "1 or less", value => value <= 1,
            ("Phyrexia: All Will Be One", "64", false)),
        [SternScolding] = Create("{U}", 0, [MagicColors.Blue], MagicCardTypes.Instant,
            [new StackTargetSpec("target creature spell with power or toughness 2 or less", (state, entry) =>
                MagicRules.StackCreatureSpellStats(state, entry) is ({ } power, { } toughness) && (power <= 2 || toughness <= 2))],
            [new CounterTargetSpellEffect()], "Counter target creature spell with power or toughness 2 or less.",
            ("The Lord of the Rings: Tales of Middle-earth", "71", ""), ("The Hobbit Eternal", "183", ""))
            with { Protection = CounterProtection.None },
        [Dissolve] = Create("{1}{U}{U}", 1, [MagicColors.Blue, MagicColors.Blue], MagicCardTypes.Instant,
            [LiveSpell], [CounterBeforeScry, new ScryOneEffect()],
            "Counter target spell. Scry 1. (Look at the top card of your library. You may put that card on the bottom of your library.)",
            ("Theros", "47", ""), ("Friday Night Magic", "169", "")) with { Protection = CounterProtection.None },
        [MemoryDrain] = Create("{2}{U}{U}", 2, [MagicColors.Blue, MagicColors.Blue], MagicCardTypes.Instant,
            [LiveSpell], [CounterBeforeScry, new ScryTwoEffect()], "Counter target spell. Scry 2.",
            ("Theros Beyond Death", "54", "")) with { Protection = CounterProtection.None },
        [NoEscape] = Create("{2}{U}", 2, [MagicColors.Blue], MagicCardTypes.Instant,
            [new StackTargetSpec("target creature or planeswalker spell", (state, entry) => !entry.Countered
                && MagicRules.StackSpellTypes(state, entry)?.Any(type => type is MagicCardTypes.Creature or MagicCardTypes.Planeswalker) == true)],
            [ExileBeforeScry, new ScryOneEffect()],
            "Counter target creature or planeswalker spell. If that spell is countered this way, exile it instead of putting it into its owner's graveyard.$Scry 1.",
            ("War of the Spark", "63", ""), ("Jumpstart 2022", "328", "")) with { Protection = CounterProtection.None },
        [MemoryLapse] = Create("{1}{U}", 1, [MagicColors.Blue], MagicCardTypes.Instant,
            [LiveSpell], [new CounterSpellDestinationEffect()],
            "Counter target spell. If that spell is countered this way, put it on top of its owner's library instead of into that player's graveyard.",
            ("Classic Sixth Edition", "81", ""), ("Duel Decks: Jace vs. Vraska", "24", ""), ("Fifth Edition", "103", ""),
            ("Homelands", "40", ""), ("Homelands", "41", ""), ("Judge Promo", "4", ""), ("Mirage", "74", ""),
            ("Seventh Edition", "88", ""), ("Eternal Masters", "60", "")) with { Protection = CounterProtection.None },
        [Remand] = Create("{1}{U}", 1, [MagicColors.Blue], MagicCardTypes.Instant,
            [LiveSpell], [new CounterSpellDestinationEffect(toHand: true), new DrawCardsEffect(1)],
            "Counter target spell. If that spell is countered this way, put it into its owner's hand instead of into that player's graveyard.$Draw a card.",
            ("Ravnica: City of Guilds", "63", ""), ("Duel Decks: Jace vs. Vraska", "26", ""), ("Friday Night Magic", "92", ""),
            ("Modern Masters 2015", "55", ""), ("Foundations Jumpstart", "349", "")) with { Protection = CounterProtection.None },
        [Rewind] = RewindProgram(),
        [Unwind] = Create("{2}{U}", 2, [MagicColors.Blue], MagicCardTypes.Instant,
            [LiveNoncreatureSpell], [CounterBeforeScry, UnwindUntaps], "Counter target noncreature spell. Untap up to three lands.",
            ("Dominaria", "72", "")) with { Protection = CounterProtection.None },
        [AnOffer] = CounterFollowupProgram("{U}", [MagicColors.Blue], NoncreatureSpell,
            CounterSpellWithControllerFollowupEffect.CreateTokens(OfferTreasure.DefinitionId, 2),
            "Counter target noncreature spell. Its controller creates two Treasure tokens.",
            ("Streets of New Capenna", "51", ""), ("Foundations", "160", ""), ("Bloomburrow Commander", "170", ""),
            ("Final Fantasy Commander", "267", ""), ("The Zeta Set", "27", ""), ("The Zeta Set", "148", ""), ("The Zeta Set", "269", "")),
        [SwanSong] = SwanSongProgram(),
        [PsychicBarrier] = CounterFollowupProgram("{U}{U}", [MagicColors.Blue, MagicColors.Blue],
            new StackTargetSpec("target creature spell", (state, entry) => MagicRules.StackSpellTypes(state, entry)
                ?.Contains(MagicCardTypes.Creature, StringComparer.OrdinalIgnoreCase) == true),
            CounterSpellWithControllerFollowupEffect.LoseLife(1),
            "Counter target creature spell. Its controller loses 1 life.", ("New Phyrexia", "43", "")),
        [Dissipate] = ExilingCounterProgram("{1}{U}{U}", 1, [MagicColors.Blue, MagicColors.Blue],
            "target spell", (_, entry) => entry.Kind == StackItemKind.Spell,
            ("Duel Decks: Izzet vs. Golgari", "25", ""), ("Friday Night Magic", "21", ""), ("Innistrad", "53", ""),
            ("Magic 2015", "51", ""), ("Mirage", "61", ""), ("Innistrad: Midnight Hunt", "49", "")),
        [DenyExistence] = ExilingCounterProgram("{2}{U}", 2, [MagicColors.Blue], "target creature spell",
            (state, entry) => MagicRules.StackSpellTypes(state, entry)?.Contains(MagicCardTypes.Creature, StringComparer.OrdinalIgnoreCase) == true,
            ("Shadows over Innistrad", "55", "")),
        [DenyTheDivine] = ExilingCounterProgram("{2}{U}", 2, [MagicColors.Blue], "target creature or enchantment spell",
            (state, entry) => MagicRules.StackSpellTypes(state, entry)?.Any(type =>
                type is MagicCardTypes.Creature or MagicCardTypes.Enchantment) == true,
            ("Theros Beyond Death", "47", "")),
        [Liquify] = ExilingCounterProgram("{2}{U}", 2, [MagicColors.Blue], "target spell with converted mana cost 3 or less",
            (state, entry) => MagicRules.StackSpellManaValue(state, entry) is <= 3,
            ("Torment", "41", "")),
        [SummonersBane] = Create("{2}{U}{U}", 2, [MagicColors.Blue, MagicColors.Blue], MagicCardTypes.Instant,
            [new StackTargetSpec("target creature spell", (state, entry) => MagicRules.StackSpellTypes(state, entry)
                ?.Contains(MagicCardTypes.Creature, StringComparer.OrdinalIgnoreCase) == true)],
            [CounterSpellWithControllerFollowupEffect.CreateTokenForCaster(SummonersBaneIllusion.DefinitionId)],
            "Counter target creature spell. Put a 2/2 blue Illusion creature token onto the battlefield.",
            ("Duel Decks: Jace vs. Vraska", "31", ""), ("Zendikar", "71", "")) with { Protection = CounterProtection.None },
        [PreciseRedaction] = Create("{1}{U}", 1, [MagicColors.Blue], MagicCardTypes.Instant,
            [new StackTargetSpec("target white or black spell", (state, entry) => MagicRules.StackSpellHasColor(state, entry, "white")
                || MagicRules.StackSpellHasColor(state, entry, "black"))], [new CounterTargetSpellEffect()],
            "Counter target white or black spell.", ("Reality Fracture", "36", ""), ("Reality Fracture", "362", ""))
            with { Protection = CounterProtection.None },
        [Miscast] = RestrictedTaxCounterProgram("{U}", 0, "instant or sorcery", InstantOrSorceryTax, ("Core Set 2021", "57", "")),
        [ScatterRay] = RestrictedTaxCounterProgram("{1}{U}", 1, "artifact or creature", ArtifactOrCreatureTax, ("The Brothers' War", "61", "")),
        [SpectralInterference] = RestrictedTaxCounterProgram("{1}{U}", 1, "artifact or creature", ArtifactOrCreatureTax, ("Aetherdrift", "63", "")),
        ["Supreme Verdict"] = Create("{1}{W}{W}{U}", 1, [MagicColors.White, MagicColors.White, MagicColors.Blue], MagicCardTypes.Sorcery,
            [], [new SweepCreaturesEffect(BoardSweepMode.Destroy)], "Destroy all creatures.",
            ("Return to Ravnica", "201", "Supreme Verdict can't be countered."), ("Media Inserts", "56", "Supreme Verdict can't be countered."),
            ("Tales of Middle-earth Commander", "272", Modern), ("Teenage Mutant Ninja Turtles Eternal", "134", Modern)),
        ["Void Rend"] = Create("{W}{U}{B}", 0, [MagicColors.White, MagicColors.Blue, MagicColors.Black], MagicCardTypes.Instant,
            [NonlandPermanent], [new DestroyEffect()], "Destroy target nonland permanent.",
            ("Streets of New Capenna", "230", Modern), ("Final Fantasy Commander", "331", Modern)),
        ["Wreak Havoc"] = Create("{2}{R}{G}", 2, [MagicColors.Red, MagicColors.Green], MagicCardTypes.Sorcery,
            [ArtifactOrLand], [new DestroyEffect()], "Destroy target artifact or land.", ("Guildpact", "139", "Wreak Havoc can't be countered.")),
        ["Eject"] = Create("{3}{U}", 3, [MagicColors.Blue], MagicCardTypes.Instant,
            [NonlandPermanent], [new ReturnToHandEffect(), new DrawCardsEffect(1)], "Return target nonland permanent to its owner's hand.$Draw a card.",
            ("Final Fantasy", "52", Modern)),
        ["Abrupt Decay"] = Create("{B}{G}", 0, [MagicColors.Black, MagicColors.Green], MagicCardTypes.Instant,
            [SmallNonland], [new DestroyEffect()], "Destroy target nonland permanent with converted mana cost 3 or less.",
            ("Return to Ravnica", "141", "Abrupt Decay can't be countered."),
            ("World Magic Cup Qualifiers", "6", "Abrupt Decay can't be countered."),
            ("Modern Masters 2017", "146", "Abrupt Decay can't be countered.")),
        ["Long Goodbye"] = Create("{1}{B}", 1, [MagicColors.Black], MagicCardTypes.Instant,
            [SmallCreatureOrWalker], [new DestroyEffect()], "Destroy target creature or planeswalker with mana value 3 or less.",
            ("Murders at Karlov Manor", "92", Modern)),
        ["Inescapable Blaze"] = Create("{4}{R}{R}", 4, [MagicColors.Red, MagicColors.Red], MagicCardTypes.Instant,
            [MagicTargets.DamageTarget], [new DamageTargetEffect(6)], "Inescapable Blaze deals 6 damage to any target.",
            ("Guilds of Ravnica", "107", Modern), ("Arena Beginner Set", "76", Modern)),
        ["Rending Volley"] = Create("{R}", 0, [MagicColors.Red], MagicCardTypes.Instant,
            [WhiteOrBlueCreature], [new DamageTargetEffect(4)], "Rending Volley deals 4 damage to target white or blue creature.",
            ("Dragons of Tarkir", "150", "Rending Volley can't be countered."),
            ("Avatar: The Last Airbender Eternal", "34", Modern)),
        ["Tears of Valakut"] = Create("{1}{R}", 1, [MagicColors.Red], MagicCardTypes.Instant,
            [FlyingCreature], [new DamageTargetEffect(5)], "Tears of Valakut deals 5 damage to target creature with flying.",
            ("Oath of the Gatewatch", "118", "Tears of Valakut can't be countered.")),
        ["Lithomantic Barrage"] = Create("{R}", 0, [MagicColors.Red], MagicCardTypes.Sorcery,
            [CreatureOrWalker], [new DamageTargetEffect(new LithomanticDamage())],
            "Lithomantic Barrage deals 1 damage to target creature or planeswalker. It deals 5 damage instead if that target is white and/or blue.",
            ("March of the Machine", "152", Modern)),
        ["Combust"] = Create("{1}{R}", 1, [MagicColors.Red], MagicCardTypes.Instant,
            [WhiteOrBlueCreature], [new DamageTargetEffect(5, preventable: false)],
            "Combust deals 5 damage to target white or blue creature. The damage can't be prevented.",
            ("Magic 2011", "130", "Combust can't be countered."), ("Magic 2012", "128", "Combust can't be countered."),
            ("Modern Masters 2015", "110", "Combust can't be countered.")),
        ["Pinpoint Avalanche"] = Create("{3}{R}{R}", 3, [MagicColors.Red, MagicColors.Red], MagicCardTypes.Instant,
            [MagicTargets.Creature], [new DamageTargetEffect(4, preventable: false)],
            "Pinpoint Avalanche deals 4 damage to target creature. The damage can't be prevented.",
            ("Onslaught", "221", "")) with { Protection = CounterProtection.None },
        [Incinerate] = Create("{1}{R}", 1, [MagicColors.Red], MagicCardTypes.Instant,
            [MagicTargets.DamageTarget], [new DamageAndPreventRegenerationEffect(3)],
            "Incinerate deals 3 damage to any target. A creature dealt damage this way can't be regenerated this turn.",
            ("Duel Decks Anthology: Jace vs. Chandra", "51", ""), ("Duel Decks: Jace vs. Chandra", "51", ""),
            ("Fifth Edition", "242", ""), ("Ice Age", "194", ""), ("Magic 2012", "146", ""),
            ("Magic Player Rewards", "26", ""), ("Masters Edition II", "131", ""), ("Mirage", "184", ""),
            ("Tenth Edition", "213", "")) with { Protection = CounterProtection.None },
        ["Fiery Impulse"] = Create("{R}", 0, [MagicColors.Red], MagicCardTypes.Instant,
            [MagicTargets.Creature], [new DamageTargetEffect(new FieryImpulseDamage())],
            "Fiery Impulse deals 2 damage to target creature.$Spell mastery \uFFFD If there are two or more instant and/or sorcery cards in your graveyard, Fiery Impulse deals 3 damage to that creature instead.",
            ("Magic Origins", "145", "")) with { Protection = CounterProtection.None },
        [DarkDabbling] = Create("{2}{B}", 2, [MagicColors.Black], MagicCardTypes.Instant,
            [MagicTargets.Creature], [new RegenerateTargetEffect(), new DrawCardsEffect(1), new SpellMasteryRegenerateOtherCreaturesEffect()],
            "Regenerate target creature. Draw a card. (The next time the creature would be destroyed this turn, it isn't. Instead tap it, remove all damage from it, and remove it from combat.)"
            + "$Spell mastery \uFFFD If there are two or more instant and/or sorcery cards in your graveyard, also regenerate each other creature you control.",
            ("Magic Origins", "89", "")) with { Protection = CounterProtection.None },
        ["Exquisite Firecraft"] = Create("{1}{R}{R}", 1, [MagicColors.Red, MagicColors.Red], MagicCardTypes.Sorcery,
            [MagicTargets.DamageTarget], [new DamageTargetEffect(4)],
            "Exquisite Firecraft deals 4 damage to any target. $Spell mastery \uFFFD If there are two or more instant and/or sorcery cards in your graveyard, Exquisite Firecraft can't be countered.",
            ("Magic Origins", "143", ""), ("Prerelease Events", "207", "")) with { Protection = CounterProtection.SpellMastery },
        ["Jokulhaups"] = Create("{4}{R}{R}", 4, [MagicColors.Red, MagicColors.Red], MagicCardTypes.Sorcery,
            [], [NoRegenerationSweep], DestroyArtifactsCreaturesAndLands,
            ("Classic Sixth Edition", "192", ""), ("Fifth Edition", "246", ""), ("Ice Age", "195", ""),
            ("Masters Edition", "100", "")) with { Protection = CounterProtection.None },
        ["Obliterate"] = Create("{6}{R}{R}", 6, [MagicColors.Red, MagicColors.Red], MagicCardTypes.Sorcery,
            [], [NoRegenerationSweep], DestroyArtifactsCreaturesAndLands,
            ("Eighth Edition", "204", "Obliterate can't be countered."), ("From the Vault: Lore", "11", "Obliterate can't be countered."),
            ("Invasion", "156", "Obliterate can't be countered.")),
        [Shatterstorm] = Create("{2}{R}{R}", 2, [MagicColors.Red, MagicColors.Red], MagicCardTypes.Sorcery,
            [], [new FilteredPermanentSweepEffect(PermanentSweepRestriction.Artifact, noRegeneration: true)],
            "Destroy all artifacts. They can't be regenerated.",
            ("Antiquities", "93", ""), ("Classic Sixth Edition", "205", ""), ("Fifth Edition", "266", ""),
            ("Revised Edition", "175", ""), ("Tenth Edition", "229", ""), ("Masterpiece Series Amonkhet", "48", ""))
            with { Protection = CounterProtection.None },
        [WindsOfRath] = Create("{3}{W}{W}", 3, [MagicColors.White, MagicColors.White], MagicCardTypes.Sorcery,
            [], [new FilteredPermanentSweepEffect(PermanentSweepRestriction.UnenchantedCreatures, noRegeneration: true)],
            "Destroy all creatures that aren't enchanted. They can't be regenerated.",
            ("Duel Decks: Heroes vs. Monsters", "31", ""), ("Tempest", "264", ""), ("Tempest Remastered", "40", ""),
            ("Vintage Masters", "53", ""), ("Commander 2018", "79", ""), ("Commander Legends", "392", ""),
            ("Forgotten Realms Commander", "78", ""), ("Wilds of Eldraine Commander", "83", ""),
            ("Secrets of Strixhaven Commander", "185", "")) with { Protection = CounterProtection.None },
        [PlagueWind] = Create("{7}{B}{B}", 7, [MagicColors.Black, MagicColors.Black], MagicCardTypes.Sorcery,
            [], [new FilteredPermanentSweepEffect(PermanentSweepRestriction.UncontrolledCreatures, noRegeneration: true)],
            "Destroy all creatures you don't control. They can't be regenerated.",
            ("Eighth Edition", "155", ""), ("Ninth Edition", "155", ""), ("Prophecy", "74", ""), ("Tenth Edition", "169", ""))
            with { Protection = CounterProtection.None },
        [Perish] = Create("{2}{B}", 2, [MagicColors.Black], MagicCardTypes.Sorcery,
            [], [new FilteredPermanentSweepEffect(PermanentSweepRestriction.GreenCreatures, noRegeneration: true)],
            "Destroy all green creatures. They can't be regenerated.",
            ("Classic Sixth Edition", "148", ""), ("Tempest", "41", "")) with { Protection = CounterProtection.None },
        [RetributionOfTheMeek] = Create("{2}{W}", 2, [MagicColors.White], MagicCardTypes.Sorcery,
            [], [new FilteredPermanentSweepEffect(PermanentSweepRestriction.CreaturesWithPowerAtLeastFour, noRegeneration: true)],
            "Destroy all creatures with power 4 or greater. They can't be regenerated.",
            ("Visions", "19", "")) with { Protection = CounterProtection.None },
        [FightToTheDeath] = Create("{R}{W}", 0, [MagicColors.Red, MagicColors.White], MagicCardTypes.Instant,
            [], [new FilteredPermanentSweepEffect(PermanentSweepRestriction.BlockingOrBlockedCreatures)],
            "Destroy all blocking creatures and all blocked creatures.",
            ("Alara Reborn", "97", ""), ("Marvel Universe", "90", "")) with { Protection = CounterProtection.None },
        [BlindingLight] = Create("{2}{W}", 2, [MagicColors.White], MagicCardTypes.Sorcery,
            [], [new MassTapEffect(MassTapGroup.NonwhiteCreatures)], "Tap all nonwhite creatures.",
            ("Invasion", "9", ""), ("Mirage", "209", ""), ("Portal", "170", ""), ("Starter 1999", "8", ""))
            with { Protection = CounterProtection.None },
        [Deluge] = Create("{2}{U}", 2, [MagicColors.Blue], MagicCardTypes.Instant,
            [], [new MassTapEffect(MassTapGroup.CreaturesWithoutFlying)], "Tap all creatures without flying.",
            ("Odyssey", "80", ""), ("Tenth Edition", "79", "")) with { Protection = CounterProtection.None },
        [MetalFatigue] = Create("{2}{W}", 2, [MagicColors.White], MagicCardTypes.Instant,
            [], [new MassTapEffect(MassTapGroup.Artifacts)], "Tap all artifacts.",
            ("Darksteel", "8", "")) with { Protection = CounterProtection.None },
        [DramaticReversal] = Create("{1}{U}", 1, [MagicColors.Blue], MagicCardTypes.Instant,
            [], [new MassTapEffect(MassTapGroup.ControlledNonlands)], "Untap all nonland permanents you control.",
            ("Kaladesh", "44", ""), ("Avatar: The Last Airbender Eternal", "158", "")) with { Protection = CounterProtection.None },
        [Sleep] = Create("{2}{U}{U}", 2, [MagicColors.Blue, MagicColors.Blue], MagicCardTypes.Sorcery,
            [new PlayerTargetSpec()], [new SleepEffect()],
            "Tap all creatures target player controls. Those creatures don't untap during that player's next untap step.",
            ("Magic 2010", "71", ""), ("Magic 2011", "73", ""), ("Magic 2013", "67", ""),
            ("Commander 2015", "106", ""), ("Core Set 2019", "74", ""), ("Arena Beginner Set", "33", ""))
            with { Protection = CounterProtection.None },
        [Condemn] = Create("{W}", 0, [MagicColors.White], MagicCardTypes.Instant,
            [AttackingCreature], [new PutAttackerOnLibraryBottomEffect()],
            "Put target attacking creature on the bottom of its owner's library. Its controller gains life equal to its toughness.",
            ("Commander 2014", "69", ""), ("Dissension", "8", ""), ("Duel Decks: Heroes vs. Monsters", "17", ""),
            ("Magic 2011", "11", ""), ("Magic Player Rewards", "18", ""), ("Tenth Edition", "13", ""),
            ("Commander 2017", "58", ""), ("Zendikar Rising Commander", "12", ""), ("Commander Legends", "369", ""))
            with { Protection = CounterProtection.None },
        [Duress] = Create("{B}", 0, [MagicColors.Black], MagicCardTypes.Sorcery,
            [new PlayerTargetSpec(opponentsOnly: true)], [new HandPickDiscardEffect(HandPickFilter.NoncreatureNonland)],
            "Target opponent reveals their hand. You choose a noncreature, nonland card from it. That player discards that card.",
            ("Dragons of Tarkir", "98", ""), ("Duel Decks Anthology: Divine vs. Demonic", "46", ""),
            ("Duel Decks: Divine vs. Demonic", "46", ""), ("Friday Night Magic", "65", ""), ("Magic 2010", "96", ""),
            ("Magic 2011", "96", ""), ("Magic 2013", "90", ""), ("Magic 2014", "97", ""),
            ("Premium Deck Series: Graveborn", "13", ""), ("Seventh Edition", "131", ""), ("Urza's Saga", "132", ""),
            ("Arena League", "17", ""), ("Eternal Masters", "86", ""), ("Ixalan", "105", ""), ("Media Inserts", "84", ""),
            ("Core Set 2019", "94", ""), ("Core Set 2020", "97", ""), ("Core Set 2021", "96", ""), ("Innistrad: Midnight Hunt", "98", ""),
            ("Phyrexia: All Will Be One", "92", ""), ("Foundations", "606", ""), ("The Zeta Set", "40", ""),
            ("The Zeta Set", "161", ""), ("The Zeta Set", "282", "")) with { Protection = CounterProtection.None },
        [Coercion] = Create("{2}{B}", 2, [MagicColors.Black], MagicCardTypes.Sorcery,
            [new PlayerTargetSpec(opponentsOnly: true)], [new HandPickDiscardEffect(HandPickFilter.Any)],
            "Target opponent reveals their hand. You choose a card from it. That player discards that card.",
            ("Beatdown Box Set", "20", ""), ("Classic Sixth Edition", "119", ""), ("Eighth Edition", "122", ""),
            ("Ninth Edition", "118", ""), ("Portal Second Age", "6", ""), ("Portal Three Kingdoms", "70", ""),
            ("Starter 1999", "69", ""), ("Starter 2000", "118", ""), ("Tempest", "7", ""), ("Tempest Remastered", "86", ""),
            ("Visions", "54", "")) with { Protection = CounterProtection.None },
        [Thoughtseize] = Create("{B}", 0, [MagicColors.Black], MagicCardTypes.Sorcery,
            [new PlayerTargetSpec()], [new HandPickDiscardEffect(HandPickFilter.Nonland, opponentsOnly: false, casterLifeLoss: 2)],
            "Target player reveals their hand. You choose a nonland card from it. That player discards that card. You lose 2 life.",
            ("Lorwyn", "145", ""), ("Theros", "107", ""), ("Masterpiece Series Amonkhet", "45", ""),
            ("Double Masters", "109", ""), ("Double Masters", "344", "")) with { Protection = CounterProtection.None },
        [InquisitionOfKozilek] = InquisitionProgram(),
        [Distress] = Create("{B}{B}", 0, [MagicColors.Black, MagicColors.Black], MagicCardTypes.Sorcery,
            [new PlayerTargetSpec()], [new HandPickDiscardEffect(HandPickFilter.Nonland, opponentsOnly: false)],
            "Target player reveals their hand. You choose a nonland card from it. That player discards that card.",
            ("Champions of Kamigawa", "111", ""), ("Magic 2012", "94", ""), ("Tenth Edition", "136", ""))
            with { Protection = CounterProtection.None },
        [Despise] = Create("{B}", 0, [MagicColors.Black], MagicCardTypes.Sorcery,
            [new PlayerTargetSpec(opponentsOnly: true)], [new HandPickDiscardEffect(HandPickFilter.CreatureOrPlaneswalker)],
            "Target opponent reveals their hand. You choose a creature or planeswalker card from it. That player discards that card.",
            ("Friday Night Magic", "141", ""), ("Khans of Tarkir", "69", ""), ("New Phyrexia", "56", ""))
            with { Protection = CounterProtection.None },
        [Windfall] = WindfallProgram(),
        [InnocentBlood] = Create("{B}", 0, [MagicColors.Black], MagicCardTypes.Sorcery,
            [], [new EachPlayerSacrificeEffect(1)], "Each player sacrifices a creature.",
            ("Duel Decks: Nissa vs. Ob Nixilis", "54", ""), ("Odyssey", "145", ""), ("Planechase", "33", ""),
            ("Eternal Masters", "94", ""), ("Jumpstart", "244", "")) with { Protection = CounterProtection.None },
        [BarterInBlood] = Create("{2}{B}{B}", 2, [MagicColors.Black, MagicColors.Black], MagicCardTypes.Sorcery,
            [], [new EachPlayerSacrificeEffect(2)], "Each player sacrifices two creatures.",
            ("Avacyn Restored", "85", ""), ("Duel Decks Anthology: Divine vs. Demonic", "52", ""), ("Duel Decks: Divine vs. Demonic", "52", ""),
            ("Mirrodin", "57", ""), ("Commander 2015", "115", ""), ("Duel Decks: Blessed vs. Cursed", "52", ""),
            ("Commander Anthology", "48", ""), ("Jumpstart", "202", "")) with { Protection = CounterProtection.None },
        [Reanimate] = ReanimateProgram(),
        [ImpeccableTiming] = Create("{1}{W}", 1, [MagicColors.White], MagicCardTypes.Instant,
            [AttackingOrBlockingCreature], [new DamageTargetEffect(3)], "Impeccable Timing deals 3 damage to target attacking or blocking creature.",
            ("Kaladesh", "19", ""), ("Amonkhet", "18", ""), ("Jumpstart 2022", "195", ""), ("Foundations Jumpstart", "209", ""))
            with { Protection = CounterProtection.None },
        [Whipflare] = Create("{1}{R}", 1, [MagicColors.Red], MagicCardTypes.Sorcery,
            [], [new FixedDamageSweepInstruction(2, new VariableDamageSweepInstruction(VariableDamageCreatureFilter.Nonartifact, VariableDamageSweepTail.None))],
            "Whipflare deals 2 damage to each nonartifact creature.",
            ("Commander 2014", "184", ""), ("New Phyrexia", "102", ""), ("Commander 2016", "140", ""))
            with { Protection = CounterProtection.None },
        [VaporSnag] = Create("{U}", 0, [MagicColors.Blue], MagicCardTypes.Instant,
            [MagicTargets.Creature], [new ReturnCreatureControllerLosesLifeEffect(1)],
            "Return target creature to its owner's hand. Its controller loses 1 life.",
            ("Duel Decks: Ajani vs. Nicol Bolas", "58", ""), ("Modern Masters 2015", "66", ""), ("New Phyrexia", "48", ""))
            with { Protection = CounterProtection.None },
        [VinesOfTheRecluse] = Create("{G}", 0, [MagicColors.Green], MagicCardTypes.Instant,
            [MagicTargets.Creature], [new ModifyStatsEffect(1, 2, "until end of turn"),
                new GrantKeywordUntilEndOfTurnEffect(KeywordGrantSubject.Target, 0, MagicKeywords.Reach), new UntapTargetEffect()],
            "Target creature gets +1/+2 and gains reach until end of turn. Untap it. (A creature with reach can block creatures with flying.)",
            ("Duel Decks: Nissa vs. Ob Nixilis", "23", ""), ("Oath of the Gatewatch", "146", ""), ("Archenemy: Nicol Bolas", "78", ""))
            with { Protection = CounterProtection.None },
        [TolarianWinds] = Create("{1}{U}", 1, [MagicColors.Blue], MagicCardTypes.Instant,
            [], [new HandWheelEffect(HandWheelDraw.SameAsOwn, controllerOnly: true)],
            "Discard all the cards in your hand, then draw that many cards.",
            ("Beatdown Box Set", "16", ""), ("Seventh Edition", "105", ""), ("Urza's Saga", "104", ""))
            with { Protection = CounterProtection.None },
        [BlessedReversal] = Create("{1}{W}", 1, [MagicColors.White], MagicCardTypes.Instant,
            [], [new GainLifePerAttackerEffect(3)], "You gain 3 life for each creature attacking you.",
            ("Eighth Edition", "7", ""), ("Portal", "169", ""), ("Seventh Edition", "3", ""), ("Urza's Legacy", "2", ""))
            with { Protection = CounterProtection.None },
        [CemeteryRecruitment] = Create("{1}{B}", 1, [MagicColors.Black], MagicCardTypes.Sorcery,
            [CreatureCardInYourGraveyard], [new ReturnOwnGraveyardCreatureToHandEffect(CreatureCardInYourGraveyard)],
            "Return target creature card from your graveyard to your hand. If it's a Zombie card, draw a card.",
            ("Eldritch Moon", "83", ""), ("Jumpstart", "217", ""), ("Jumpstart 2022", "385", ""), ("Foundations", "517", ""))
            with { Protection = CounterProtection.None },
        [WaveOfReckoning] = Create("{4}{W}", 4, [MagicColors.White], MagicCardTypes.Sorcery,
            [], [new EachCreatureDamagesItselfEffect()], "Each creature deals damage to itself equal to its power.",
            ("Mercadian Masques", "56", ""), ("Commander 2016", "79", ""), ("Secrets of Strixhaven Commander", "112", ""))
            with { Protection = CounterProtection.None },
        [LivingDeath] = Create("{3}{B}{B}", 3, [MagicColors.Black, MagicColors.Black], MagicCardTypes.Sorcery,
            [], [new GraveyardReturnSweepEffect(GraveyardReturnSweep.LivingDeath)],
            "Each player exiles all creature cards from their graveyard, then sacrifices all creatures they control, then puts all cards they exiled this way onto the battlefield.",
            ("Battle Royale Box Set", "38", ""), ("Duel Decks: Phyrexia vs. the Coalition", "31", ""), ("From the Vault: Annihilation", "8", ""),
            ("Judge Promo", "13", ""), ("Commander 2011", "88", ""), ("Tempest", "36", ""), ("Tempest Remastered", "109", ""),
            ("Vintage Masters", "126", ""),
            ("Warhammer 40,000 Commander", "202", ""), ("Tales of Middle-earth Commander", "203", ""),
            ("Duskmourn: House of Horror Commander", "373", ""), ("Tarkir: Dragonstorm Commander", "185", ""))
            with { Protection = CounterProtection.None },
        [RiseOfTheDarkRealms] = Create("{7}{B}{B}", 7, [MagicColors.Black, MagicColors.Black], MagicCardTypes.Sorcery,
            [], [new GraveyardReturnSweepEffect(GraveyardReturnSweep.AllCreatureCardsUnderYourControl)],
            "Put all creature cards from all graveyards onto the battlefield under your control.",
            ("Magic 2014", "111", ""), ("Jumpstart", "271", ""), ("Foundations", "183", ""), ("Final Fantasy Commander", "283", ""))
            with { Protection = CounterProtection.None },
        [ReturnToTheLightRealms] = Create("{7}{W}{W}", 7, [MagicColors.White, MagicColors.White], MagicCardTypes.Sorcery,
            [], [new GraveyardReturnSweepEffect(GraveyardReturnSweep.OwnNonlandPermanentCards)],
            "Return all nonland permanent cards from your graveyard to the battlefield.",
            ("Reality Fracture", "20", ""), ("Reality Fracture", "323", ""), ("Reality Fracture", "440", ""), ("Reality Fracture", "451", ""))
            with { Protection = CounterProtection.None },
        [BeaconOfUnrest] = Create("{3}{B}{B}", 3, [MagicColors.Black, MagicColors.Black], MagicCardTypes.Sorcery,
            [ArtifactOrCreatureCardInAnyGraveyard], [new ReanimateTargetEffect(ArtifactOrCreatureCardInAnyGraveyard), new ShuffleSelfIntoOwnersLibraryEffect()],
            "Put target artifact or creature card from a graveyard onto the battlefield under your control. Shuffle Beacon of Unrest into its owner's library.",
            ("Archenemy", "10", ""), ("Fifth Dawn", "41", ""), ("Planechase", "18", ""), ("Tenth Edition", "129", ""),
            ("Commander 2016", "107", ""), ("Commander 2019", "105", ""), ("Double Masters", "77", ""),
            ("Warhammer 40,000 Commander", "194", "")) with { Protection = CounterProtection.None },
        [BeaconOfDestruction] = Create("{3}{R}{R}", 3, [MagicColors.Red, MagicColors.Red], MagicCardTypes.Instant,
            [MagicTargets.DamageTarget], [new DamageTargetEffect(5), new ShuffleSelfIntoOwnersLibraryEffect()],
            "Beacon of Destruction deals 5 damage to any target. Shuffle Beacon of Destruction into its owner's library.",
            ("Fifth Dawn", "61", ""), ("Tenth Edition", "189", ""), ("Duel Decks: Mind vs. Might", "35", ""))
            with { Protection = CounterProtection.None },
        [BeaconOfImmortality] = Create("{5}{W}", 5, [MagicColors.White], MagicCardTypes.Instant,
            [new PlayerTargetSpec(false)], [new DoubleTargetPlayersLifeEffect(), new ShuffleSelfIntoOwnersLibraryEffect()],
            "Double target player's life total. Shuffle Beacon of Immortality into its owner's library.",
            ("Fifth Dawn", "6", ""), ("Tenth Edition", "10", "")) with { Protection = CounterProtection.None },
        [HymnOfRebirth] = Create("{3}{G}{W}", 3, [MagicColors.Green, MagicColors.White], MagicCardTypes.Sorcery,
            [MagicTargets.CreatureCardInAnyGraveyard], [new ReanimateTargetEffect(MagicTargets.CreatureCardInAnyGraveyard)],
            "Put target creature card from a graveyard onto the battlefield under your control.",
            ("Ice Age", "373", ""), ("Masters Edition", "146", "")) with { Protection = CounterProtection.None },
        [AshenPowder] = Create("{2}{B}{B}", 2, [MagicColors.Black, MagicColors.Black], MagicCardTypes.Sorcery,
            [CreatureCardInOpponentsGraveyard], [new ReanimateTargetEffect(CreatureCardInOpponentsGraveyard)],
            "Put target creature card from an opponent's graveyard onto the battlefield under your control.",
            ("Classic Sixth Edition", "112", ""), ("Mirage", "2", "")) with { Protection = CounterProtection.None },
        [Restore] = Create("{1}{G}", 1, [MagicColors.Green], MagicCardTypes.Sorcery,
            [LandCardInAnyGraveyard], [new ReanimateTargetEffect(LandCardInAnyGraveyard)],
            "Put target land card from a graveyard onto the battlefield under your control.",
            ("Commander 2013", "167", ""), ("Commander Anthology", "141", "")) with { Protection = CounterProtection.None },
        [DiabolicEdict] = Create("{1}{B}", 1, [MagicColors.Black], MagicCardTypes.Instant,
            [new PlayerTargetSpec(false)], [new TargetPlayerSacrificeEffect()], "Target player sacrifices a creature.",
            ("Arena League", "37", ""), ("Beatdown Box Set", "23", ""), ("Jumpstart 2022", "67", ""),
            ("Masterpiece Series Amonkhet", "41", ""), ("Modern Horizons", "87", ""),
            ("Tempest", "22", ""), ("Tempest Remastered", "102", "")) with { Protection = CounterProtection.None },
        [CruelEdict] = Create("{1}{B}", 1, [MagicColors.Black], MagicCardTypes.Sorcery,
            [new PlayerTargetSpec(true)], [new TargetPlayerSacrificeEffect()], "Target opponent sacrifices a creature.",
            ("Duel Decks Anthology: Divine vs. Demonic", "48", ""), ("Duel Decks: Divine vs. Demonic", "48", ""),
            ("Magic Player Rewards", "21", ""), ("Ninth Edition", "121", ""), ("Portal Second Age", "7", ""),
            ("Tenth Edition", "133", "")) with { Protection = CounterProtection.None },
        [Timetwister] = Create("{2}{U}", 2, [MagicColors.Blue], MagicCardTypes.Sorcery,
            [], [new ShuffleIntoLibraryEffect(ShuffleIntoLibraryMode.HandsAndGraveyardsThenSeven)],
            "Each player shuffles their hand and graveyard into their library, then draws seven cards. (Then put Timetwister into its owner's graveyard.)",
            ("Limited Edition Alpha", "85", ""), ("Limited Edition Beta", "85", ""), ("Unlimited Edition", "85", ""), ("Vintage Masters", "3", ""))
            with { Protection = CounterProtection.None },
        [WindsOfChange] = Create("{R}", 0, [MagicColors.Red], MagicCardTypes.Sorcery,
            [], [new ShuffleIntoLibraryEffect(ShuffleIntoLibraryMode.HandsThenSameCount)],
            "Each player shuffles the cards from their hand into their library, then draws that many cards.",
            ("Fifth Edition", "275", ""), ("Fourth Edition", "250", ""), ("Legends", "169", ""),
            ("Masters Edition", "111", ""), ("Marvel Universe", "30", ""), ("Portal", "162", ""))
            with { Protection = CounterProtection.None },
        [Reminisce] = Create("{2}{U}", 2, [MagicColors.Blue], MagicCardTypes.Sorcery,
            [new PlayerTargetSpec(false)], [new ShuffleIntoLibraryEffect(ShuffleIntoLibraryMode.TargetGraveyard)],
            "Target player shuffles their graveyard into their library.",
            ("Duel Decks: Izzet vs. Golgari", "22", ""), ("Ninth Edition", "92", ""), ("Onslaught", "105", ""),
            ("Tenth Edition", "99", "")) with { Protection = CounterProtection.None },
        [SnakeskinVeil] = Create("{G}", 0, [MagicColors.Green], MagicCardTypes.Instant,
            [OwnCreature], [new AddCounterEffect("+1/+1"), new GrantKeywordUntilEndOfTurnEffect(KeywordGrantSubject.Target, 0, MagicKeywords.Hexproof)],
            "Put a +1/+1 counter on target creature you control. It gains hexproof until end of turn.",
            ("Kaldheim", "194", ""), ("Commander Masters", "323", ""), ("Outlaws of Thunder Junction", "181", ""),
            ("Foundations", "233", ""), ("Foundations Jumpstart", "713", ""), ("Tarkir: Dragonstorm", "159", ""))
            with { Protection = CounterProtection.None },
        [TakeUpTheShield] = Create("{1}{W}", 1, [MagicColors.White], MagicCardTypes.Instant,
            [MagicTargets.Creature], [new AddCounterEffect("+1/+1"),
                new GrantKeywordUntilEndOfTurnEffect(KeywordGrantSubject.Target, 0, MagicKeywords.Lifelink, MagicKeywords.Indestructible)],
            "Put a +1/+1 counter on target creature. It gains lifelink and indestructible until end of turn.",
            ("Dominaria United", "35", ""), ("Outlaws of Thunder Junction", "34", ""), ("Foundations Jumpstart", "270", ""),
            ("Marvel Super Heroes", "39", ""), ("Marvel Super Heroes", "348", "")) with { Protection = CounterProtection.None },
        [RunAmok] = Create("{1}{R}", 1, [MagicColors.Red], MagicCardTypes.Instant,
            [AttackingCreature], [new ModifyStatsEffect(3, 3, "until end of turn"),
                new GrantKeywordUntilEndOfTurnEffect(KeywordGrantSubject.Target, 0, MagicKeywords.Trample)],
            "Target attacking creature gets +3/+3 and gains trample until end of turn.",
            ("Dominaria", "140", ""), ("Kaldheim", "147", ""), ("Avatar: The Last Airbender Eternal", "258", ""),
            ("Avatar: The Last Airbender Eternal", "284", ""), ("Star Trek Commander", "582", "")) with { Protection = CounterProtection.None },
        [SarkhansRage] = Create("{4}{R}", 4, [MagicColors.Red], MagicCardTypes.Instant,
            [MagicTargets.DamageTarget], [new DamageTargetEffect(5), new NoDragonsSelfDamageEffect(2)],
            "Sarkhan's Rage deals 5 damage to any target. If you control no Dragons, Sarkhan's Rage deals 2 damage to you.",
            ("Dragons of Tarkir", "153", ""), ("Jumpstart", "360", ""), ("Jumpstart 2022", "594", ""),
            ("Foundations Jumpstart", "594", "")) with { Protection = CounterProtection.None },
        [Squall] = Create("{2}{G}", 2, [MagicColors.Green], MagicCardTypes.Sorcery,
            [], [new FixedDamageSweepInstruction(2, new VariableDamageSweepInstruction(VariableDamageCreatureFilter.WithFlying, VariableDamageSweepTail.None))],
            "Squall deals 2 damage to each creature with flying.",
            ("Masters Edition IV", "168", ""), ("Mercadian Masques", "275", ""), ("Seventh Edition", "271", ""),
            ("Starter 1999", "143", "")) with { Protection = CounterProtection.None },
        [VolcanicFallout] = Create("{1}{R}{R}", 1, [MagicColors.Red, MagicColors.Red], MagicCardTypes.Instant,
            [], [new FixedDamageSweepInstruction(2, new VariableDamageSweepInstruction(VariableDamageCreatureFilter.All))],
            "Volcanic Fallout deals 2 damage to each creature and each player.",
            ("Archenemy", "51", "Volcanic Fallout can't be countered."), ("Conflux", "74", "Volcanic Fallout can't be countered."),
            ("Conspiracy", "157", "Volcanic Fallout can't be countered."), ("Jumpstart", "368", "This spell can't be countered."),
            ("Commander Legends", "418", "This spell can't be countered."),
            ("Magic Player Rewards", "44", "Volcanic Fallout can't be countered.")),
        [Sunlance] = Create("{W}", 0, [MagicColors.White], MagicCardTypes.Sorcery,
            [NonwhiteCreature], [new DamageTargetEffect(3)], "Sunlance deals 3 damage to target nonwhite creature.",
            ("Duel Decks: Elspeth vs. Kiora", "26", ""), ("Duel Decks: Elspeth vs. Tezzeret", "21", ""),
            ("Modern Masters 2015", "34", ""), ("Planar Chaos", "31", "")) with { Protection = CounterProtection.None },
        [CripplingChill] = Create("{2}{U}", 2, [MagicColors.Blue], MagicCardTypes.Instant,
            [MagicTargets.Creature], [new TapTargetEffect(), new SkipTargetsNextUntapEffect(), new DrawCardsEffect(1)],
            "Tap target creature. It doesn't untap during its controller's next untap step.$Draw a card.",
            ("Avacyn Restored", "46", ""), ("Khans of Tarkir", "35", ""), ("Modern Masters 2017", "34", ""),
            ("Jumpstart 2022", "284", "")) with { Protection = CounterProtection.None },
        [EarlyHarvest] = Create("{1}{G}{G}", 1, [MagicColors.Green, MagicColors.Green], MagicCardTypes.Instant,
            [new PlayerTargetSpec(false)], [new UntapTargetPlayersBasicLandsEffect()],
            "Target player untaps all basic lands they control.",
            ("Classic Sixth Edition", "222", ""), ("Mirage", "111", ""), ("Ninth Edition", "235", ""), ("Seventh Edition", "237", ""))
            with { Protection = CounterProtection.None },
        [SecretRendezvous] = Create("{1}{W}{W}", 1, [MagicColors.White, MagicColors.White], MagicCardTypes.Sorcery,
            [new PlayerTargetSpec(true)], [new YouAndTargetDrawEffect(3)], "You and target opponent each draw three cards.",
            ("Strixhaven: School of Mages", "26", ""), ("Bloomburrow Commander", "152", ""), ("Final Fantasy Commander", "217", ""),
            ("Final Fantasy Commander", "218", ""), ("Final Fantasy Commander", "219", ""), ("Final Fantasy Commander", "253", ""),
            ("Secrets of Strixhaven Commander", "166", "")) with { Protection = CounterProtection.None },
        [SuddenImpact] = Create("{3}{R}", 3, [MagicColors.Red], MagicCardTypes.Instant,
            [new PlayerTargetSpec(false)], [new HandSizeDamageToTargetPlayerEffect()],
            "Sudden Impact deals damage to target player equal to the number of cards in that player's hand.",
            ("Eighth Edition", "226", ""), ("Ninth Edition", "222", ""), ("Premium Deck Series: Fire & Lightning", "25", ""),
            ("Seventh Edition", "223", ""), ("Tempest", "208", ""), ("Tenth Edition", "241", "")) with { Protection = CounterProtection.None },
        [PriceOfProgress] = Create("{1}{R}", 1, [MagicColors.Red], MagicCardTypes.Instant,
            [], [new NonbasicLandDamageToEachPlayerEffect()],
            "Price of Progress deals damage to each player equal to twice the number of nonbasic lands that player controls.",
            ("Exodus", "95", ""), ("Premium Deck Series: Fire & Lightning", "18", ""), ("Eternal Masters", "141", ""),
            ("The Zeta Set", "65", ""), ("The Zeta Set", "186", ""), ("The Zeta Set", "307", "")) with { Protection = CounterProtection.None },
        [HurkylsRecall] = Create("{1}{U}", 1, [MagicColors.Blue], MagicCardTypes.Instant,
            [new PlayerTargetSpec(false)], [new ReturnAllToHandEffect(ReturnAllGroup.ArtifactsOwnedByTargetPlayer)],
            "Return all artifacts target player owns to their hand.",
            ("Antiquities", "54", ""), ("Fifth Edition", "93", ""), ("Fourth Edition", "77", ""), ("Modern Masters 2015", "48", ""),
            ("Revised Edition", "60", ""), ("Tenth Edition", "88", "")) with { Protection = CounterProtection.None },
        [WheelOfFortune] = WheelOfFortuneProgram(),
        [DarkDeal] = Create("{2}{B}", 2, [MagicColors.Black], MagicCardTypes.Sorcery,
            [], [new HandWheelEffect(HandWheelDraw.OneFewerThanOwn)],
            "Each player discards all the cards in their hand, then draws that many cards minus one.",
            ("Fate Reforged", "66", ""), ("Avatar: The Last Airbender Eternal", "161", "")) with { Protection = CounterProtection.None },
        [Fumigate] = Create("{3}{W}{W}", 3, [MagicColors.White, MagicColors.White], MagicCardTypes.Sorcery,
            [], [new FilteredPermanentSweepEffect(PermanentSweepRestriction.Creatures, consequence: SweepLifeConsequence.ControllerGains, lifePerCreature: 1)],
            "Destroy all creatures. You gain 1 life for each creature destroyed this way.",
            ("Kaladesh", "15", ""), ("Phyrexia: All Will Be One Commander", "69", ""), ("Tales of Middle-earth Commander", "170", ""),
            ("Foundations", "575", ""), ("Edge of Eternities Commander", "65", "")) with { Protection = CounterProtection.None },
        [RighteousFury] = Create("{4}{W}{W}", 4, [MagicColors.White, MagicColors.White], MagicCardTypes.Sorcery,
            [], [new FilteredPermanentSweepEffect(PermanentSweepRestriction.TappedCreatures, consequence: SweepLifeConsequence.ControllerGains, lifePerCreature: 2)],
            "Destroy all tapped creatures. You gain 2 life for each creature destroyed this way.",
            ("Masters Edition II", "30", ""), ("Portal Second Age", "141", ""), ("Starter 1999", "23", ""),
            ("Marvel Universe", "49", ""))
            with { Protection = CounterProtection.None },
        [DeadlyTempest] = Create("{4}{B}{B}", 4, [MagicColors.Black, MagicColors.Black], MagicCardTypes.Sorcery,
            [], [new FilteredPermanentSweepEffect(PermanentSweepRestriction.Creatures, consequence: SweepLifeConsequence.EachPlayerLosesForOwn)],
            "Destroy all creatures. Each player loses life equal to the number of creatures they controlled that were destroyed this way.",
            ("Commander 2015", "19", ""), ("Commander 2020", "131", ""), ("Commander 2021", "140", ""))
            with { Protection = CounterProtection.None },
        [Evacuation] = Create("{3}{U}{U}", 3, [MagicColors.Blue, MagicColors.Blue], MagicCardTypes.Instant,
            [], [new ReturnAllToHandEffect(ReturnAllGroup.Creatures)], "Return all creatures to their owners' hands.",
            ("Eighth Edition", "76", ""), ("Ninth Edition", "75", ""), ("Seventh Edition", "72", ""), ("Stronghold", "30", ""),
            ("Tenth Edition", "83", ""), ("Commander 2016", "91", ""), ("Commander Masters", "89", ""),
            ("The Lost Caverns of Ixalan Commander", "156", ""), ("Modern Horizons 3 Commander", "184", ""))
            with { Protection = CounterProtection.None },
        [Aetherize] = Create("{3}{U}", 3, [MagicColors.Blue], MagicCardTypes.Instant,
            [], [new ReturnAllToHandEffect(ReturnAllGroup.AttackingCreatures)], "Return all attacking creatures to their owner's hand.",
            ("Duel Decks: Elspeth vs. Kiora", "36", ""), ("Gatecrash", "29", ""), ("Commander 2015", "85", ""),
            ("Zendikar Rising Commander", "23", ""), ("Warhammer 40,000 Commander", "191", ""),
            ("The Lost Caverns of Ixalan Commander", "142", ""), ("Foundations", "151", ""), ("Bloomburrow Commander", "161", ""))
            with { Protection = CounterProtection.None },
        [WhelmingWave] = WhelmingWaveProgram(),
        [Upheaval] = Create("{4}{U}{U}", 4, [MagicColors.Blue, MagicColors.Blue], MagicCardTypes.Sorcery,
            [], [new ReturnAllToHandEffect(ReturnAllGroup.Permanents)], "Return all permanents to their owners' hands.",
            ("From the Vault: Annihilation", "13", ""), ("Odyssey", "113", ""), ("Vintage Masters", "100", ""),
            ("Modern Horizons 2", "270", "")) with { Protection = CounterProtection.None },
        [ActOfTreason] = Create("{2}{R}", 2, [MagicColors.Red], MagicCardTypes.Sorcery,
            [MagicTargets.Creature], [new GainControlUntilEndOfTurnEffect()],
            "Gain control of target creature until end of turn. Untap that creature. It gains haste until end of turn.",
            ("Duel Decks: Speed vs. Cunning", "26", ""), ("Gatecrash", "85", ""), ("Khans of Tarkir", "95", ""),
            ("Magic 2010", "124", ""), ("Magic 2011", "121", ""), ("Magic 2012", "121", ""), ("Magic 2014", "125", ""),
            ("Magic Origins", "129", ""), ("Core Set 2019", "127", ""), ("Ravnica Allegiance", "91", ""),
            ("Core Set 2020", "124", ""), ("Jumpstart", "289", "")) with { Protection = CounterProtection.None },
        [Threaten] = Create("{2}{R}", 2, [MagicColors.Red], MagicCardTypes.Sorcery,
            [MagicTargets.Creature], [new GainControlUntilEndOfTurnEffect()],
            "Untap target creature and gain control of it until end of turn. That creature gains haste until end of turn. (It can attack and {tap} this turn.)",
            ("Ninth Edition", "223", ""), ("Onslaught", "241", ""), ("Tenth Edition", "242", "")) with { Protection = CounterProtection.None },
        [RayOfCommand] = Create("{3}{U}", 3, [MagicColors.Blue], MagicCardTypes.Instant,
            [new TargetSpec("target creature an opponent controls", (state, chooser, id) =>
                state.Cards.TryGet(id) is { Zone.Kind: ZoneKind.Battlefield } card
                && MagicRules.HasCurrentType(state, id, MagicCardTypes.Creature)
                && state.OpponentsOf(chooser).Any(opponent => opponent.Id == card.Controller))],
            [new GainControlUntilEndOfTurnEffect(tapWhenControlEnds: true)],
            "Untap target creature an opponent controls and gain control of it until end of turn. That creature gains haste until end of turn. When you lose control of the creature, tap it.",
            ("Battle Royale Box Set", "56", ""), ("Duel Decks: Jace vs. Vraska", "29", ""), ("Fifth Edition", "114", ""),
            ("Ice Age", "92", ""), ("Commander 2011", "56", ""), ("Masters Edition II", "61", ""), ("Mirage", "86", ""))
            with { Protection = CounterProtection.None },
        [CaughtRedHanded] = Create("{4}{R}", 4, [MagicColors.Red], MagicCardTypes.Instant,
            [MagicTargets.Creature], [new GainControlUntilEndOfTurnEffect(), new SuspectTargetEffect()],
            "Gain control of target creature until end of turn. Untap that creature. It gains haste until end of turn. Suspect it.",
            ("Murders at Karlov Manor", "115", Modern)),
        [FellTheMighty] = Create("{4}{W}", 4, [MagicColors.White], MagicCardTypes.Sorcery,
            [MagicTargets.Creature], [new FilteredPermanentSweepEffect(PermanentSweepRestriction.CreaturesWithPowerGreaterThanTarget)],
            "Destroy all creatures with power greater than target creature's power.",
            ("Commander 2014", "7", ""), ("Commander 2017", "60", ""), ("Crimson Vow Commander", "85", ""),
            ("New Capenna Commander", "200", ""), ("Warhammer 40,000 Commander", "186", ""),
            ("March of the Machine Commander", "185", ""), ("Tales of Middle-earth Commander", "167", ""))
            with { Protection = CounterProtection.None },
        [MaelstromPulse] = Create("{1}{B}{G}", 1, [MagicColors.Black, MagicColors.Green], MagicCardTypes.Sorcery,
            [NonlandPermanent], [new DestroySameNameEffect()],
            "Destroy target nonland permanent and all other permanents with the same name as that permanent.",
            ("Alara Reborn", "92", ""), ("Grand Prix", "5", ""), ("Modern Masters", "180", ""),
            ("Masterpiece Series Amonkhet", "29", ""), ("Double Masters", "207", ""),
            ("Modern Horizons 3 Commander", "269", ""), ("Foundations", "661", ""), ("Bloomburrow Commander", "126", ""))
            with { Protection = CounterProtection.None },
        ["Inevitable Defeat"] = Create("{1}{R}{W}{B}", 1, [MagicColors.Red, MagicColors.White, MagicColors.Black], MagicCardTypes.Instant,
            [NonlandPermanent], [new ExileWithLifeEffect(new StaticValue(3), controllerLoss: 3)],
            "Exile target nonland permanent. Its controller loses 3 life and you gain 3 life.",
            ("Tarkir: Dragonstorm", "194", Modern)),
        ["Flay Essence"] = Create("{1}{B}{B}", 1, [MagicColors.Black, MagicColors.Black], MagicCardTypes.Sorcery,
            [CreatureOrWalker], [new ExileWithLifeEffect(new ExileWithLifeEffect.TargetCounterCount())],
            "Exile target creature or planeswalker. You gain life equal to the number of counters on it.",
            ("Modern Horizons 2", "85", "")) with { Protection = CounterProtection.None },
        ["Infernal Reckoning"] = Create("{B}", 0, [MagicColors.Black], MagicCardTypes.Instant,
            [ColorlessCreature], [new ExileWithLifeEffect(new TargetPower(0))],
            "Exile target colorless creature. You gain life equal to its power.",
            ("Core Set 2019", "102", "")) with { Protection = CounterProtection.None },
        ["Corrupt"] = new("{5}{B}", new(5, Array.AsReadOnly(new[] { MagicColors.Black })), MagicCardTypes.Sorcery,
            Array.AsReadOnly<ITargetSpec>([MagicTargets.DamageTarget]), Array.AsReadOnly<IEffect>([GainDealtDamage]),
            new Dictionary<(string, string), string>
            {
                [("Duel Decks Anthology: Garruk vs. Liliana", "57")] = CorruptLegacy,
                [("Duel Decks Anthology: Divine vs. Demonic", "55")] = CorruptLegacy,
                [("Duel Decks: Divine vs. Demonic", "55")] = CorruptLegacy,
                [("Duel Decks: Garruk vs. Liliana", "57")] = CorruptLegacy,
                [("Magic 2011", "89")] = CorruptLegacy,
                [("Magic 2014", "91")] = CorruptLegacy,
                [("Magic Player Rewards", "30")] = CorruptLegacy,
                [("Seventh Edition", "124")] = CorruptLegacy,
                [("Shadowmoor", "62")] = CorruptLegacy,
                [("Urza's Saga", "124")] = CorruptLegacy,
                [("Media Inserts", "64")] = CorruptLegacy,
                [("The Brothers' War", "88")] = CorruptModern,
            }) { Protection = CounterProtection.None },
        ["Tendrils of Corruption"] = Create("{3}{B}", 3, [MagicColors.Black], MagicCardTypes.Instant,
            [MagicTargets.Creature], [GainSwampCount],
            "Tendrils of Corruption deals X damage to target creature and you gain X life, where X is the number of Swamps you control.",
            ("Commander 2014", "166", ""), ("Duel Decks Anthology: Garruk vs. Liliana", "54", ""),
            ("Duel Decks: Garruk vs. Liliana", "54", ""), ("Duel Decks: Nissa vs. Ob Nixilis", "63", ""),
            ("Duel Decks: Phyrexia vs. the Coalition", "30", ""), ("Magic 2010", "114", ""), ("Time Spiral", "136", ""))
            with { Protection = CounterProtection.None },
        ["Consuming Corruption"] = Create("{B}{B}", 0, [MagicColors.Black, MagicColors.Black], MagicCardTypes.Instant,
            [CreatureOrWalker], [GainSwampCount],
            "Consuming Corruption deals X damage to target creature or planeswalker and you gain X life, where X is the number of Swamps you control.",
            ("Modern Horizons 3", "84", "")) with { Protection = CounterProtection.None },
        ["Defile"] = Create("{B}", 0, [MagicColors.Black], MagicCardTypes.Instant,
            [MagicTargets.Creature], [new SwampReductionEffect(allCreatures: false)],
            "Target creature gets -1/-1 until end of turn for each Swamp you control.",
            ("Modern Horizons", "86", ""), ("Warhammer 40,000 Commander", "199", "")) with { Protection = CounterProtection.None },
        ["Hideous End"] = Create("{1}{B}{B}", 1, [MagicColors.Black, MagicColors.Black], MagicCardTypes.Instant,
            [SealOfDoomRecipe.NonblackCreatureTarget], [new DestroyWithLifeLossEffect(targetController: true)],
            "Destroy target nonblack creature. Its controller loses 2 life.",
            ("Zendikar", "98", ""), ("Planechase", "31", ""),
            ("Duel Decks: Garruk vs. Liliana", "52", ""), ("Duel Decks: Phyrexia vs. the Coalition", "26", ""),
            ("Duel Decks Anthology: Garruk vs. Liliana", "52", ""), ("Duel Decks: Nissa vs. Ob Nixilis", "52", ""))
            with { Protection = CounterProtection.None },
        ["Withering Torment"] = Create("{2}{B}", 2, [MagicColors.Black], MagicCardTypes.Instant,
            [CreatureOrEnchantment], [new DestroyWithLifeLossEffect(targetController: false)],
            "Destroy target creature or enchantment. You lose 2 life.",
            ("Duskmourn: House of Horror", "124", ""), ("Duskmourn: House of Horror", "313", ""),
            ("Marvel Super Heroes Commander", "162", ""))
            with { Protection = CounterProtection.None },
        [FeedTheSwarm] = FeedTheSwarmProgram(),
        [CastDown] = Create("{1}{B}", 1, [MagicColors.Black], MagicCardTypes.Instant, [NonlegendaryCreature], [new DestroyEffect()],
            "Destroy target nonlegendary creature.", ("Dominaria", "81", ""), ("Double Masters", "79", ""),
            ("Commander Legends", "112", ""), ("Commander Legends: Battle for Baldur's Gate", "119", ""),
            ("Alchemy Horizons: Baldur's Gate", "148", "")) with { Protection = CounterProtection.None },
        [Smother] = Create("{1}{B}", 1, [MagicColors.Black], MagicCardTypes.Instant,
            [LowManaCreature], [new DestroyEffect(noRegeneration: true)],
            "Destroy target creature with converted mana cost 3 or less. It can't be regenerated.",
            ("Friday Night Magic", "39", ""), ("Onslaught", "170", ""), ("Worldwake", "68", ""),
            ("Duel Decks: Zendikar vs. Eldrazi", "57", "")) with { Protection = CounterProtection.None },
        [Vendetta] = Create("{B}", 0, [MagicColors.Black], MagicCardTypes.Instant,
            [SealOfDoomRecipe.NonblackCreatureTarget], [new DestroyWithToughnessLifeLossEffect()],
            "Destroy target nonblack creature. It can't be regenerated. You lose life equal to that creature's toughness.",
            ("Mercadian Masques", "170", ""), ("Rise of the Eldrazi", "130", "")) with { Protection = CounterProtection.None },
        [Bedevil] = Create("{B}{B}{R}", 0, [MagicColors.Black, MagicColors.Black, MagicColors.Red], MagicCardTypes.Instant,
            [ArtifactCreatureOrWalker], [new DestroyEffect()], "Destroy target artifact, creature, or planeswalker.",
            ("Ravnica Allegiance", "157", ""), ("Forgotten Realms Commander", "179", ""), ("New Capenna Commander", "331", ""),
            ("Dominaria United Commander", "144", ""), ("The Brothers' War Commander", "121", ""),
            ("Duskmourn: House of Horror Commander", "84", ""), ("Final Fantasy Commander", "319", ""),
            ("Marvel Super Heroes Commander", "182", ""), ("Marvel Super Heroes Commander", "393", ""))
            with { Protection = CounterProtection.None },
        [Fracture] = Create("{W}{B}", 0, [MagicColors.White, MagicColors.Black], MagicCardTypes.Instant,
            [ArtifactEnchantmentOrWalker], [new DestroyEffect()], "Destroy target artifact, enchantment, or planeswalker.",
            ("Strixhaven: School of Mages", "188", ""), ("Strixhaven: School of Mages", "378", ""),
            ("Secrets of Strixhaven Commander", "310", "")) with { Protection = CounterProtection.None },
        [Bramblecrush] = Create("{2}{G}{G}", 2, [MagicColors.Green, MagicColors.Green], MagicCardTypes.Sorcery,
            [NoncreaturePermanent], [new DestroyEffect()], "Destroy target noncreature permanent.",
            ("Innistrad", "172", ""), ("Magic 2014", "165", "")) with { Protection = CounterProtection.None },
        [VictimOfNight] = Create("{B}{B}", 0, [MagicColors.Black, MagicColors.Black], MagicCardTypes.Instant,
            [NonVampireWerewolfZombie], [new DestroyEffect()], "Destroy target non-Vampire, non-Werewolf, non-Zombie creature.",
            ("Innistrad", "124", ""), ("Duel Decks: Blessed vs. Cursed", "67", "")) with { Protection = CounterProtection.None },
        [Reprisal] = Create("{1}{W}", 1, [MagicColors.White], MagicCardTypes.Instant,
            [PowerAtLeastFour], [new DestroyEffect(noRegeneration: true)],
            "Destroy target creature with power 4 or greater. It can't be regenerated.",
            ("Alliances", "144", ""), ("Classic Sixth Edition", "37", ""), ("Duel Decks: Knights vs. Dragons", "27", ""),
            ("Journey into Nyx", "23", ""), ("Masters Edition II", "29", ""), ("Seventh Edition", "33", ""))
            with { Protection = CounterProtection.None },
        [CutDown] = Create("{B}", 0, [MagicColors.Black], MagicCardTypes.Instant,
            [TotalStatsAtMostFive], [new DestroyEffect()], "Destroy target creature with total power and toughness 5 or less.",
            ("Dominaria United", "89", ""), ("The Zeta Set", "37", ""), ("The Zeta Set", "158", ""), ("The Zeta Set", "279", ""))
            with { Protection = CounterProtection.None },
        [RepelCalamity] = Create("{1}{W}", 1, [MagicColors.White], MagicCardTypes.Instant,
            [EitherStatAtLeastFour], [new DestroyEffect()], "Destroy target creature with power or toughness 4 or greater.",
            ("Bloomburrow", "27", "")) with { Protection = CounterProtection.None },
        [StandUpForYourself] = Create("{2}{W}", 2, [MagicColors.White], MagicCardTypes.Instant,
            [PowerAtLeastThree], [new DestroyEffect()], "Destroy target creature with power 3 or greater.",
            ("Secrets of Strixhaven", "34", "")) with { Protection = CounterProtection.None },
        [Eliminate] = Create("{1}{B}", 1, [MagicColors.Black], MagicCardTypes.Instant,
            [SmallCreatureOrWalker], [new DestroyEffect()], "Destroy target creature or planeswalker with converted mana cost 3 or less.",
            ("Core Set 2021", "97", ""), ("Core Set 2021", "395", "")) with { Protection = CounterProtection.None },
        [UltimatePrice] = Create("{1}{B}", 1, [MagicColors.Black], MagicCardTypes.Instant,
            [MonocoloredCreature], [new DestroyEffect()], "Destroy target monocolored creature.",
            ("Dragons of Tarkir", "124", ""), ("Friday Night Magic", "185", ""), ("Return to Ravnica", "82", ""))
            with { Protection = CounterProtection.None },
        [VanishingVerse] = Create("{W}{B}", 0, [MagicColors.White, MagicColors.Black], MagicCardTypes.Instant,
            [MonocoloredPermanent], [new ExileEffect()], "Exile target monocolored permanent.",
            ("Strixhaven: School of Mages", "244", ""), ("Strixhaven: School of Mages", "354", ""),
            ("Secrets of Strixhaven Commander", "335", "")) with { Protection = CounterProtection.None },
        [Saltblast] = Create("{3}{W}{W}", 3, [MagicColors.White, MagicColors.White], MagicCardTypes.Sorcery,
            [NonwhitePermanent], [new DestroyEffect()], "Destroy target nonwhite permanent.",
            ("Duel Decks: Elspeth vs. Tezzeret", "30", ""), ("Planar Chaos", "15", "")) with { Protection = CounterProtection.None },
        [ClearAPath] = Create("{R}", 0, [MagicColors.Red], MagicCardTypes.Sorcery,
            [CreatureWithDefender], [new DestroyEffect()], "Destroy target creature with defender.",
            ("Dragon's Maze", "32", ""), ("Magic 2015", "136", "")) with { Protection = CounterProtection.None },
        [TripWire] = Create("{2}{G}", 2, [MagicColors.Green], MagicCardTypes.Sorcery,
            [CreatureWithHorsemanship], [new DestroyEffect()], "Destroy target creature with horsemanship.",
            ("Portal Three Kingdoms", "154", ""), ("Masters Edition III", "137", "")) with { Protection = CounterProtection.None },
        [Crush] = Create("{R}", 0, [MagicColors.Red], MagicCardTypes.Instant,
            [NoncreatureArtifact], [new DestroyEffect()], "Destroy target noncreature artifact.",
            ("Mirrodin Besieged", "61", "")) with { Protection = CounterProtection.None },
        [MakeYourMove] = Create("{2}{W}", 2, [MagicColors.White], MagicCardTypes.Instant,
            [ArtifactEnchantmentOrLargeCreature], [new DestroyEffect()], "Destroy target artifact, enchantment, or creature with power 4 or greater.",
            ("Murders at Karlov Manor", "22", ""), ("Foundations", "143", ""),
            ("Teenage Mutant Ninja Turtles", "20", ""), ("Marvel Super Heroes Commander", "137", ""))
            with { Protection = CounterProtection.None },
        [WalkThePlank] = Create("{B}{B}", 0, [MagicColors.Black, MagicColors.Black], MagicCardTypes.Sorcery,
            [NonMerfolkCreature], [new DestroyEffect()], "Destroy target non-Merfolk creature.",
            ("Game Day", "63", ""), ("Ixalan", "130", "")) with { Protection = CounterProtection.None },
        [BringToTrial] = Create("{2}{W}", 2, [MagicColors.White], MagicCardTypes.Sorcery,
            [PowerAtLeastFour], [new ExileEffect()], "Exile target creature with power 4 or greater.",
            ("Ravnica Allegiance", "5", ""), ("Jumpstart 2022", "160", "")) with { Protection = CounterProtection.None },
        [GhastlyDemise] = Create("{B}", 0, [MagicColors.Black], MagicCardTypes.Instant,
            [SealOfDoomRecipe.NonblackCreatureTarget], [DestroyIfGraveyardMeetsToughness],
            "Destroy target nonblack creature if its toughness is less than or equal to the number of cards in your graveyard.",
            ("Odyssey", "139", ""), ("Commander Legends", "129", "")) with { Protection = CounterProtection.None },
        [PuncturingLight] = Create("{1}{W}", 1, [MagicColors.White], MagicCardTypes.Instant,
            [SmallAttackingOrBlockingCreature], [new DestroyEffect()], "Destroy target attacking or blocking creature with power 3 or less.",
            ("Rise of the Eldrazi", "41", ""), ("Shadows over Innistrad", "35", "")) with { Protection = CounterProtection.None },
        [Crumble] = Create("{G}", 0, [MagicColors.Green], MagicCardTypes.Instant,
            [Artifact], [new DestroyWithLifeGainEffect(DestroyWithLifeGainEffect.Measure.ManaValueForController, noRegeneration: true)],
            "Destroy target artifact. It can't be regenerated. That artifact's controller gains life equal to its converted mana cost.",
            ("Antiquities", "62", ""), ("Fifth Edition", "149", ""), ("Fourth Edition", "123", ""),
            ("Masters Edition IV", "147", ""), ("Revised Edition", "98", "")) with { Protection = CounterProtection.None },
        [Chastise] = Create("{3}{W}", 3, [MagicColors.White], MagicCardTypes.Instant,
            [AttackingCreature], [new DestroyWithLifeGainEffect(DestroyWithLifeGainEffect.Measure.Power, noRegeneration: false)],
            "Destroy target attacking creature. You gain life equal to its power.",
            ("Eighth Edition", "9", ""), ("Judgment", "8", ""), ("Ninth Edition", "9", "")) with { Protection = CounterProtection.None },
        [SeverSoul] = Create("{3}{B}{B}", 3, [MagicColors.Black, MagicColors.Black], MagicCardTypes.Sorcery,
            [CreatureTarget("target nonblack creature", (state, card) => !MagicRules.HasCurrentColor(state, card.Id, "black"))],
            [new DestroyWithLifeGainEffect(DestroyWithLifeGainEffect.Measure.Toughness, noRegeneration: true)],
            "Destroy target nonblack creature. It can't be regenerated. You gain life equal to its toughness.",
            ("Eighth Edition", "162", ""), ("Mercadian Masques", "159", "")) with { Protection = CounterProtection.None },
        [Exile] = Create("{2}{W}", 2, [MagicColors.White], MagicCardTypes.Instant,
            [NonwhiteAttackingCreature], [new ExileWithLifeEffect(new TargetToughness(0))],
            "Exile target nonwhite attacking creature. You gain life equal to its toughness.",
            ("Alliances", "129", ""), ("Classic Sixth Edition", "21", ""), ("Masters Edition", "12", ""),
            ("Vintage Masters", "27", "")) with { Protection = CounterProtection.None },
        [Cryoclasm] = Create("{2}{R}", 2, [MagicColors.Red], MagicCardTypes.Sorcery,
            [new TargetSpec("target Plains or Island", (state, id) => state.Cards.TryGet(id) is { Zone.Kind: ZoneKind.Battlefield } land
                && (MagicRules.HasCurrentLandSubtype(state, land, MagicBasicLands.Plains)
                    || MagicRules.HasCurrentLandSubtype(state, land, MagicBasicLands.Island)))],
            [new DestroyWithCharacteristicFollowupEffect(DestroyWithCharacteristicFollowupEffect.Followup.ThreeDamage)],
            "Destroy target Plains or Island. Cryoclasm deals 3 damage to that land's controller.",
            ("Coldsnap", "79", ""), ("Tenth Edition", "195", "")) with { Protection = CounterProtection.None },
        [ChokingSands] = Create("{1}{B}{B}", 1, [MagicColors.Black, MagicColors.Black], MagicCardTypes.Sorcery,
            [new TargetSpec("target non-Swamp land", (state, id) => state.Cards.TryGet(id) is { Zone.Kind: ZoneKind.Battlefield } land
                && MagicRules.HasCurrentType(state, id, MagicCardTypes.Land)
                && !MagicRules.HasCurrentLandSubtype(state, land, MagicBasicLands.Swamp))],
            [new DestroyWithCharacteristicFollowupEffect(DestroyWithCharacteristicFollowupEffect.Followup.TwoDamageForNonbasic)],
            "Destroy target non-Swamp land. If that land was nonbasic, Choking Sands deals 2 damage to the land's controller.",
            ("Mirage", "11", ""), ("Vintage Masters", "109", "")) with { Protection = CounterProtection.None },
        [WordOfBlasting] = Create("{1}{R}", 1, [MagicColors.Red], MagicCardTypes.Instant,
            [new TargetSpec("target Wall", (state, id) => state.Cards.TryGet(id)?.Zone == ZoneId.Battlefield
                && MagicRules.HasCurrentSubtype(state, id, "Wall"))],
            [new DestroyWithCharacteristicFollowupEffect(DestroyWithCharacteristicFollowupEffect.Followup.ManaValueDamageWithoutRegeneration)],
            "Destroy target Wall. It can't be regenerated. Word of Blasting deals damage equal to that Wall's converted mana cost to the Wall's controller.",
            ("Fifth Edition", "276", ""), ("Ice Age", "224", ""), ("Mercadian Masques", "228", "")) with { Protection = CounterProtection.None },
        [ExtinguishTheLight] = Create("{2}{B}{B}", 2, [MagicColors.Black, MagicColors.Black], MagicCardTypes.Instant,
            [CreatureOrWalker], [new DestroyWithCharacteristicFollowupEffect(DestroyWithCharacteristicFollowupEffect.Followup.LifeForSmallManaValue)],
            "Destroy target creature or planeswalker. If its mana value was 3 or less, you gain 3 life.",
            ("Dominaria United", "94", ""), ("Foundations Jumpstart", "438", "")) with { Protection = CounterProtection.None },
        [BileBlight] = BileBlightProgram(),
        [EchoingDecay] = Create("{1}{B}", 1, [MagicColors.Black], MagicCardTypes.Instant,
            [MagicTargets.Creature], [new SameNameCreatureStatsEffect(-2)],
            "Target creature and all other creatures with the same name as that creature get -2/-2 until end of turn.",
            ("Darksteel", "41", "")) with { Protection = CounterProtection.None },
        [EchoingCourage] = Create("{1}{G}", 1, [MagicColors.Green], MagicCardTypes.Instant,
            [MagicTargets.Creature], [new SameNameCreatureStatsEffect(2)],
            "Target creature and all other creatures with the same name as that creature get +2/+2 until end of turn.",
            ("Darksteel", "74", ""), ("Conspiracy", "161", ""), ("Modern Masters", "143", ""))
            with { Protection = CounterProtection.None },
        [Defenestrate] = Create("{2}{B}", 2, [MagicColors.Black], MagicCardTypes.Instant,
            [CreatureWithoutFlying], [new DestroyEffect()], "Destroy target creature without flying.",
            ("Innistrad: Midnight Hunt", "95", ""), ("Foundations Jumpstart", "420", "")) with { Protection = CounterProtection.None },
        [EpicDownfall] = EpicDownfallProgram(),
        [PillarOfLight] = Create("{2}{W}", 2, [MagicColors.White], MagicCardTypes.Instant,
            [ToughnessAtLeastFour], [new ExileEffect()], "Exile target creature with toughness 4 or greater.",
            ("Magic 2015", "24", "")) with { Protection = CounterProtection.None },
        [ShootDown] = Create("{3}{G}", 3, [MagicColors.Green], MagicCardTypes.Sorcery,
            [ArtifactEnchantmentOrFlyingCreature], [new ExileEffect()], "Exile target artifact, enchantment, or creature with flying.",
            ("The Brothers' War", "190", "")) with { Protection = CounterProtection.None },
        [UrgentExorcism] = Create("{1}{W}", 1, [MagicColors.White], MagicCardTypes.Instant,
            [SpiritOrEnchantment], [new DestroyEffect()], "Destroy target Spirit or enchantment.",
            ("Innistrad", "40", "")) with { Protection = CounterProtection.None },
        [AerialAssault] = Create("{2}{W}", 2, [MagicColors.White], MagicCardTypes.Sorcery,
            [TappedCreature], [new DestroyEffect(), new ChangeLifeEffect(new CountControlledFlyingCreatures())],
            "Destroy target tapped creature. You gain 1 life for each creature you control with flying.",
            ("Core Set 2020", "1", ""), ("Jumpstart", "80", "")) with { Protection = CounterProtection.None },
        [HerosDemise] = Create("{1}{B}", 1, [MagicColors.Black], MagicCardTypes.Instant,
            [LegendaryCreature], [new DestroyEffect()], "Destroy target legendary creature.",
            ("Betrayers of Kamigawa", "68", "")) with { Protection = CounterProtection.None },
        [Asphyxiate] = Create("{1}{B}{B}", 1, [MagicColors.Black, MagicColors.Black], MagicCardTypes.Sorcery,
            [UntappedCreature], [new DestroyEffect()], "Destroy target untapped creature.",
            ("Born of the Gods", "60", "")) with { Protection = CounterProtection.None },
        [ChillToTheBone] = Create("{3}{B}", 3, [MagicColors.Black], MagicCardTypes.Instant,
            [NonsnowCreature], [new DestroyEffect()], "Destroy target nonsnow creature.",
            ("Coldsnap", "52", "")) with { Protection = CounterProtection.None },
        [CausticRain] = Create("{2}{B}{B}", 2, [MagicColors.Black, MagicColors.Black], MagicCardTypes.Sorcery,
            [LandForExile], [new ExileEffect()], "Exile target land.",
            ("Guildpact", "44", "")) with { Protection = CounterProtection.None },
        [Wallop] = Create("{1}{G}", 1, [MagicColors.Green], MagicCardTypes.Sorcery,
            [BlueOrBlackFlier], [new DestroyEffect()], "Destroy target blue or black creature with flying.",
            ("Invasion", "223", "")) with { Protection = CounterProtection.None },
        ["Mutilate"] = Create("{2}{B}{B}", 2, [MagicColors.Black, MagicColors.Black], MagicCardTypes.Sorcery,
            [], [new SwampReductionEffect(allCreatures: true)],
            "All creatures get -1/-1 until end of turn for each Swamp you control.",
            ("Commander 2014", "150", ""), ("Duel Decks Anthology: Garruk vs. Liliana", "55", ""),
            ("Duel Decks: Garruk vs. Liliana", "55", ""), ("Magic 2013", "102", ""), ("Torment", "73", ""),
            ("Warhammer 40,000 Commander", "203", "")) with { Protection = CounterProtection.None },
    };

    internal static bool RequiresTargetLock(ICardAbility ability) => ability.Effects is [SwampDamageLifeEffect]
        or [SwampReductionEffect { AllCreatures: false }]
        or [DestroyWithLifeLossEffect or DestroyWithManaValueLifeLossEffect or DestroyWithToughnessLifeLossEffect]
        or [DestroyWithLifeGainEffect or DestroyWithCharacteristicFollowupEffect]
        or [SameNameCreatureStatsEffect or DestroySameNameEffect]
        or [DamageAndPreventRegenerationEffect]
        || (ability.Effects is [var effect] && ReferenceEquals(effect, DestroyIfGraveyardMeetsToughness))
        || ability.Targets is [var target] && (ReferenceEquals(target, BlockingCreature)
            || ReferenceEquals(target, NonlegendaryCreature) || ReferenceEquals(target, LowManaCreature)
            || ReferenceEquals(target, ArtifactCreatureOrWalker) || ReferenceEquals(target, ArtifactEnchantmentOrWalker)
            || ReferenceEquals(target, NoncreaturePermanent) || ReferenceEquals(target, NonVampireWerewolfZombie)
            || ReferenceEquals(target, PowerAtLeastFour) || ReferenceEquals(target, TotalStatsAtMostFive)
            || ReferenceEquals(target, EitherStatAtLeastFour) || ReferenceEquals(target, PowerAtLeastThree)
            || ReferenceEquals(target, MonocoloredCreature) || ReferenceEquals(target, MonocoloredPermanent)
            || ReferenceEquals(target, NonwhitePermanent) || ReferenceEquals(target, NoncreatureArtifact)
            || ReferenceEquals(target, CreatureWithDefender) || ReferenceEquals(target, CreatureWithHorsemanship)
            || ReferenceEquals(target, ArtifactEnchantmentOrLargeCreature) || ReferenceEquals(target, NonMerfolkCreature)
            || ReferenceEquals(target, SmallAttackingOrBlockingCreature)
            || ReferenceEquals(target, NonwhiteAttackingCreature)
            || ReferenceEquals(target, CreatureWithoutFlying) || ReferenceEquals(target, CreatureManaValueAtLeastThree)
            || ReferenceEquals(target, ToughnessAtLeastFour) || ReferenceEquals(target, ArtifactEnchantmentOrFlyingCreature)
            || ReferenceEquals(target, SpiritOrEnchantment) || ReferenceEquals(target, TappedCreature)
            || ReferenceEquals(target, LegendaryCreature) || ReferenceEquals(target, UntappedCreature)
            || ReferenceEquals(target, NonsnowCreature) || ReferenceEquals(target, LandForExile)
            || ReferenceEquals(target, BlueOrBlackFlier)
            // Keep the existing Long Goodbye snapshot contract while binding newly admitted Eliminate casts.
            || ReferenceEquals(target, SmallCreatureOrWalker) && ability.Id.StartsWith("eliminate|", StringComparison.Ordinal))
        || IsTacticalAdvantageProgram(ability);

    internal static bool IsTacticalAdvantageProgram(ICardAbility ability) =>
        ability.Targets is [var target] && ReferenceEquals(target, OwnBlockingOrBlockedCreature);

    private sealed class SameNameCreatureStatsEffect(int delta) : EffectComponent
    {
        private readonly ModifyStatsEffect _modifier = new(delta, delta, "until end of turn");

        public override string Id => $"same_name_creature_stats:{delta}:until_eot";
        public override string Describe() => $"target creature and creatures sharing its name get {_modifier.Describe()} until end of turn";

        public override void Resolve(EffectContext ctx)
        {
            if (ctx.TargetOrNull(0) is not { Zone.Kind: ZoneKind.Battlefield } target) return;
            var state = ctx.State;
            // A face-down creature has no name, rather than the name of its hidden definition.
            var name = target.IsFaceDown ? null : state.Cards.GetDefinition(target.Id).Name;
            // Fix the group before applying any modifiers. Only the first creature is targeted.
            var recipients = state.Battlefields.Where(card => card.Id == target.Id
                || !string.IsNullOrEmpty(name) && !card.IsFaceDown && state.Cards.GetDefinition(card.Id).Name == name
                    && MagicRules.HasCurrentType(state, card.Id, MagicCardTypes.Creature)).ToArray();
            foreach (var card in recipients) _modifier.ApplyTo(ctx, card);
        }
    }

    private sealed class SwampReductionEffect(bool allCreatures) : EffectComponent
    {
        internal bool AllCreatures { get; } = allCreatures;
        public override string Id => AllCreatures ? "stats:swamps:all:until_eot" : "stats:swamps:target:until_eot";
        public override string Describe() => (AllCreatures ? "all creatures get" : "target creature gets")
            + " -1/-1 until end of turn for each Swamp you control";

        public override void Resolve(EffectContext context)
        {
            var delta = -ControlledSwamps.Amount(context.State, context.Resolution);
            if (delta == 0) return;
            if (AllCreatures) new ModifyAllCreatureStatsEffect(delta, delta).Resolve(context);
            else new ModifyStatsEffect(delta, delta, "until end of turn").Resolve(context);
        }
    }

    private sealed class SwampDamageLifeEffect(bool gainDamageDealt) : EffectComponent
    {
        public override string Id => gainDamageDealt ? "damage:swamps:gain-dealt" : "damage:swamps:gain-count";
        public override string Describe() => "Deal damage equal to the number of Swamps you control, then gain life equal to "
            + (gainDamageDealt ? "the damage dealt" : "that Swamp count");

        public override void Resolve(EffectContext context)
        {
            // X in these effects is neither a cast choice nor a second count after applying damage.
            var swamps = ControlledSwamps.Amount(context.State, context.Resolution);
            var dealt = new DamageTargetEffect(swamps).Deal(context);
            MagicRules.GainDamageLife(context.State, context.Runtime, context.Controller, gainDamageDealt ? dealt : swamps);
        }
    }

    private static bool IsCreatureOrPlaneswalker(MatchState state, CardInstanceId id) =>
        state.Cards.TryGet(id) is { Zone.Kind: ZoneKind.Battlefield }
        && (MagicRules.HasCurrentType(state, id, MagicCardTypes.Creature) || MagicRules.HasCurrentType(state, id, MagicCardTypes.Planeswalker));

    private static TargetSpec CreatureTarget(string description, Func<MatchState, CardInstance, bool> test) =>
        new(description, (state, id) => state.Cards.TryGet(id) is { Zone.Kind: ZoneKind.Battlefield } card
            && MagicRules.HasCurrentType(state, id, MagicCardTypes.Creature) && test(state, card));

    private static bool IsCurrentAttacker(MatchState state, CardInstance card) => card.IsAttacking
        && state.PhaseContext is MagicCombatContext combat && combat.OnAttackingSide(card.Controller)
        && combat.Attackers.Contains(card.Id);

    private static bool HasFlying(MatchState state, CardInstance card) => MagicRules.HasBlockingKeyword(state, card, MagicKeywords.Flying);

    private sealed class CountControlledFlyingCreatures : IDynamicValue
    {
        public int Amount(MatchState state, AbilityResolution resolution) => state.Battlefields.Count(card =>
            card.Controller == resolution.Controller && MagicRules.HasCurrentType(state, card.Id, MagicCardTypes.Creature)
            && HasFlying(state, card));

        public string Describe() => "the number of creatures you control with flying";
    }

    private static bool IsMonocolored(MatchState state, CardInstanceId id) => MagicRules.ProtectionSourceColors(state, id).Count == 1;

    private static bool IsWhiteOrBlue(MatchState state, CardInstanceId id) =>
        MagicRules.HasCurrentColor(state, id, "white") || MagicRules.HasCurrentColor(state, id, "blue");

    private sealed class LithomanticDamage : IDynamicValue
    {
        public int Amount(MatchState state, AbilityResolution resolution) =>
            resolution.Targets is [var target] && IsWhiteOrBlue(state, target) ? 5 : 1;

        public string Describe() => "1 or 5";
    }

    private sealed class FieryImpulseDamage : IDynamicValue
    {
        public int Amount(MatchState state, AbilityResolution resolution) =>
            SpellCards.Amount(state, resolution) >= 2 ? 3 : 2;

        public string Describe() => "2 or 3 with spell mastery";
    }

    private static Program Create(string printedMana, int generic, MagicColors[] colors, string type, ITargetSpec[] targets,
        IEffect[] effects, string instructions, params (string Set, string Number, string Prefix)[] printings) =>
        new(printedMana, new MagicMana.ManaCost(generic, Array.AsReadOnly(colors)), type, Array.AsReadOnly(targets),
            Array.AsReadOnly(effects), printings.ToDictionary(item => (item.Set, item.Number),
                item => item.Prefix.Length == 0 ? instructions : item.Prefix + "$" + instructions));

    private static Program FeedTheSwarmProgram()
    {
        const string subject = "creature or enchantment an opponent controls";
        const string instructions = "Destroy target " + subject + ". You lose life equal to that permanent's ";
        var program = Create("{1}{B}", 1, [MagicColors.Black], MagicCardTypes.Sorcery,
            [new EntryPermanentTargetSpec(subject)], [new DestroyWithManaValueLifeLossEffect()], instructions + "mana value.",
            ("Commander 2021", "144", ""), ("Midnight Hunt Commander", "117", ""), ("Crimson Vow Commander", "129", ""),
            ("Commander Legends: Battle for Baldur's Gate", "752", ""), ("New Capenna Commander", "250", ""),
            ("The Brothers' War Commander", "106", ""), ("Tales of Middle-earth Commander", "200", ""),
            ("Commander Masters", "159", ""), ("Doctor Who", "221", ""), ("The Lost Caverns of Ixalan Commander", "198", ""),
            ("Foundations", "712", ""), ("Duskmourn: House of Horror Commander", "78", ""), ("Tarkir: Dragonstorm Commander", "180", ""),
            ("Avatar: The Last Airbender Eternal", "257", ""), ("Marvel Universe", "16", ""),
            ("The Zeta Set", "41", ""), ("The Zeta Set", "162", ""), ("The Zeta Set", "283", ""));
        var printings = new Dictionary<(string, string), string>(program.Printings)
        {
            [("Zendikar Rising", "102")] = instructions + "converted mana cost.",
        };
        return program with { Protection = CounterProtection.None, Printings = printings };
    }

    private static Program ReanimateProgram()
    {
        const string head = "Put target creature card from a graveyard onto the battlefield under your control. You lose life equal to ";
        var program = Create("{B}", 0, [MagicColors.Black], MagicCardTypes.Sorcery,
            [MagicTargets.CreatureCardInAnyGraveyard], [new ReanimateTargetEffect(MagicTargets.CreatureCardInAnyGraveyard, loseLifeEqualToManaValue: true)],
            head + "its converted mana cost.",
            ("Archenemy", "21", ""), ("Battle Royale Box Set", "57", ""), ("Friday Night Magic", "53", ""),
            ("Premium Deck Series: Graveborn", "15", ""), ("Tempest", "45", ""), ("Tempest Remastered", "112", ""),
            ("Vintage Masters", "136", ""), ("Jumpstart", "270", ""));
        return program with
        {
            Protection = CounterProtection.None,
            Printings = new Dictionary<(string, string), string>(program.Printings)
            {
                [("Tales of Middle-earth Commander", "206")] = head + "its mana value.",
                [("Duskmourn: House of Horror Commander", "155")] = head + "its mana value.",
                [("Final Fantasy Commander", "282")] = head + "its mana value.",
                [("Marvel Universe", "20")] = head + "that card's mana value.",
            },
        };
    }

    private static Program WheelOfFortuneProgram()
    {
        const string text = "Each player discards their hand and draws seven cards.";
        var program = Create("{2}{R}", 2, [MagicColors.Red], MagicCardTypes.Sorcery,
            [], [new HandWheelEffect(HandWheelDraw.Seven)], text,
            ("Limited Edition Alpha", "184", ""), ("Limited Edition Beta", "185", ""),
            ("Masters Edition IV", "140", ""), ("Revised Edition", "184", ""),
            ("Unlimited Edition", "184", ""), ("Vintage Masters", "192", ""));
        return program with
        {
            Protection = CounterProtection.None,
            Printings = new Dictionary<(string, string), string>(program.Printings)
            {
                [("Judge Promo", "54")] = "Each player discards their hand, then draws seven cards.",
            },
        };
    }

    private static Program WindfallProgram()
    {
        const string text = "Each player discards their hand, then draws cards equal to the greatest number of cards a player discarded this way.";
        var program = Create("{2}{U}", 2, [MagicColors.Blue], MagicCardTypes.Sorcery,
            [], [new HandWheelEffect(HandWheelDraw.GreatestDiscarded)], text,
            ("Battle Royale Box Set", "99", ""), ("Commander 2011", "70", ""), ("Urza's Saga", "111", ""), ("Commander 2015", "111", ""),
            ("Commander 2020", "128", ""), ("Kaldheim Commander", "46", ""), ("Commander Masters", "859", ""),
            ("The Lost Caverns of Ixalan Commander", "180", ""), ("The Zeta Set", "33", ""), ("The Zeta Set", "154", ""),
            ("The Zeta Set", "275", ""));
        return program with
        {
            Protection = CounterProtection.None,
            Printings = new Dictionary<(string, string), string>(program.Printings)
            {
                // The catalogue row for Commander 2016 carries this wording; it is kept verbatim as the printing's text.
                [("Commander 2016", "104")] = text.Replace("discarded this way", "discard this way", StringComparison.Ordinal),
            },
        };
    }

    private static Program WhelmingWaveProgram()
    {
        // Born of the Gods prints "Octopuses and Serpents"; the later printings add the serial comma.
        var program = Create("{2}{U}{U}", 2, [MagicColors.Blue, MagicColors.Blue], MagicCardTypes.Sorcery,
            [], [new ReturnAllToHandEffect(ReturnAllGroup.CreaturesExceptKrakenLeviathanOctopusSerpent)],
            "Return all creatures to their owners' hands except for Krakens, Leviathans, Octopuses, and Serpents.",
            ("Duel Decks: Elspeth vs. Kiora", "44", ""), ("Jumpstart", "193", ""), ("Commander Legends", "409", ""));
        return program with
        {
            Protection = CounterProtection.None,
            Printings = new Dictionary<(string, string), string>(program.Printings)
            {
                [("Born of the Gods", "57")] = "Return all creatures to their owners' hands except for Krakens, Leviathans, Octopuses and Serpents.",
            },
        };
    }

    private static Program InquisitionProgram()
    {
        const string text = "Target player reveals their hand. You choose a nonland card from it with converted mana cost 3 or less. That player discards that card.";
        var program = Create("{B}", 0, [MagicColors.Black], MagicCardTypes.Sorcery,
            [new PlayerTargetSpec()], [new HandPickDiscardEffect(HandPickFilter.NonlandManaValueAtMostThree, opponentsOnly: false)], text,
            ("Conspiracy: Take the Crown", "140", ""), ("Rise of the Eldrazi", "115", ""));
        var printings = new Dictionary<(string, string), string>(program.Printings)
        {
            // The bundled Modern Masters 2017 row carries an upstream typo ("for it"); the instruction is identical.
            [("Modern Masters 2017", "75")] = text.Replace("card from it", "card for it", StringComparison.Ordinal),
        };
        return program with { Protection = CounterProtection.None, Printings = printings };
    }

    private static Program BileBlightProgram()
    {
        const string ending = " creatures with the same name as that creature get -3/-3 until end of turn.";
        var program = Create("{B}{B}", 0, [MagicColors.Black, MagicColors.Black], MagicCardTypes.Instant,
            [MagicTargets.Creature], [new SameNameCreatureStatsEffect(-3)], "Target creature and all other" + ending,
            ("Friday Night Magic", "171", ""), ("Warhammer 40,000 Commander", "195", ""));
        var printings = new Dictionary<(string, string), string>(program.Printings)
        {
            [("Born of the Gods", "61")] = "Target creature and all" + ending,
        };
        return program with { Protection = CounterProtection.None, Printings = printings };
    }

    private static Program EpicDownfallProgram()
    {
        var program = Create("{1}{B}", 1, [MagicColors.Black], MagicCardTypes.Sorcery,
            [CreatureManaValueAtLeastThree], [new ExileEffect()], "Exile target creature with mana value 3 or greater.",
            ("Avatar: The Last Airbender", "96", ""));
        var printings = new Dictionary<(string, string), string>(program.Printings)
        {
            [("Throne of Eldraine", "85")] = "Exile target creature with converted mana cost 3 or greater.",
        };
        return program with { Protection = CounterProtection.None, Printings = printings };
    }

    private static Program ManaValueCounterProgram(string printedMana, int generic, string threshold, Func<long, bool> accepts,
        params (string Set, string Number, bool LegacyWording)[] printings)
    {
        var target = new StackTargetSpec($"target spell with mana value {threshold}",
            (state, entry) => MagicRules.StackSpellManaValue(state, entry) is { } value && accepts(value));
        return new Program(printedMana, new MagicMana.ManaCost(generic, Array.AsReadOnly(new[] { MagicColors.Blue })),
            MagicCardTypes.Instant, Array.AsReadOnly<ITargetSpec>([target]), Array.AsReadOnly<IEffect>([new CounterTargetSpellEffect()]),
            printings.ToDictionary(item => (item.Set, item.Number),
                item => $"Counter target spell with {(item.LegacyWording ? "converted mana cost" : "mana value")} {threshold}."))
            with { Protection = CounterProtection.None };
    }

    private static Program CounterFollowupProgram(string printedMana, MagicColors[] colors, StackTargetSpec target,
        CounterSpellWithControllerFollowupEffect effect, string text, params (string Set, string Number, string Text)[] printings)
        => Create(printedMana, 0, colors, MagicCardTypes.Instant, [target], [effect], text, printings)
            with { Protection = CounterProtection.None };

    private static Program RestrictedTaxCounterProgram(string printedMana, int generic, string qualifier, RestrictedCounterTax tax,
        (string Set, string Number, string Text) printing) => Create(printedMana, generic, [MagicColors.Blue], MagicCardTypes.Instant,
            [new StackTargetSpec($"target {qualifier} spell", (state, entry) => !entry.Countered && tax.Accepts(MagicRules.StackSpellTypes(state, entry)))],
            [tax.Effect], FormattableString.Invariant($"Counter target {qualifier} spell unless its controller pays {{{tax.Amount}}}."), printing)
        with { Protection = CounterProtection.None };

    private static Program ExilingCounterProgram(string printedMana, int generic, MagicColors[] colors,
        string target, Func<MatchState, StackEntry, bool> accepts, params (string Set, string Number, string Text)[] printings)
        => Create(printedMana, generic, colors, MagicCardTypes.Instant,
            [new StackTargetSpec(target, accepts)], [new CounterAndExileSpellEffect()],
            $"Counter {target}. If that spell is countered this way, exile it instead of putting it into its owner's graveyard.",
            printings) with { Protection = CounterProtection.None };

    private static Program SwanSongProgram()
    {
        var target = new StackTargetSpec("target enchantment, instant, or sorcery spell", (state, entry) =>
            MagicRules.StackSpellTypes(state, entry) is { } types && types.Any(type =>
                type is MagicCardTypes.Enchantment or MagicCardTypes.Instant or MagicCardTypes.Sorcery));
        var program = CounterFollowupProgram("{U}", [MagicColors.Blue], target,
            CounterSpellWithControllerFollowupEffect.CreateTokens(SwanSongBird.DefinitionId, 1),
            SwanSongCounter + " Its controller creates a 2/2 blue Bird creature token with flying.",
            ("Tales of Middle-earth Commander", "197", ""), ("Edge of Eternities Commander", "46", ""));
        var printings = new Dictionary<(string, string), string>(program.Printings)
        {
            [("Theros", "65")] = SwanSongCounter + " Its controller puts a 2/2 blue Bird creature token with flying onto the battlefield.",
            [("Commander 2016", "98")] = SwanSongCounter + " Its controller creates a 2/2 blue Bird token with flying.",
        };
        return program with { Printings = printings };
    }

    internal static TokenDefinitionSpec? CounterFollowupTokenOf(CardDefinition definition)
    {
        var token = definition.Name switch
        {
            AnOffer => OfferTreasure,
            SwanSong => SwanSongBird,
            SummonersBane => SummonersBaneIllusion,
            _ => null,
        };
        return token is not null && Match(definition) is not null ? token : null;
    }

    internal static bool Knows(string name) => Programs.ContainsKey(name);

    internal static CounterUntapLandsEffect? CounterUntapOf(ICardAbility ability) =>
        ability.Targets is [var target] && ability.Effects is [var counter, CounterUntapLandsEffect untaps]
        && ReferenceEquals(counter, CounterBeforeScry)
        && (ReferenceEquals(target, LiveSpell) && ReferenceEquals(untaps, RewindUntaps)
            || ReferenceEquals(target, LiveNoncreatureSpell) && ReferenceEquals(untaps, UnwindUntaps)) ? untaps : null;

    private static Program RewindProgram()
    {
        var program = Create("{2}{U}{U}", 2, [MagicColors.Blue, MagicColors.Blue], MagicCardTypes.Instant,
            [LiveSpell], [CounterBeforeScry, RewindUntaps], "Counter target spell. Untap up to four lands.",
            ("Eighth Edition", "96", ""), ("Magic 2013", "65", ""), ("Ninth Edition", "94", ""),
            ("Urza's Saga", "93", ""), ("Arena League", "15", ""), ("Core Set 2021", "63", ""));
        var printings = program.Printings.ToDictionary();
        printings[("Modern Masters 2017", "47")] = "Counter target spell. untap up to four lands.";
        return program with { Protection = CounterProtection.None, Printings = printings };
    }

    private static Program? Match(CardDefinition definition) => Programs.TryGetValue(definition.Name, out var program)
        && definition.Types is [var type] && type == program.Type && definition.Keywords.Count == 0
        && definition.PrintedManaCost == program.PrintedMana && definition.ManaValue == program.Price.Value
        && definition.ManaColors.Count == program.Price.Colors.Count
        && definition.ManaColors.Zip(program.Price.Colors).All(pair =>
            pair.First == pair.Second.ToString() || pair.First == pair.Second.Letter().ToString())
        && definition.Stats is { Power: 0, Toughness: 0, Extra.Count: 0 }
        && program.Printings.TryGetValue((definition.SetCode, definition.CollectorNumber), out var text)
        && ((definition.OracleText == text && definition.RulesText == text)
            // Overwhelming Denial reaches the reader with its Surge line already taken off
            // (SpellFieldsOnly): the stripped text is the same printing.
            || (definition.Name == "Overwhelming Denial"
                && definition.OracleText == "Overwhelming Denial can't be countered by spell or abilities.$Counter target spell."
                && definition.RulesText == definition.OracleText))
        && HasPrintingRarity(definition)
        && HasPrintingId(definition) ? program : null;

    private static bool HasPrintingRarity(CardDefinition definition) => definition.Name switch
    {
        FeedTheSwarm => definition.Rarity == (definition.SetCode == "Marvel Universe" ? "M" : "C"),
        CastDown => definition.Rarity == (definition.SetCode == "Double Masters" ? "C" : "U"),
        Smother => definition.Rarity == "U", // Includes the legacy Friday Night Magic row at slot 39.
        Vendetta => definition.Rarity == "C",
        Bedevil => definition.Rarity == "R",
        Fracture or Bramblecrush => definition.Rarity == "U",
        VictimOfNight => definition.Rarity == "C",
        Reprisal => definition.Rarity == (definition.SetCode is "Alliances" or "Masters Edition II" ? "C" : "U"),
        CutDown => definition.Rarity == (definition.SetCode == "The Zeta Set" ? "C" : "U"),
        RepelCalamity or StandUpForYourself or Eliminate => definition.Rarity == "U",
        UltimatePrice or Saltblast => definition.Rarity == "U",
        VanishingVerse => definition.Rarity == "R",
        ClearAPath or Crush => definition.Rarity == "C",
        TripWire => definition.Rarity == (definition.SetCode == "Masters Edition III" ? "C" : "U"),
        MakeYourMove or BringToTrial or GhastlyDemise or PuncturingLight => definition.Rarity == "C",
        WalkThePlank => definition.Rarity == "U",
        Crumble => definition.Rarity == (definition.SetCode is "Antiquities" or "Masters Edition IV" ? "C" : "U"),
        Chastise => definition.Rarity == "U",
        SeverSoul => definition.Rarity == (definition.SetCode == "Mercadian Masques" ? "C" : "U"),
        Exile => definition.Rarity == (definition.SetCode is "Alliances" or "Classic Sixth Edition" ? "R" : "C"),
        BileBlight => definition.Rarity == "U",
        EchoingDecay or EchoingCourage => definition.Rarity == "C",
        Defenestrate or PillarOfLight or ShootDown or UrgentExorcism or AerialAssault => definition.Rarity == "C",
        HerosDemise => definition.Rarity == "R",
        Asphyxiate or ChillToTheBone => definition.Rarity == "C",
        CausticRain or Wallop => definition.Rarity == "U",
        EpicDownfall => definition.Rarity == "U",
        DisdainfulStroke => definition.Rarity == (definition.SetCode is "Friday Night Magic" or "Wilds of Eldraine" ? "U" : "C"),
        Thoughtbind => definition.Rarity == "C",
        SpellSnare or MinorMisstep or SternScolding => definition.Rarity == "U",
        AnOffer => definition.Rarity == (definition.SetCode == "The Zeta Set" ? "C" : "U"),
        Shatterstorm => definition.Rarity == (definition.SetCode switch
        {
            "Antiquities" or "Classic Sixth Edition" => "R",
            "Masterpiece Series Amonkhet" => "Special",
            _ => "U",
        }),
        WindsOfRath or PlagueWind or RetributionOfTheMeek => definition.Rarity == "R",
        Perish => definition.Rarity == "U",
        FightToTheDeath => definition.Rarity == (definition.SetCode == "Marvel Universe" ? "M" : "R"),
        BlindingLight => definition.Rarity == (definition.SetCode is "Portal" or "Starter 1999" ? "R" : "U"),
        Deluge or Sleep => definition.Rarity == "U",
        MaelstromPulse => definition.Rarity == (definition.SetCode == "Masterpiece Series Amonkhet" ? "Special" : "R"),
        Duress => definition.Rarity == (definition.SetCode == "Friday Night Magic" ? "U" : "C"),
        Coercion => definition.Rarity == (definition.SetCode is "Portal Second Age" or "Portal Three Kingdoms" or "Starter 1999" ? "U" : "C"),
        FellTheMighty => definition.Rarity == "R",
        Windfall or DarkDeal or SecretRendezvous or SuddenImpact => definition.Rarity == "U",
        VolcanicFallout => definition.Rarity == (definition.SetCode == "Magic Player Rewards" ? "Special" : "U"),
        Sunlance or CripplingChill or RunAmok or SarkhansRage => definition.Rarity == "C",
        SnakeskinVeil => definition.Rarity == (definition.SetCode == "Foundations" ? "U" : "C"),
        TakeUpTheShield => definition.Rarity == "C",
        DiabolicEdict => definition.Rarity == (definition.SetCode == "Masterpiece Series Amonkhet" ? "Special" : "C"),
        InnocentBlood => definition.Rarity == "C",
        Reanimate => definition.Rarity == definition.SetCode switch
        {
            "Jumpstart" or "Tales of Middle-earth Commander" or "Duskmourn: House of Horror Commander" or "Final Fantasy Commander" => "R",
            "Marvel Universe" => "M",
            _ => "U",
        },
        HymnOfRebirth or Restore => definition.Rarity == "U",
        BeaconOfUnrest or BeaconOfDestruction or BeaconOfImmortality => definition.Rarity == "R",
        ImpeccableTiming or VinesOfTheRecluse or VaporSnag or TolarianWinds => definition.Rarity == "C",
        Whipflare => definition.Rarity == "U",
        BlessedReversal or WaveOfReckoning => definition.Rarity == "R",
        CemeteryRecruitment => definition.Rarity == "C",
        LivingDeath => definition.Rarity == (definition.SetCode is "From the Vault: Annihilation" or "Tempest Remastered"
            or "Duskmourn: House of Horror Commander" ? "M" : "R"),
        RiseOfTheDarkRealms or ReturnToTheLightRealms => definition.Rarity == "M",
        AshenPowder => definition.Rarity == "R",
        BarterInBlood => definition.Rarity == "U",
        CruelEdict => definition.Rarity == definition.SetCode switch { "Magic Player Rewards" => "Special", "Portal Second Age" => "C", _ => "U" },
        Timetwister => definition.Rarity == (definition.SetCode == "Vintage Masters" ? "Bonus" : "R"),
        WindsOfChange => definition.Rarity == definition.SetCode switch { "Masters Edition" or "Legends" => "U", "Marvel Universe" => "M", _ => "R" },
        Reminisce => definition.Rarity == "U",
        Squall => definition.Rarity == (definition.SetCode == "Masters Edition IV" ? "U" : "C"),
        EarlyHarvest => definition.Rarity == "R",
        PriceOfProgress => definition.Rarity == (definition.SetCode == "The Zeta Set" ? "C" : "U"),
        HurkylsRecall => definition.Rarity == "R",
        WheelOfFortune => definition.Rarity == (definition.SetCode == "Vintage Masters" ? "M" : "R"),
        Fumigate or DeadlyTempest => definition.Rarity == "R",
        RighteousFury => definition.Rarity == (definition.SetCode == "Marvel Universe" ? "M" : "R"),
        Evacuation => definition.Rarity == "R",
        Aetherize => definition.Rarity == "U",
        WhelmingWave => definition.Rarity == "R",
        Upheaval => definition.Rarity == (definition.SetCode is "Vintage Masters" or "From the Vault: Annihilation" ? "M" : "R"),
        ActOfTreason => definition.Rarity == (definition.SetCode == "Magic 2010" ? "U" : "C"),
        Threaten => definition.Rarity == "U",
        RayOfCommand => definition.Rarity == (definition.SetCode == "Masters Edition II" ? "U" : "C"),
        CaughtRedHanded => definition.Rarity == "U",
        Thoughtseize => definition.Rarity == (definition.SetCode == "Masterpiece Series Amonkhet" ? "Special" : "R"),
        InquisitionOfKozilek => definition.Rarity == (definition.SetCode == "Conspiracy: Take the Crown" ? "R" : "U"),
        Distress => definition.Rarity == "C",
        Despise => definition.Rarity == "U",
        Condemn => definition.Rarity == (definition.SetCode == "Magic Player Rewards" ? "Special" : "U"),
        MetalFatigue or DramaticReversal => definition.Rarity == "C",
        SwanSong => definition.Rarity == "R",
        PsychicBarrier => definition.Rarity == "C",
        Dissipate or Dissolve or Remand => definition.Rarity == "U",
        Rewind => definition.Rarity == (definition.SetCode is "Urza's Saga" or "Arena League" or "Modern Masters 2017" ? "C" : "U"),
        MemoryDrain or NoEscape or MemoryLapse or Unwind => definition.Rarity == "C",
        DenyExistence or DenyTheDivine => definition.Rarity == "C",
        Liquify => definition.Rarity == "C",
        SummonersBane or PreciseRedaction => definition.Rarity == "U",
        Miscast => definition.Rarity == "U",
        ScatterRay or SpectralInterference => definition.Rarity == "C",
        Cryoclasm or WordOfBlasting => definition.Rarity == "U",
        ChokingSands or ExtinguishTheLight => definition.Rarity == "C",
        Incinerate => definition.Rarity == (definition.SetCode == "Magic Player Rewards" ? "Special" : "C"),
        _ => true,
    };

    private static bool HasPrintingId(CardDefinition definition)
    {
        var baseId = XmageCard.Slug(definition.Name) + "|" + XmageCard.Slug(definition.SetCode);
        // Reprints within an edition keep the IDs assigned by the bundled row order.
        var suffix = (definition.Name, definition.SetCode, definition.CollectorNumber) switch
        {
            ("Withering Torment", "Duskmourn: House of Horror", "313") => "#1",
            (Bedevil, "Marvel Super Heroes Commander", "393") => "#1",
            (Fracture, "Strixhaven: School of Mages", "378") => "#1",
            (Thoughtseize, "Double Masters", "344") => "#1",
            (Duress, "The Zeta Set", "161") => "#1",
            (Duress, "The Zeta Set", "282") => "#2",
            (CutDown, "The Zeta Set", "158") => "#1",
            (CutDown, "The Zeta Set", "279") => "#2",
            (Eliminate, "Core Set 2021", "395") => "#1",
            (VanishingVerse, "Strixhaven: School of Mages", "354") => "#1",
            (FeedTheSwarm, "The Zeta Set", "162") => "#1",
            (FeedTheSwarm, "The Zeta Set", "283") => "#2",
            (SecretRendezvous, "Final Fantasy Commander", "218") => "#1",
            (SecretRendezvous, "Final Fantasy Commander", "219") => "#2",
            (SecretRendezvous, "Final Fantasy Commander", "253") => "#3",
            (PriceOfProgress, "The Zeta Set", "186") => "#1",
            (PriceOfProgress, "The Zeta Set", "307") => "#2",
            (ReturnToTheLightRealms, "Reality Fracture", "323") => "#1",
            (ReturnToTheLightRealms, "Reality Fracture", "440") => "#2",
            (ReturnToTheLightRealms, "Reality Fracture", "451") => "#3",
            (RunAmok, "Avatar: The Last Airbender Eternal", "284") => "#1",
            (TakeUpTheShield, "Marvel Super Heroes", "348") => "#1",
            (Windfall, "The Zeta Set", "154") => "#1",
            (Windfall, "The Zeta Set", "275") => "#2",
            (AnOffer, "The Zeta Set", "148") => "#1",
            (AnOffer, "The Zeta Set", "269") => "#2",
            (PreciseRedaction, "Reality Fracture", "362") => "#1",
            (MemoryLapse, "Homelands", "41") => "#1",
            _ => "",
        };
        return definition.Id == baseId + suffix;
    }

    internal static ICardAbility? ReadSpell(CardDefinition definition) => Match(definition) is { } program
        ? new ActivatedAbility(definition.Id + ":spell", "Cast " + definition.Name,
            [new MagicManaCost(program.Price)], program.Targets, program.Effects,
            // The stripped Overwhelming Denial spelling carries the full printed text.
            program.Printings.TryGetValue((definition.SetCode, definition.CollectorNumber), out var fullText) ? fullText : definition.OracleText)
        : null;

    private static bool IsProgram(CardDefinition definition, ICardAbility? ability, Program program) =>
        ability is ActivatedAbility { IsManaAbility: false, Activation.Count: 0 } spell
        && spell.Id == definition.Id + ":spell" && spell.Text == definition.OracleText
        && spell.Targets.SequenceEqual(program.Targets, ReferenceEqualityComparer.Instance)
        && spell.Effects.SequenceEqual(program.Effects, ReferenceEqualityComparer.Instance)
        && spell.Costs is [MagicManaCost cost] && MatchesPrice(cost.Cost, program.Price);

    internal static bool Accept(MagicCardPool pool, CardDefinition definition) => Match(definition) is { } program
        && IsProgram(definition, pool.SpellEntryOf(definition.Id), program)
        && pool.GetTargetSpecs(definition).SequenceEqual(program.Targets, ReferenceEqualityComparer.Instance)
        && MatchesPrice(pool.GetManaCost(definition), program.Price)
        && pool.GetAbilities(definition).Count == 0 && MagicCardPool.StaticEffectsOf(definition).Count == 0;

    // CR 101.2 and 701.6: this restriction prevents the counter action, not its announcement or target selection.
    internal static bool PreventsCounter(MatchState state, StackEntry entry)
    {
        if (entry.Kind != StackItemKind.Spell
            || state.Cards.TryGet(entry.SourceCard) is not { Zone.Kind: ZoneKind.Stack, IsFaceDown: false }) return false;
        var definition = state.Cards.GetDefinition(entry.SourceCard);
        var resolution = entry.Resolution;
        if (VariableDamageSpellRecipe.PreventsCounter(definition, resolution.Ability, resolution.ChosenModes)
            || VariableEntryCreatureRecipe.PreventsCounter(definition, resolution.Ability)
            || UncounterableSentence.Of(definition)
            || UncounterableSentence.ProtectedByPermanent(state, definition, entry.Controller)
            // Mana with a spend rider paid for this spell (Cavern of Souls, Boseiju).
            || SpendManaRider.PreventsCounter(
                SpentManaEntry.RecordedRestrictions(state.Cards.Get(entry.SourceCard)), definition)) return true;
        return Match(definition) is { } program && IsProgram(definition, resolution.Ability, program)
            && (program.Protection == CounterProtection.Always
                || program.Protection == CounterProtection.SpellMastery && SpellCards.Amount(state, resolution) >= 2);
    }

    // A later graveyard cannot prove whether a past counter attempt was protected by spell mastery.
    internal static bool IsUncounterableProgram(CardDefinition definition, ICardAbility? ability) =>
        Match(definition) is { Protection: CounterProtection.Always } program && IsProgram(definition, ability, program);

    internal static bool IsRegisteredProgram(CardDefinition definition, ICardAbility? ability) =>
        Match(definition) is { } program && IsProgram(definition, ability, program);

    internal static bool IsDarkDabblingProgram(ICardAbility ability) => ability.Id == DarkDabblingSpellId
        && ability.Targets is [var target] && ReferenceEquals(target, MagicTargets.Creature)
        && ability.Effects.SequenceEqual(Programs[DarkDabbling].Effects, ReferenceEqualityComparer.Instance);

    internal static bool HasPrintedTargets(ICardAbility ability, IReadOnlyList<CardInstanceId>? cards,
        IReadOnlyList<StackItemId>? stack, IReadOnlyList<PlayerId>? players) => ability.Targets switch
        {
            [] => cards is { Count: 0 } && stack is { Count: 0 } && players is { Count: 0 },
            [TargetSpec or EntryPermanentTargetSpec] => cards is { Count: 1 } && stack is { Count: 0 } && players is { Count: 0 },
            [StackTargetSpec] => cards is { Count: 0 } && stack is { Count: 1 } && players is { Count: 0 },
            [PlayerTargetSpec] => cards is { Count: 0 } && stack is { Count: 0 } && players is { Count: 1 },
            [DamageTargetSpec] => stack is { Count: 0 } && ((cards is { Count: 1 } && players is { Count: 0 })
                || (cards is { Count: 0 } && players is { Count: 1 })),
            _ => false,
        };

    private static bool MatchesPrice(MagicMana.ManaCost actual, MagicMana.ManaCost expected) =>
        actual.Value == expected.Value && actual.Colors.SequenceEqual(expected.Colors);
}
