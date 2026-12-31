// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Text.RegularExpressions;
using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>
/// Reads a card's printed rules text and builds the abilities the engine can run.
/// </summary>
/// <remarks>
/// <para>
/// This is the step that turns 65,706 metadata rows into cards that do something. It works from the
/// printed text, not from a per-card table: one rule for "a tap ability that adds one mana" covers
/// every land in the game and every card printed after it, and a table would have to be maintained
/// against every new set.
/// </para>
/// <para>
/// <b>It is a partial interpreter, and the gaps are deliberate and visible.</b> A pattern it cannot
/// read produces no ability rather than a wrong one, and the card is reported through
/// <see cref="OracleInterpreter.Report"/>. A card that is silently broken is worse than a card that
/// is honestly absent: one of them a player discovers mid-match.
/// </para>
/// <para>
/// What it reads today: the basic and dual land mana abilities, "{T}: Add one mana of any colour",
/// and mana abilities on non-lands. That is the smallest slice that makes a deck built from the
/// catalogue actually castable, because a deck cannot play anything until it has lands that produce
/// mana.
/// </para>
/// </remarks>
public static partial class OracleInterpreter
{
    /// <summary>The simple tap ability: "{T}: Add {G}." — with or without the outer parentheses.</summary>
    /// <remarks>
    /// <para>
    /// The colour list may hold several symbols, because a card that produces two for one tap is
    /// printed the same way as a card that produces one: "{T}: Add {C}{C}." on Sol Ring. Accepting
    /// exactly one symbol made the most played card in a Commander deck produce nothing, because the
    /// rule said one and the sheet said two.
    /// </para>
    /// <para>
    /// The optional "{N}, " in front is an artifact's own cost - Rakdos Signet prints "{1}, {T}: Add
    /// {B}{R}." and Orb of the Deep prints "{2}, {T}: Add {U}{U}". The symbols themselves are the
    /// same list the land form prints, so the two spellings of the same ability are read by one
    /// pattern rather than by two that have to agree.
    /// </para>
    /// </remarks>
    [GeneratedRegex(@"^\(?\s*(?:\{[0-9]+\},\s*)?(?:\{T\}|\{tap\}):\s*Add\s+(?<colors>\{[WUBRGC]\}(?:\{[WUBRGC]\})*)\.?\s*\)?$", RegexOptions.IgnoreCase)]
    private static partial Regex SimpleManaAbility();

    /// <summary>
    /// "{T}: Add {U}, {B}, or {R}." — one mana of one of several colours, chosen (CR 107.2).
    /// </summary>
    /// <remarks>
    /// A choice, not a fixed production. Crumbling Necropolis prints three symbols joined by commas
    /// and "or", and reading that as three mana would make the land strictly better than the card:
    /// a fixed production would be a card that says "add {U}{B}{R}", which is a different land and
    /// not one anybody prints. The list is the set of options, and one tap produces one of them.
    /// </remarks>
    /// <remarks>
    /// <para>
    /// A comma is required after the first symbol, which is what keeps a dual land out: "{U} or {B}"
    /// has no comma and is matched by its own pattern, while "{U}, {B}, or {R}" has two.
    /// </para>
    /// <para>
    /// The last symbol is inside the group, not after it. Leaving it out read "{U}, {B}" off a card
    /// that prints three, which is a land that offers two colours and cannot make the third - a card
    /// the engine believes it has read and a player loses a game to, because the land silently never
    /// produces what it was picked for.
    /// </para>
    /// </remarks>
    [GeneratedRegex(@"^\(?\s*(?:\{[0-9]+\},\s*)?(?:\{T\}|\{tap\}):\s*Add\s+(?<colors>\{[WUBRGC]\}\s*,\s*\{[WUBRGC]\}(?:\s*,\s*\{[WUBRGC]\})*\s*,?\s*or\s+\{[WUBRGC]\})\.?\s*\)?$", RegexOptions.IgnoreCase)]
    private static partial Regex ChoiceManaAbility();

    /// <summary>One mana symbol with its braces: "{G}".</summary>
    [GeneratedRegex(@"\{(?<symbol>[WUBRGC])\}", RegexOptions.IgnoreCase)]
    private static partial Regex ManaSymbol();

    /// <summary>
    /// "Each creature gets +1/+1 for each other creature on the battlefield that shares at least one
    /// creature type with it" - a bonus for every creature on the board, counted from the board.
    /// </summary>
    /// <remarks>
    /// Anchored on "each creature" and "creature type" together, because either alone matches cards
    /// that are not this: "creatures you control get +1/+1" is a different sentence about a
    /// different set, and "creature type" also appears in a card that names one type to choose.
    /// </remarks>
    [GeneratedRegex(
        @"^Each creature gets \+(?<amount>\d+)/\+(?<amount2>\d+) for each other creature on the battlefield that shares at least one creature type with it\.?$",
        RegexOptions.IgnoreCase)]
    private static partial Regex SharedCreatureTypeStat();

    /// <summary>
    /// "Activate this ability only if you control five or more lands", in either number style.
    /// </summary>
    /// <remarks>
    /// Both styles because the file prints both: Temple of the False God spells the number out, and
    /// the cards that say "{4} or more" print a numeral. Anchored on "activate this ability only if"
    /// rather than on "only if", which also appears in effect text where it is a different sentence
    /// with a different meaning.
    /// </remarks>
    [GeneratedRegex(
        @"Activate this ability only if\s+(?:you|the player)?\s*control\s+(?<lands>\w+)\s+or more lands",
        RegexOptions.IgnoreCase)]
    private static partial Regex ActivationLimit();

    /// <summary>"Activate (?:this ability )?only if you created a token this turn." (Idol of Oblivion).</summary>
    [GeneratedRegex(@"Activate (?:this ability )?only if\s+you created a token this turn", RegexOptions.IgnoreCase)]
    private static partial Regex CreatedTokenActivationLimit();

    /// <summary>A land that adds one mana of any one colour, in either wording.</summary>
    [GeneratedRegex(@"^\(?\s*(?:\{[1-9][0-9]{0,8}\},\s*)?\{(?:T|tap)\}:\s*Add one mana of any (?:one )?colou?r\.?\s*\)?$", RegexOptions.IgnoreCase)]
    private static partial Regex AnyColorAbility();

    [GeneratedRegex(@"\A\{(?:T|tap)\}:\s*Add three mana of any one colou?r\.\z", RegexOptions.IgnoreCase)]
    private static partial Regex ThreeManaOneColorAbility();

    // "{T}: Add two mana of any one color." / "{1}, {T}: Add four mana of any one color.": N mana of one chosen color.
    [GeneratedRegex(@"\A(?:\{[1-9]\},\s*)?\{(?:T|tap)\}:\s*Add (?<n>two|four|five|six) mana of any one colou?r\.\z", RegexOptions.IgnoreCase)]
    private static partial Regex ManyManaOneColorAbility();

    // "{T}, Sacrifice this artifact: Add two mana of any one color." (Alchemist's Talent grant to Treasures).
    [GeneratedRegex(@"\A(?<cost>.+?): Add (?<n>two|three|four) mana of any one colou?r\.\z", RegexOptions.IgnoreCase)]
    private static partial Regex SacrificeAnyManaAbility();

    [GeneratedRegex(@"^\{(?:T|tap)\}:\s*Add one mana of any colou?r in your commander['’]s colou?r identity\.$", RegexOptions.IgnoreCase)]
    private static partial Regex CommanderIdentityManaAbility();

    // Path of Ancestry: the identity tap ability plus its spent-mana rider sentence in one field.
    [GeneratedRegex(@"^(?<head>(?:\{(?:T|tap)\}|T|tap):\s*Add one mana of any colou?r in your commander['’]s colou?r identity\.) When that mana is spent to cast a creature spell that shares a creature type with your commander, scry 1\.$", RegexOptions.IgnoreCase)]
    private static partial Regex PathRiderSplit();

    // Opal Palace: "{1}, {T}: Add one mana of any color in your commander's color identity. If you spend this mana to cast your commander, it enters the battlefield with a number of additional +1/+1 counters on it equal to the number of times it's been cast from the command zone this game."
    [GeneratedRegex(@"^\{(?<cost>\d{1,2})\}, \{(?:T|tap)\}:\s*Add one mana of any colou?r in your commander['’]s colou?r identity\. If you spend this mana to cast your commander, it enters the battlefield with a number of (?:additional )?\+1/\+1 counters on it equal to the number of times it['’]s been cast from the command zone this game\.$", RegexOptions.IgnoreCase)]
    private static partial Regex OpalManaAbility();

    /// <summary>"{T}: Add {W} or {U}." — a dual land, with or without the outer parentheses.</summary>
    /// <remarks>
    /// The parentheses are a reminder-mark convention, not part of the ability: Hallowed Fountain
    /// prints "({T}: Add {W} or {U}.)" because it has text after the mana ability, and Morphic Pool
    /// prints "{T}: Add {U} or {B}." because it does not. Requiring them made the unparenthesised
    /// half of the two-colour lands produce nothing - Morphic Pool, Luxury Suite and Spire Garden,
    /// 42 deck occurrences between them, entering tapped and never giving a mana.
    /// </remarks>
    /// <remarks>
    /// Both the "{T}" and the "{tap}" spelling, because xmage's catalogue prints both for the same
    /// ability: Hallowed Fountain's row says "{tap}" where Morphic Pool's says "{T}". They are the
    /// same word in xmage's own vocabulary, and a reader that knows only one of them reads half the
    /// two-colour lands as having no mana ability at all.
    /// </remarks>
    [GeneratedRegex(@"^\(?\s*\{(?:T|tap)\}:\s*Add\s+\{(?<a>[WUBRGC])\}\s+or\s+\{(?<b>[WUBRGC])\}\.?\s*\)?$", RegexOptions.IgnoreCase)]
    private static partial Regex TwoColorAbility();


    /// <summary>A land's own non-mana ability: it starts by tapping.</summary>
    [GeneratedRegex(@"^(?:\{T\}|\{tap\}):\s+.+$", RegexOptions.IgnoreCase)]
    private static partial Regex LandUtilityAbility();

    [GeneratedRegex(@"^\{(?:T|tap)\}:\s*Untap target attacking creature\.\s*Prevent all combat damage that would be dealt to and dealt by that creature this turn\.?$", RegexOptions.IgnoreCase)]
    private static partial Regex MazeCombatPreventionAbility();

    [GeneratedRegex(@"^\{(?:T|tap)\}:\s*Untap target attacking creature an opponent controls and remove it from combat\.?$", RegexOptions.IgnoreCase)]
    private static partial Regex UntapAndRemoveAttackerAbility();

    /// <summary>"Nantuko Shade gets +1/+1 until end of turn." behind an activation cost.</summary>
    /// <remarks>
    /// Both numbers are read separately: "+1/+0" (Storm Shaman, Flame Spirit) is as common as "+1/+1"
    /// and is a different card, so a shared single amount would either refuse those rows or pump the
    /// toughness the card does not print. A pair of zeros is refused.
    /// </remarks>
    [GeneratedRegex(@"^(?<name>[^$]+?) (?:gets|gains) (?<power>[+-]?\d+)/(?<toughness>[+-]?\d+) until end of turn\.$", RegexOptions.IgnoreCase)]
    private static partial Regex SourceStatsPump();

    /// <summary>Anything after an ability, so a multi-ability text can be split.</summary>
    [GeneratedRegex(@"\$(?<next>.*)", RegexOptions.None)]
    private static partial Regex AbilitySeparator();

    /// <summary>What a read produced: the abilities, and what could not be read.</summary>
    /// <param name="Abilities">Built and runnable.</param>
    /// <param name="Unreadable">Printed text this interpreter does not implement, verbatim.</param>
    /// <param name="Keywords">Keywords the engine honours, in its own spelling.</param>
    public readonly record struct Result(
        IReadOnlyList<ICardAbility> Abilities,
        IReadOnlyList<string> Unreadable,
        IReadOnlyList<string> Keywords);

    /// <summary>
    /// Reads one card's text into abilities.
    /// </summary>
    /// <param name="card">The parsed catalogue row, not the definition: the text still has xmage's packing.</param>
    /// <returns>What was understood, and what was not.</returns>
    public static Result Read(XmageCard card)
    {
        // One half of an Adventure or Omen card: the other half cannot be cast from this card, so none of its text is
        // performed (DeckAuditor reports the printing as unimplemented). A land half is the exception:
        // it is played from exile as a land (CR 715.3e), so its land abilities read normally.
        if (card.OracleText.Trim().Length > 0 && BundledMagicCatalogue.HasSeparateHalf(card.SetName, card.CollectorNumber)
            && !card.Types.Contains(MagicCardTypes.Land, StringComparer.OrdinalIgnoreCase)
            && !Adventure.IsAdventurer(card.Name, card.Types, card.SetName, card.CollectorNumber)
            && !ModalDoubleFaced.IsFace(card.Name, card.SetName, card.CollectorNumber)
            && !Transforming.IsFace(card.Name, card.SetName, card.CollectorNumber))
            return new([], [card.OracleText], []);
        var read = ReadAbilities(card);
        return read with { Abilities = DistinctActivationIds(read.Abilities) };
    }

    /// <summary>
    /// Two printed activations that the shared reader both named "&lt;id&gt;:ability" (Kavu Glider's pump and its flying) were
    /// one ability to the rules: activation looks an ability up by id, so the second one was validated and resolved as the
    /// first. The first occurrence keeps its id (saved matches name it); each later one becomes "&lt;id&gt;#2", "&lt;id&gt;#3".
    /// </summary>
    private static IReadOnlyList<ICardAbility> DistinctActivationIds(IReadOnlyList<ICardAbility> abilities)
    {
        var seen = new Dictionary<string, int>(StringComparer.Ordinal);
        List<ICardAbility>? distinct = null;
        for (var i = 0; i < abilities.Count; i++)
        {
            if (abilities[i] is not ActivatedAbility activation) continue;
            var occurrence = seen.TryGetValue(activation.Id, out var count) ? count + 1 : 1;
            seen[activation.Id] = occurrence;
            if (occurrence == 1) continue;
            distinct ??= abilities.ToList();
            distinct[i] = new ActivatedAbility(FormattableString.Invariant($"{activation.Id}#{occurrence}"), activation.Name,
                activation.Costs, activation.Targets, activation.Effects, activation.Text, activation.CanActivateOnSelf,
                activation.Activation, activation.IsManaAbility);
        }
        return distinct ?? abilities;
    }

    private static Result ReadAbilities(XmageCard card)
    {
        ArgumentNullException.ThrowIfNull(card);

        var unreadable = new List<string>();
        var abilities = new List<ICardAbility>();
        var keywords = new List<string>();
        var text = XmageLegacyOracleCorrections.For(card) ?? card.OracleText;

        if (card.Name == DarksteelForgeRecipe.Name)
            return DarksteelForgeRecipe.Read(card, text);
        if (TheHiveRecipe.IsCandidate(card.Name, card.SetName))
            return TheHiveRecipe.Read(card);
        if (card.Name == NevinyrralsDiskRecipe.Name)
            return NevinyrralsDiskRecipe.Read(card);
        if (FearAuraRecipe.ReadOracle(card) is { } fear)
            return fear;
        if (SwampCreatureStatsRecipe.Knows(card.Name))
            return SwampCreatureStatsRecipe.ReadOracle(card);
        if (CorpseAugurRecipe.Matches(card))
            return CorpseAugurRecipe.ReadOracle(card);
        if (DoomsdayRecipe.Matches(card))
            return DoomsdayRecipe.ReadOracle(card);
        if (PlagueRatsRecipe.IsCandidate(card.Name, card.SetName))
            return PlagueRatsRecipe.Read(card);
        if (KeldonWarlordRecipe.IsCandidate(card.Name, card.SetName))
            return KeldonWarlordRecipe.Read(card);
        if (InstillEnergyRecipe.IsCandidate(card.Name, card.SetName))
            return InstillEnergyRecipe.Read(card);
        if (MeekstoneRecipe.IsCandidate(card.Name, card.SetName))
            return MeekstoneRecipe.ReadOracle(card);
        if (CountedAuraRecipe.HandlesOracle(card))
            return CountedAuraRecipe.ReadOracle(card);
        if (AnimateWallRecipe.HandlesOracle(card))
            return AnimateWallRecipe.ReadOracle(card);
        if (AnimateArtifactRecipe.HandlesOracle(card))
            return AnimateArtifactRecipe.ReadOracle(card);
        if (WardRecipe.ReadOracle(card) is { } ward)
            return ward;
        if (BlessingRecipe.ReadOracle(card) is { } blessing)
            return blessing;
        if (AnimateDeadRecipe.HandlesOracle(card))
            return AnimateDeadRecipe.ReadOracle(card);
        if (BurrowingRecipe.ReadOracle(card) is { } burrowing)
            return burrowing;
        if (CreatureEntryCountDrawRecipe.Knows(card.Name))
            return CreatureEntryCountDrawRecipe.ReadOracle(card);
        if (BraingeyserRecipe.ReadOracle(card) is { } braingeyser)
            return braingeyser;
        if (SpellBlastRecipe.IsCandidate(card.Name, card.SetName))
            return SpellBlastRecipe.ReadOracle(card);
        if (StreamOfLifeRecipe.ReadOracle(card) is { } streamOfLife)
            return streamOfLife;
        if (HowlFromBeyondRecipe.ReadsOracle(card))
            return new([], [], []);
        if (VariableEntryCreatureRecipe.Knows(card.Name) && card.Name != VariableEntryCreatureRecipe.Stumpsquall)
            return VariableEntryCreatureRecipe.ReadOracle(card);
        if (card.Name == BrackishBlunderRecipe.Name)
            return BrackishBlunderRecipe.ReadOracle(card);
        if (card.Name == DivertDisasterRecipe.Name)
            return DivertDisasterRecipe.ReadOracle(card);
        if (FixedDeathTokenRecipe.Knows(card.Name))
            return FixedDeathTokenRecipe.Read(card);
        if (SmallCreatureReanimationRecipe.Knows(card.Name))
            return SmallCreatureReanimationRecipe.Read(card);
        if (RaidEntryRecipe.Knows(card.Name))
            return RaidEntryRecipe.Read(card);
        if (OpponentDiscardEntryRecipe.Knows(card.Name))
            return OpponentDiscardEntryRecipe.Read(card);
        if (ArtifactEntryGraveyardDrawRecipe.Knows(card.Name))
            return ArtifactEntryGraveyardDrawRecipe.Read(card);
        if (FoodDrawArtifactRecipe.Knows(card.Name))
            return FoodDrawArtifactRecipe.Read(card);
        if (ScrySacrificeArtifactRecipe.Knows(card.Name))
            return ScrySacrificeArtifactRecipe.Read(card);
        if (card.Name == MyrIncubatorRecipe.Name)
            return MyrIncubatorRecipe.Read(card);
        if (card.Name == VoyagerStaffRecipe.Name)
            return VoyagerStaffRecipe.Read(card);
        if (card.Name == OriqLoremageRecipe.Name)
            return OriqLoremageRecipe.Read(card);
        if (card.Name == VileEntomberRecipe.Name)
            return VileEntomberRecipe.Read(card);
        if (card.Name == DisciplesOfGixRecipe.Name)
            return DisciplesOfGixRecipe.Read(card);
        if (OmenEnchantmentRecipe.Knows(card.Name))
            return OmenEnchantmentRecipe.Read(card);
        if (EntryCreatureAdjustmentRecipe.Knows(card.Name))
            return EntryCreatureAdjustmentRecipe.Read(card, text);
        if (EntryTeamBoostRecipe.Knows(card.Name))
            return EntryTeamBoostRecipe.Read(card);
        if (EntryOtherCreatureCountersRecipe.Knows(card.Name))
            return EntryOtherCreatureCountersRecipe.Read(card);
        if (EntryGroupUntapRecipe.Knows(card.Name))
            return EntryGroupUntapRecipe.Read(card);
        if (EntrySurveilOneCreatureRecipe.Knows(card.Name))
            return EntrySurveilOneCreatureRecipe.Read(card);
        if (EntrySeekRecipe.Knows(card.Name))
            return EntrySeekRecipe.Read(card);
        if (EntrySelfMillRecipe.Knows(card.Name))
            return EntrySelfMillRecipe.Read(card);
        if (EntryPlayerMillRecipe.Knows(card.Name))
            return EntryPlayerMillRecipe.Read(card);
        if (EntryLifeChangeRecipe.Knows(card.Name))
            return EntryLifeChangeRecipe.Read(card);
        if (EntryLifeDrawRecipe.IsCandidate(card.Name, card.SetName))
            return EntryLifeDrawRecipe.Read(card);
        if (EntryLootRecipe.Knows(card.Name))
            return EntryLootRecipe.Read(card);
        if (EntryRummageRecipe.Knows(card.Name))
            return EntryRummageRecipe.Read(card);
        if (EntryExploreRecipe.Knows(card.Name))
            return EntryExploreRecipe.Read(card);
        if (EntryOneDamageRecipe.Knows(card.Name))
            return EntryOneDamageRecipe.Read(card);
        if (PlainTappedCreatureRecipe.Knows(card.Name))
            return PlainTappedCreatureRecipe.Read(card);
        if (SupplyArtifactRecipe.Knows(card.Name))
            return SupplyArtifactRecipe.Read(card);
        if (ManaConversionArtifactRecipe.Knows(card.Name))
            return ManaConversionArtifactRecipe.Read(card);
        if (CreatureControlArtifactRecipe.Knows(card.Name))
            return CreatureControlArtifactRecipe.Read(card);
        if (DistinctManaArtifactRecipe.Knows(card.Name))
            return DistinctManaArtifactRecipe.Read(card);
        if (SpellCastGrowthRecipe.Knows(card.Name))
            return SpellCastGrowthRecipe.Read(card);
        if (LowPowerBlockerCreatureRecipe.Knows(card.Name))
            return LowPowerBlockerCreatureRecipe.ReadOracle(card);
        if (MinimumPowerBlockerRecipe.KnowsEdition(card.Name, card.SetName))
            return MinimumPowerBlockerRecipe.Read(card);
        if (PrintedCannotBlockCreatures.KnowsCompanion(card.Name))
            return PrintedCannotBlockCreatures.ReadCompanion(card);
        if (BattleCryRecipe.Knows(card.Name))
            return BattleCryRecipe.Read(card);
        if (card.Name == AngelicGuardianRecipe.Name)
            return AngelicGuardianRecipe.Read(card);
        if (DeathCounterDrawRecipe.Knows(card.Name))
            return DeathCounterDrawRecipe.ReadOracle(card);
        if (TreasureSpellRecipe.Knows(card.Name))
            return TreasureSpellRecipe.ReadOracle(card);
        if (card.Name == RiverguardReflexesRecipe.Name)
            return RiverguardReflexesRecipe.ReadOracle(card);
        if (AdditionalDiscardTreasureRecipe.Knows(card.Name))
            return AdditionalDiscardTreasureRecipe.ReadOracle(card);
        if (AdditionalDiscardDrawRecipe.Knows(card.Name))
            return AdditionalDiscardDrawRecipe.ReadOracle(card);
        if (AdditionalSacrificeDrawRecipe.Knows(card.Name))
            return AdditionalSacrificeDrawRecipe.ReadOracle(card, text);
        if (AdditionalSacrificeDamageRecipe.Knows(card.Name))
            return AdditionalSacrificeDamageRecipe.ReadOracle(card);
        if (SacrificeManaValueDrawRecipe.Knows(card.Name))
            return SacrificeManaValueDrawRecipe.ReadOracle(card);
        if (SacrificeManaArtifactRecipe.Knows(card.Name))
            return SacrificeManaArtifactRecipe.Read(card);
        if (CreatureSacrificeAltarRecipe.Knows(card.Name))
            return CreatureSacrificeAltarRecipe.Read(card);
        if (MonolithArtifactRecipe.Knows(card.Name))
            return MonolithArtifactRecipe.Read(card);
        if (ArtifactCountManaRecipe.Knows(card.Name))
            return ArtifactCountManaRecipe.Read(card);
        if (card.Name == MoxAmberRecipe.Name)
            return MoxAmberRecipe.Read(card);
        if (card.Name == ManaCryptRecipe.Name)
            return ManaCryptRecipe.Read(card);
        if (CopperTabletRecipe.IsCandidate(card.Name, card.SetName))
            return CopperTabletRecipe.Read(card);
        if (card.Name == OathOfDruidsRecipe.Name)
            return OathOfDruidsRecipe.Read(card);
        if (HowlingMineRecipe.IsCandidate(card.Name, card.SetName))
            return HowlingMineRecipe.Read(card);
        if (KarmaRecipe.IsCandidate(card.Name, card.SetName))
            return KarmaRecipe.Read(card);
        if (VerduranEnchantressRecipe.IsCandidate(card.Name, card.SetName))
            return VerduranEnchantressRecipe.Read(card);
        if (card.Name == SolemnSimulacrumRecipe.Name)
            return SolemnSimulacrumRecipe.Read(card);
        if (AlphaLuckyCharmRecipe.IsCandidate(card.Name, card.SetName))
            return AlphaLuckyCharmRecipe.Read(card);
        if (card.Name == SoulNetRecipe.Name)
            return SoulNetRecipe.Read(card);
        if (ForceOfNatureRecipe.IsCandidate(card.Name, card.SetName))
            return ForceOfNatureRecipe.Read(card);
        if (PhantasmalForcesRecipe.IsCandidate(card.Name, card.SetName))
            return PhantasmalForcesRecipe.Read(card);

        if (InvestigateRecipe.Read(card) is { } investigate)
            return investigate;

        if (EntryGainDualLandRecipe.Knows(card.Name))
            return EntryGainDualLandRecipe.Read(card, text);
        if (TwoLifeEntryLandRecipe.Knows(card.Name))
            return TwoLifeEntryLandRecipe.Read(card);
        if (card.Name == PiranhaMarshRecipe.Name)
            return PiranhaMarshRecipe.Read(card);
        if (card.Name == BojukaBogRecipe.Name)
            return BojukaBogRecipe.Read(card);
        if (card.Name == GontiRecipe.Name)
            return GontiRecipe.Read(card);
        if (card.Name is NettlingImpRecipe.ImpName or NettlingImpRecipe.NorrittName)
            return NettlingImpRecipe.Read(card);
        if (card.Name == GraveyardSweepRecipe.Crypt)
            return GraveyardSweepRecipe.ReadCrypt(card);
        if (card.Name == SentinelTotemRecipe.Name)
            return SentinelTotemRecipe.Read(card);
        if (card.Name == RelicOfProgenitusRecipe.Name)
            return RelicOfProgenitusRecipe.Read(card);
        if (card.Name == CrookOfCondemnationRecipe.Name)
            return CrookOfCondemnationRecipe.Read(card);
        if (card.Name == ScrabblingClawsRecipe.Name)
            return ScrabblingClawsRecipe.Read(card);
        if (card.Name == PhyrexianFurnaceRecipe.Name)
            return PhyrexianFurnaceRecipe.Read(card);
        if (card.Name == LanternOfTheLostRecipe.Name)
            return LanternOfTheLostRecipe.Read(card);
        if (card.Name == NihilSpellbombRecipe.Name)
            return NihilSpellbombRecipe.Read(card);
        if (card.Name == AetherSpellbombRecipe.Name)
            return AetherSpellbombRecipe.Read(card);
        if (card.Name == SoulGuideLanternRecipe.Name)
            return SoulGuideLanternRecipe.Read(card);
        if (EntryCombatLandRecipe.Knows(card.Name))
            return EntryCombatLandRecipe.Read(card);
        if (EntryTokenLandRecipe.Knows(card.Name))
            return EntryTokenLandRecipe.Read(card);
        if (ThunderJunctionDesertRecipe.Knows(card.Name))
            return ThunderJunctionDesertRecipe.Read(card);
        if (card.Name == ScavengerGroundsRecipe.Name)
            return ScavengerGroundsRecipe.Read(card);
        if (SelfSacrificeLandDestructionRecipe.Knows(card.Name))
            return SelfSacrificeLandDestructionRecipe.Read(card, text);
        if (UnblockableLandRecipe.Knows(card.Name))
            return UnblockableLandRecipe.Read(card);
        if (MemorialDrawAndTokensRecipe.Knows(card.Name))
            return MemorialDrawAndTokensRecipe.Read(card);
        if (GraveyardSalvageLandRecipe.Knows(card.Name))
            return GraveyardSalvageLandRecipe.Read(card, text);
        if (card.Name == CommandBeaconRecipe.Name)
            return CommandBeaconRecipe.Read(card);
        if (FlyingTokenLandRecipe.Knows(card.Name))
            return FlyingTokenLandRecipe.Read(card);
        if (FixedTokenLandRecipe.Knows(card.Name))
            return FixedTokenLandRecipe.Read(card);
        if (BlightedDamageLifeLandRecipe.Knows(card.Name))
            return BlightedDamageLifeLandRecipe.Read(card);
        if (SacrificeDrawLandRecipe.Knows(card.Name))
            return SacrificeDrawLandRecipe.Read(card);
        if (CreatureSacrificeLandRecipe.Knows(card.Name))
            return CreatureSacrificeLandRecipe.Read(card);
        if (CreatureSacrificeCreatureRecipe.Knows(card.Name))
            return CreatureSacrificeCreatureRecipe.Read(card);
        if (CreatureSacrificePumpRecipe.Knows(card.Name))
            return CreatureSacrificePumpRecipe.Read(card);
        if (PaidTeamBoostRecipe.Knows(card.Name))
            return PaidTeamBoostRecipe.Read(card);
        if (SelfFlyingRecipe.Knows(card.Name, card.SetName))
            return SelfFlyingRecipe.Read(card);
        if (FlailingCreatureRecipe.Knows(card.Name))
            return FlailingCreatureRecipe.Read(card);
        if (PublicKeywordLossRecipe.Knows(card.Name))
            return PublicKeywordLossRecipe.Read(card);
        if (GlitteringCatRecipe.Knows(card.Name))
            return GlitteringCatRecipe.Read(card);
        if (card.Name == InfiniteHourglassRecipe.Name)
            return InfiniteHourglassRecipe.Read(card);
        if (card.Name == ArmageddonClockRecipe.Name)
            return ArmageddonClockRecipe.Read(card);
        if (card.Name == OneRingRecipe.Name)
            return OneRingRecipe.Read(card);
        if (MongerDamageRecipe.Knows(card.Name))
            return MongerDamageRecipe.Read(card);
        if (card.Name == SailmongerRecipe.Name)
            return SailmongerRecipe.Read(card);
        if (PublicDefensiveActivationRecipe.Knows(card.Name))
            return PublicDefensiveActivationRecipe.Read(card);
        if (PublicDiscardActivationRecipe.Knows(card.Name))
            return PublicDiscardActivationRecipe.Read(card);
        if (PublicTimedActivationRecipe.Knows(card.Name, card.SetName))
            return PublicTimedActivationRecipe.Read(card);
        if (PublicLandAndGraveyardActivationRecipe.Knows(card.Name))
            return PublicLandAndGraveyardActivationRecipe.Read(card);
        if (CreatureSacrificeCounterRecipe.Knows(card.Name))
            return CreatureSacrificeCounterRecipe.Read(card, text);
        if (card.Name == VampiricRitesRecipe.Name)
            return VampiricRitesRecipe.Read(card);
        if (card.Name == GoblinBombardmentRecipe.Name)
            return GoblinBombardmentRecipe.Read(card);
        if (card.Name == AttritionRecipe.Name)
            return AttritionRecipe.Read(card);
        if (card.Name == SealOfDoomRecipe.Name)
            return SealOfDoomRecipe.Read(card);
        if (card.Name == ExecutionersCapsuleRecipe.Name)
            return ExecutionersCapsuleRecipe.Read(card);
        if (card.Name == StrongholdAssassinRecipe.Name)
            return StrongholdAssassinRecipe.Read(card);
        if (card.Name == HaywireMiteRecipe.Name)
            return HaywireMiteRecipe.Read(card);
        if (GraveyardSacrificeExileRecipe.Knows(card.Name))
            return GraveyardSacrificeExileRecipe.Read(card);
        if (RepeatableGraveyardExileRecipe.Knows(card.Name))
            return RepeatableGraveyardExileRecipe.Read(card);
        if (GoblinSacrificePumpRecipe.Knows(card.Name))
            return GoblinSacrificePumpRecipe.Read(card);
        if (card.Name == SkirkProspectorRecipe.Name)
            return SkirkProspectorRecipe.Read(card);
        if (ConditionalDrawLandRecipe.Knows(card.Name))
            return ConditionalDrawLandRecipe.Read(card);
        if (ThresholdLandRecipe.Knows(card.Name))
            return ThresholdLandRecipe.Read(card);
        if (PanoramaLandRecipe.Knows(card.Name))
            return PanoramaLandRecipe.Read(card);
        if (card.Name == BlightedWoodlandRecipe.Name)
            return BlightedWoodlandRecipe.Read(card);
        if (card.Name == KhalniHeartExpeditionRecipe.Name)
            return KhalniHeartExpeditionRecipe.Read(card);
        if (GenericBasicFetchLandRecipe.Knows(card.Name))
            return GenericBasicFetchLandRecipe.Read(card);
        if (card.Name == FabledPassageRecipe.Name)
            return FabledPassageRecipe.Read(card);
        if (card.Name == EscapeTunnelRecipe.Name)
            return EscapeTunnelRecipe.Read(card);
        if (MirageFetchLandRecipe.Knows(card.Name))
            return MirageFetchLandRecipe.Read(card);
        if (LifePaymentFetchLandRecipe.Knows(card.Name))
            return LifePaymentFetchLandRecipe.Read(card, text);
        if (EntryBounceManaLandRecipe.Knows(card.Name))
            return EntryBounceManaLandRecipe.Read(card, text);
        if (EntryPaymentLandRecipe.Knows(card.Name))
            return EntryPaymentLandRecipe.Read(card, text);
        if (UrzaTronRecipe.Knows(card.Name))
            return UrzaTronRecipe.Read(card);
        if (card.Name == TempleOfTheFalseGodRecipe.Name)
            return TempleOfTheFalseGodRecipe.Read(card);
        if (LocusLandRecipe.Knows(card.Name))
            return LocusLandRecipe.Read(card);
        if (card.Name == PlanarNexusRecipe.Name)
            return PlanarNexusRecipe.Read(card);
        if (LandCountDualRecipe.Knows(card.Name))
            return LandCountDualRecipe.Read(card);
        if (BattleLandRecipe.Knows(card.Name))
            return BattleLandRecipe.Read(card);
        if (TurbulentLandRecipe.Knows(card.Name))
            return TurbulentLandRecipe.Read(card);
        if (PlaneswalkerDualLandRecipe.Knows(card.Name))
            return PlaneswalkerDualLandRecipe.Read(card);
        if (DuskmournLifeLandRecipe.Knows(card.Name))
            return DuskmournLifeLandRecipe.Read(card);
        if (CheckLandRecipe.Knows(card.Name))
            return CheckLandRecipe.Read(card, text);
        if (TaintedLandRecipe.Knows(card.Name))
            return TaintedLandRecipe.Read(card);
        if (VergeLandRecipe.Knows(card.Name))
            return VergeLandRecipe.Read(card);
        if (HybridFilterLandRecipe.Knows(card.Name))
            return HybridFilterLandRecipe.Read(card);
        if (DepletionLandRecipe.Knows(card.Name))
            return DepletionLandRecipe.Read(card);
        if (VividLandRecipe.Knows(card.Name))
            return VividLandRecipe.Read(card);
        if (MiningAndChargeLandRecipe.Knows(card.Name))
            return MiningAndChargeLandRecipe.Read(card);
        if (IceAgeDepletionLandRecipe.Knows(card.Name))
            return IceAgeDepletionLandRecipe.Read(card);
        if (TempestSkipUntapLandRecipe.Knows(card.Name))
            return TempestSkipUntapLandRecipe.Read(card);
        if (SwampCountManaRecipe.Knows(card.Name))
            return SwampCountManaRecipe.Read(card);
        if (CampusLandRecipe.Knows(card.Name))
            return CampusLandRecipe.Read(card);
        if (ActivatedSurveilLandRecipe.Knows(card.Name))
            return ActivatedSurveilLandRecipe.Read(card);
        if (PaidLootLandRecipe.Knows(card.Name))
            return PaidLootLandRecipe.Read(card);
        if (ManaTapLootRecipe.Knows(card.Name))
            return ManaTapLootRecipe.Read(card);
        if (card.Name == TerrainGeneratorRecipe.Name)
            return TerrainGeneratorRecipe.Read(card);
        if (CreatureCounterLandRecipe.Knows(card.Name))
            return CreatureCounterLandRecipe.Read(card);
        if (IndestructibleArtifactLandRecipe.Knows(card.Name))
            return IndestructibleArtifactLandRecipe.Read(card);
        if (SurveilLandRecipe.Knows(card.Name))
            return SurveilLandRecipe.Read(card);
        if (PainManaLands.RequiresTappedEntry(card.Name))
            return PainManaLands.ReadAbilities(card) is { } tempestPainland
                ? new Result(tempestPainland, [], []) : new Result([], [card.OracleText], []);
        if (EntryScryManaLandRecipe.Knows(card.Name))
            return EntryScryManaLandRecipe.Read(card);

        if (EntryGraveyardReturnRecipe.Read(card) is { } entryReturn)
            return entryReturn;
        if (ArtifactReanimationRecipe.Knows(card.Name))
            return ArtifactReanimationRecipe.Read(card);

        if (EntryDestructionRecipe.Read(card) is { } entryDestruction)
            return entryDestruction;

        if (EntryBounceRecipe.Read(card) is { } entryBounce)
            return entryBounce;

        if (RoyalEntryRecipe.Read(card) is { } royalEntry) return royalEntry;
        if (DingusEggRecipe.IsCandidate(card.Name, card.SetName)) return DingusEggRecipe.Read(card);
        if (AnkhOfMishraRecipe.IsCandidate(card.Name, card.SetName)) return AnkhOfMishraRecipe.Read(card);
        if (FastbondRecipe.IsCandidate(card.Name, card.SetName)) return FastbondRecipe.Read(card);
        if (BasiliskCombatRecipe.IsCandidate(card.Name, card.SetName)) return BasiliskCombatRecipe.Read(card);
        if (GaeasLiegeRecipe.IsCandidate(card.Name, card.SetName)) return GaeasLiegeRecipe.Read(card);
        if (FungusaurRecipe.IsCandidate(card.Name, card.SetName)) return FungusaurRecipe.Read(card);
        if (AlphaWallRemovalRecipe.IsCandidate(card.Name, card.SetName)) return AlphaWallRemovalRecipe.Read(card);
        if (TwiddleRecipe.IsCandidate(card.Name, card.SetName)) return TwiddleRecipe.ReadOracle(card);
        if (ManaShortRecipe.IsCandidate(card.Name, card.SetName)) return ManaShortRecipe.ReadOracle(card);
        if (RoyalAssassinRecipe.IsCandidate(card.Name, card.SetName)) return RoyalAssassinRecipe.Read(card);
        if (NorthernPaladinRecipe.IsCandidate(card.Name, card.SetName)) return NorthernPaladinRecipe.Read(card);
        if (DwarvenWarriorsRecipe.IsCandidate(card.Name, card.SetName)) return DwarvenWarriorsRecipe.Read(card);
        if (ElementalBlastRecipe.Candidate(card.Name, card.SetName) is { } blast) return ElementalBlastRecipe.ReadOracle(card, blast);
        if (ModalSpells.ReadOracle(card) is { } modal) return modal;
        if (AlphaColorCounterRecipe.IsCandidate(card.Name, card.SetName)) return AlphaColorCounterRecipe.Read(card);
        if (AlphaRegenerationRecipe.IsCandidate(card.Name, card.SetName)) return AlphaRegenerationRecipe.Read(card);
        if (BenalishHeroRecipe.Read(card) is { } hero) return hero;
        if (BerserkRecipe.Read(card) is { } berserk) return berserk;
        if (BlazeOfGloryRecipe.ReadOracle(card) is { } blaze) return blaze;
        if (OtherworldlyJourneyRecipe.Read(card) is { } journey) return journey;
        if (TawnosEnduresRecipe.Read(card) is { } tawnos) return tawnos;
        if (BlackViseRecipe.Read(card) is { } vise) return vise;

        if (OptionalCreatureTapRecipe.Knows(card.Name))
            return OptionalCreatureTapRecipe.Read(card);

        if (FixedEntryManaRecipe.Knows(card.Name))
            return FixedEntryManaRecipe.Read(card);
        if (EachOpponentDiscardEntryRecipe.Knows(card.Name))
            return EachOpponentDiscardEntryRecipe.Read(card);
        if (DefenderIslandAttackRecipe.Knows(card.Name))
            return DefenderIslandAttackRecipe.Read(card);
        if (BestowRecipe.Knows(card))
            return BestowRecipe.Read(card);
        if (AttackAloneCreatureRecipe.Knows(card.Name, card.SetName, card.CollectorNumber))
            return AttackAloneCreatureRecipe.Read(card);
        if (FixedDamageSweepRecipe.Knows(card.Name))
            return FixedDamageSweepRecipe.Read(card);
        if (card.Name == GoblinGatheringRecipe.Name)
            return GoblinGatheringRecipe.Read(card);
        if (card.Name == ConfrontTheAssaultRecipe.Name)
            return ConfrontTheAssaultRecipe.Read(card);
        if (card.Name == FlurryOfWingsRecipe.Name)
            return FlurryOfWingsRecipe.Read(card);
        if (ControlledLandCountDamageRecipe.Knows(card.Name))
            return ControlledLandCountDamageRecipe.Read(card);
        if (LavaDamageRecipe.Knows(card.Name))
            return LavaDamageRecipe.Read(card);
        if (AttackingCreatureBoostRecipe.Knows(card.Name))
            return AttackingCreatureBoostRecipe.Read(card);
        if (SelfExtraTurnRecipe.Knows(card.Name))
            return SelfExtraTurnRecipe.Read(card);
        if (card.Name == SummerBloomRecipe.Name)
            return SummerBloomRecipe.Read(card);
        if (card.Name == ExploreSpellRecipe.Name)
            return ExploreSpellRecipe.Read(card);
        if (UpToTwoGraveyardReturnRecipe.Knows(card.Name))
            return UpToTwoGraveyardReturnRecipe.Read(card);
        if (OwnGraveyardLibraryTopRecipe.Knows(card.Name))
            return OwnGraveyardLibraryTopRecipe.Read(card);

        if (FixedEntryLifeGainRecipe.Read(card) is { } entryLife)
            return entryLife;

        if (EntryScryRecipe.Read(card) is { } entryScry)
            return entryScry;

        if (AttackSelfPumpRecipe.Read(card) is { } attackPump)
            return attackPump;

        if (FixedEntryTokenRecipe.Read(card) is { } entryToken)
            return entryToken;

        if (PrivateTopTutorRecipe.ReadOracle(card) is { } privateTopTutor)
            return privateTopTutor;

        if (LibrarySearchDestinationRecipe.ReadOracle(card) is { } destinationSearch)
            return destinationSearch;

        if (EntryLibrarySearchRecipe.Read(card, text) is { } entrySearch)
            return entrySearch;

        if (card.Name == SpellInterpreter.FarWanderingsName) return SpellInterpreter.ReadFarWanderingsOracle(card);
        if (HandTutorSpellRecipe.Knows(card.Name))
            return HandTutorSpellRecipe.ReadOracle(card);
        if (TopTutorSpellRecipe.Knows(card.Name))
            return TopTutorSpellRecipe.ReadOracle(card);
        if (LifeLossTopTutorRecipe.Knows(card.Name))
            return LifeLossTopTutorRecipe.ReadOracle(card);
        if (LongTermPlansRecipe.Knows(card.Name))
            return LongTermPlansRecipe.ReadOracle(card);
        if (ForesightRecipe.Knows(card.Name))
            return ForesightRecipe.ReadOracle(card);
        if (ManipulateFateRecipe.Knows(card.Name))
            return ManipulateFateRecipe.ReadOracle(card);
        if (EntombRecipe.Knows(card.Name))
            return EntombRecipe.ReadOracle(card);
        if (PathToExileRecipe.Knows(card.Name))
            return PathToExileRecipe.ReadOracle(card, text);

        if (LandSearchSpellRecipe.Knows(card.Name))
            return LandSearchSpellRecipe.ReadOracle(card);

        if (LandSearchActivationRecipe.Knows(card.Name))
            return LandSearchActivationRecipe.ReadOracle(card, text);

        if (OpponentLandManaSources.ReadAbility(card, text) is { } opponentLandMana)
            return new Result(new[] { opponentLandMana }, Array.Empty<string>(), Array.Empty<string>());

        if (ReflectingPoolMana.ReadAbility(card) is { } reflectingPoolMana)
            return new Result(new[] { reflectingPoolMana }, Array.Empty<string>(), Array.Empty<string>());

        if (PainManaLands.ReadAbilities(card) is { } painlandMana)
            return new Result(painlandMana, Array.Empty<string>(), Array.Empty<string>());

        if (AncientTombMana.Read(card) is { } ancientTombMana)
            return new Result(new[] { ancientTombMana }, Array.Empty<string>(), Array.Empty<string>());

        if (PrismaticPainlands.Read(card) is { } prismaticPainland)
            return new Result(prismaticPainland, Array.Empty<string>(), Array.Empty<string>());

        if (CityOfBrassMana.Read(card) is { } cityOfBrass)
            return new Result(cityOfBrass, Array.Empty<string>(), Array.Empty<string>());

        if (IcyManipulatorRecipe.Read(card) is { } icyManipulator)
            return new Result(new[] { icyManipulator }, Array.Empty<string>(), Array.Empty<string>());

        if (RishadanPortRecipe.Read(card) is { } rishadanPort)
            return new Result(rishadanPort, Array.Empty<string>(), Array.Empty<string>());

        if (RishadanDockhandRecipe.Read(card) is { } rishadanDockhand)
            return new Result(new[] { rishadanDockhand }, Array.Empty<string>(), new[] { MagicKeywords.Islandwalk });

        if (!XmageCatalogLoader.IsLand(card))
        {
            // Keywords are not abilities - they are how a permanent behaves, and the rules module
            // reads them off the definition. They are worth reading here because they are the largest
            // block of printed text in the game after mana abilities, and a creature with no Flying
            // is a creature the combat rules will get wrong.
            // A permanent's conditional or granting sentence is not its keyword list ("As long as ~ is monstrous, it has hexproof
            // and indestructible"); an instant or sorcery keeps its historical reading.
            var permanentCard = !card.Types.Contains(MagicCardTypes.Instant) && !card.Types.Contains(MagicCardTypes.Sorcery);
            // A leveler's band keywords hold only within their band (LevelUp, StaticCreatureGrants.LevelBandPrograms), not always.
            var bandsRead = LevelUp.Of(text) is { } bands
                && StaticCreatureGrants.ReadsLevelBands(bands, card.Name, line => line.Contains(':') && ReadCostAbilityOnAnyPermanent(card, line) is ActivatedAbility { IsManaAbility: false })
                ? bands : null;
            // A Spacecraft's or Planet's station bands (Station): read only when every band line is a keyword, static or activation.
            var craftRead = Station.Of(text) is { } craft
                && StaticCreatureGrants.ReadsBandLines(craft.Bands.SelectMany(band => band.Lines), card.Name,
                    line => line.Contains(':') && ReadCostAbilityOnAnyPermanent(card, line) is ActivatedAbility
                        || Station.IsImpliedCombatTrigger(craft, line, card.Name))
                ? craft : null;
            var classRead = ClassEnchantment.Of(text);
            var keywordText = string.Join("$", text.Split('$').Where(field =>
                bandsRead?.BandLines.Contains(field.Trim()) != true && craftRead?.BandLines.Contains(field.Trim()) != true
                && classRead?.BandLines.Contains(field.Trim()) != true
                && !field.Trim().StartsWith("Max speed", StringComparison.Ordinal)));
            foreach (var keyword in KeywordsOf(keywordText, permanentCard).Concat(IsOwnIndestructibleLine(card, keywordText) ? [MagicKeywords.Indestructible] : []))
            {
                if (ReadKeywords.Add(keyword))
                    keywords.Add(keyword);
            }
            // "Start your engines!": entering with the keyword gets its controller to 1 speed (CR 702.178b).
            if (keywords.Contains(MagicKeywords.StartYourEngines))
                abilities.Add(new TriggeredAbility($"{card.Id}:start-your-engines", "Start your engines!",
                    TriggerType.OnEnterBattlefield, [], [], [new GainSpeedEffect(toOne: true)], "Start your engines!"));

            // Triggers are the next block: the largest and hardest. A sentence is read only when it
            // is one effect the engine already runs, with no condition and no choice; the rest stay
            // unread and are reported.
            var index = 0;

            // Prepare (CR 722): the inset spell segment at the end of the text is its own definition
            // (XmageCatalogLoader registers it); "enters prepared" is a status the entry hook applies.
            var prepareSegment = PrepareSpells.Read(card);
            var fieldPosition = -1;

            // A die roll's results table is one ability with its roll (CR 706.3b): joined into one field, for the cards that
            // run it (MagicDieRolls.Cards) only.
            foreach (var part in MagicDieRolls.IsImplemented(card.Name)
                         ? MagicDieRolls.MergeFields(MergeModalTriggerFields(card, text)) : MergeModalTriggerFields(card, text))
            {
                var line = part.Trim();
                fieldPosition++;

                if (line.Length == 0)
                    continue;
                // Board-wide combat statics: toughness-based combat damage and the defender attack permission.
                if (permanentCard && CombatDamageStatics.IsLine(line, card.Name))
                    continue;
                if (prepareSegment is not null && fieldPosition >= prepareSegment.StartField)
                    continue;
                if (PrepareSpells.IsEntersPreparedLine(line, card.Name))
                    continue;

                // Soulbond (CR 702.96): the keyword line, its implemented paired grants and the lumberknot restriction
                // are read live from the board by Soulbond; quoted paired abilities stay unread.
                if (Soulbond.IsSoulbondKeywordLine(line) || Soulbond.IsImplementedGrantLine(card.Name, card.OracleText, line)
                    || Soulbond.IsRestrictionLine(line)) continue;
                // Blood Moon / Living Lands: static land-layer effects read from the definition (BloodMoonStatics).
                if (line.Trim() == BloodMoonStatics.Line || LivingLandsStatics.IsLine(line) || TitaniaSongStatics.IsLine(line) || TokenDoublingStatics.IsLine(line) || CounterReplacementStatics.IsLine(line) || DrawDoublingStatics.IsLine(line) || line.Trim() == ConversionStatics.Line || AvacynStatics.IsLine(line) || ArtifactActivationBan.IsLine(line) || MaskwoodNexus.IsLine(line) || EntryTriggerDoubling.IsLine(line) || line.Trim() == TorporOrbStatics.Line || TetsukoStatics.IsLine(line) || SandwurmStatics.IsLine(line) || DuplicantStatics.IsLine(line) || LifeFloorStatics.IsLine(line) || DamageDoublingStatics.IsLine(line) || VeteranBodyguardStatics.IsLine(line) || EvilEyeStatics.IsLine(line) || AkronLegionnaireStatics.IsLine(line) || BedlamStatics.IsLine(line) || RazorjawOniStatics.IsLine(line) || MoatStatics.IsLine(line) || MagistratesVetoStatics.IsLine(line) || LightOfDayStatics.IsLine(line) || SongOfSerenityStatics.IsLine(line) || KulrathKnightStatics.IsLine(line) || SpittingDilophosaurusStatics.IsLine(line) || NamedCreatureCombatBanStatics.IsLine(line) || OpponentDamageStaysStatics.IsLine(line) || BowerPassageStatics.IsLine(line) || FreneticRaptorStatics.IsLine(line) || BlazingArchonStatics.IsLine(line) || PeacekeeperStatics.IsLine(line) || ReverenceStatics.IsLine(line) || SilentArbiterStatics.IsLine(line) || ManaRetention.IsStaticLine(line)) continue;
                // Ascend (CR 702.131): the keyword itself is the city's-blessing status (CityBlessing).
                if (line == "Ascend" || line.StartsWith("Ascend (", StringComparison.Ordinal))
                    continue;
                // Station: the keyword is the charge activation; band lines are statics or activations from their threshold on.
                if (craftRead is not null && Station.IsLine(line))
                {
                    abilities.Add(Station.Ability(card, line));
                    continue;
                }
                if (craftRead is not null && craftRead.BandLines.Contains(line) && !Station.IsImpliedCombatTrigger(craftRead, line, card.Name))
                {
                    if (line.Contains(':') && LevelUp.KeywordList(line) is null
                        && craftRead.Bands.FirstOrDefault(band => band.Lines.Contains(line)) is { } stationBand
                        && ReadCostAbilityOnAnyPermanent(card, line) is ActivatedAbility stationAbility)
                        abilities.Add(new ActivatedAbility($"{stationAbility.Id}:station{stationBand.Min}", stationAbility.Name, stationAbility.Costs,
                            stationAbility.Targets, stationAbility.Effects, stationAbility.Text, stationAbility.CanActivateOnSelf,
                            [.. stationAbility.Activation, new StationBandCondition(stationBand.Min)], stationAbility.IsManaAbility));
                    continue;
                }
                // Class enchantment bands: level-up activations and band abilities gated on the level counters.
                if (classRead is not null && classRead.BandLines.Contains(line) && !ClassEnchantment.IsBecomesLine(line))
                {
                    if (ClassEnchantment.LevelUpOf(line) is { } levelUp)
                    {
                        if (ReadCostAbilityOnAnyPermanent(card,
                            $"{levelUp.Cost}: Put a level counter on {card.Name}. Activate only as a sorcery.") is ActivatedAbility levelAbility)
                            abilities.Add(new ActivatedAbility($"{card.Id}:level{levelUp.Level}", levelAbility.Name, levelAbility.Costs,
                                levelAbility.Targets, levelAbility.Effects, line, levelAbility.CanActivateOnSelf,
                                levelAbility.Activation, levelAbility.IsManaAbility));
                        continue;
                    }
                    var band = classRead.Bands.LastOrDefault(band => band.Lines.Contains(line));
                    if (band is not null && line.Contains(':') && LevelUp.KeywordList(line) is null
                        && ReadCostAbilityOnAnyPermanent(card, line) is ActivatedAbility classActivated)
                    {
                        abilities.Add(new ActivatedAbility($"{classActivated.Id}:class{band.Min}", classActivated.Name, classActivated.Costs,
                            classActivated.Targets, classActivated.Effects, line, classActivated.CanActivateOnSelf,
                            [.. classActivated.Activation, new LevelBandCondition(band.Min - 1, null)], classActivated.IsManaAbility));
                        continue;
                    }
                    if (band is not null && (AttackCountTriggers.Read(card, line, index)
                            ?? ExactTriggerFallback.Read(card, line, index)) is { } classTrigger)
                    {
                        abilities.Add(new TriggeredAbility(classTrigger.Id, classTrigger.Name, classTrigger.Trigger, classTrigger.Costs,
                            classTrigger.Targets, classTrigger.Effects, line,
                            [new LevelBandCondition(band.Min - 1, null), .. classTrigger.Conditions],
                            classTrigger.NeedsOnBattlefield, classTrigger.Step));
                        index++;
                        continue;
                    }
                    if (band is not null && (StaticCreatureGrants.Read(line, card.Name) is not null
                            || StaticCreatureGrants.ReadSelf(line, card.Name) is not null
                            || StaticCreatureGrants.ReadConditionalGroup(line, card.Name) is not null
                            || KindCostReduction.Read(line) is not null
                            || EquipCostReduction.IsLine(line)
                            || NoncombatDamageBonus.IsLine(line)
                            || OriginSpellDiscounts.IsNonHandLine(line)
                            || OriginSpellDiscounts.IsFirstArtifactLine(line)
                            || OriginSpellDiscounts.IsSecondSpellLine(line)
                            || RogueClassExile.IsLine(line)
                            || NinjaTeenSneak.IsLine(line)
                            || CounterReplacement.IsLine(line)
                            || WardGrant.IsLine(line)
                            || GrantedAbilities.IsLine(line)
                            || GrantedAbilities.IsGroupGrant(line)
                            || TokenReplacement.IsLine(line)
                            || LandPlayPermissionLines.Read(line) is not null
                            || LibraryTopPermissions.IsLine(line)
                            || PrintedEntryCounterSentence.IsGroupEntryLine(line)
                            || LevelUp.KeywordList(line) is not null))
                        continue;
                    // An unread band line refuses the whole card rather than reading it unconditioned below.
                    unreadable.Add(line);
                    continue;
                }
                // Max speed: the rest of the line is an ordinary ability gated on 4 speed; statics are read by
                // StaticCreatureGrants from the definition text and earn no ability here.
                if (line.StartsWith("Max speed -- ", StringComparison.Ordinal) || line.StartsWith("Max speed — ", StringComparison.Ordinal))
                {
                    var prefixLength = line.StartsWith("Max speed -- ", StringComparison.Ordinal) ? "Max speed -- ".Length : "Max speed — ".Length;
                    var rest = line[prefixLength..];
                    if (rest.Contains(':') && LevelUp.KeywordList(rest) is null
                        && ReadCostAbilityOnAnyPermanent(card, rest) is ActivatedAbility maxActivated)
                        abilities.Add(new ActivatedAbility($"{maxActivated.Id}:maxspeed", maxActivated.Name, maxActivated.Costs,
                            maxActivated.Targets, maxActivated.Effects, line, maxActivated.CanActivateOnSelf,
                            [.. maxActivated.Activation, MaxSpeedCondition.Instance], maxActivated.IsManaAbility));
                    else if (ExactTriggerFallback.Read(card, rest, index) is { } maxTrigger)
                    {
                        abilities.Add(new TriggeredAbility($"{maxTrigger.Id}:maxspeed", maxTrigger.Name, maxTrigger.Trigger,
                            maxTrigger.Costs, maxTrigger.Targets, maxTrigger.Effects, line,
                            [MaxSpeedCondition.Instance, .. maxTrigger.Conditions], maxTrigger.NeedsOnBattlefield, maxTrigger.Step));
                        index++;
                    }
                    // A line that is neither an ability nor a static StaticCreatureGrants applies is unread, not silently dropped.
                    else if (StaticCreatureGrants.Of(line, card.Name).Count == 0)
                        unreadable.Add(line);
                    continue;
                }
                // A leveler's band header, power/toughness and band lines (LevelUp).
                if (bandsRead is not null && bandsRead.BandLines.Contains(line))
                {
                    // A band's activated ability works only within its band (LevelBandCondition).
                    if (line.Contains(':') && LevelUp.KeywordList(line) is null
                        && bandsRead.Bands.FirstOrDefault(band => band.Lines.Contains(line)) is { } band
                        && ReadCostAbilityOnAnyPermanent(card, line) is ActivatedAbility { IsManaAbility: false } bandAbility)
                        abilities.Add(new ActivatedAbility($"{bandAbility.Id}:level{band.Min}", bandAbility.Name, bandAbility.Costs, bandAbility.Targets,
                            bandAbility.Effects, bandAbility.Text, bandAbility.CanActivateOnSelf, [.. bandAbility.Activation, new LevelBandCondition(band.Min, band.Max)]));
                    continue;
                }

                // "(Transforms from Path of Mettle.)" on a back face is reminder text.
                if (Transforming.IsFace(card.Name, card.SetName, card.CollectorNumber)
                    && line.StartsWith("(Transforms from ", StringComparison.Ordinal) && line.TrimEnd('/').EndsWith(')'))
                    continue;

                // Kinship: "Kinship - At the beginning of your upkeep, you may look at the top card ...".
                if (KinshipTrigger.Read(card, line, index) is { } kinship)
                {
                    abilities.Add(kinship);
                    index++;
                    continue;
                }

                // Coven combat triggers: "Coven — At the beginning of combat on your turn, if ...".
                if (CovenTrigger.Read(card, line, index) is { } coven)
                {
                    abilities.Add(coven);
                    index++;
                    continue;
                }

                // Aura upkeep triggers: "At the beginning of the upkeep of enchanted creature's controller, ...".
                if (AuraUpkeepTrigger.Read(card, line, index) is { } auraUpkeep)
                {
                    abilities.Add(auraUpkeep);
                    index++;
                    continue;
                }

                // The werewolf upkeep triggers of transforming cards.
                if (Transforming.ReadUpkeepTrigger(card, line, index) is { } transformTrigger)
                {
                    abilities.Add(transformTrigger);
                    index++;
                    continue;
                }

                // "When ~ enters the battlefield, if it was kicked, <body>": an entry trigger with an intervening condition.
                if (ReadKickedEntryTrigger(card, line, index) is { } kickedTrigger)
                {
                    abilities.Add(kickedTrigger);
                    index++;
                    continue;
                }

                // "<trigger>, choose one — A • B" (merged by MergeModalTriggerFields): one modal triggered ability.
                // "<trigger or cost>, roll a d20." with its results table (MagicDieRolls).
                if (ReadDieRollAbility(card, line, index) is { } dieRoll)
                {
                    abilities.Add(dieRoll);
                    if (dieRoll is TriggeredAbility) index++;
                    continue;
                }

                if (ReadModalTrigger(card, line, index) is { } modalTrigger)
                {
                    abilities.Add(modalTrigger);
                    index++;
                    continue;
                }

                // Self-entry replacement metadata is applied before the actual battlefield move.
                if (LandEntryRules.IsTappedClause(card.Name, card.Types, line)
                    || LandEntryRules.TappedUnless(card.Name, card.Types, line) is not null
                    || LandEntryRules.TappedIf(card.Name, card.Types, line) is not null
                    || AsEntersLifePayment.Read(card.Name, card.Types, line) is not null
                    || AsEntersReveal.Read(card.Name, card.Types, line) is not null
                    || AsEntersColorChoice.Read(card.Name, card.Types, line) is not null
                    || AsEntersBasicLandTypeChoice.Read(card.Name, card.Types, line)
                    || AsEntersCreatureTypeChoice.Read(card.Name, card.Types, line)
                    || PrimalClayForms.Read(card.Name, card.Types, line)
                    || AsEntersCopy.Read(card.Name, card.Types, line) is not null
                    || card.Types.Contains(MagicCardTypes.Creature) && EntryCounterChoice.Read(line) is not null
                    || MagicCardTypes.IsPermanent(card.Types) && EntryCounterChoice.IsGrantLine(line)
                    || card.Types.Contains(MagicCardTypes.Creature) && Devour.Read(line) is not null
                    || Devour.IsDevouredFlyingTrampleLine(card.Name, line)
                    || ShuffleInsteadOfGraveyard.IsLine(card.Name, line) || ExileInsteadOfGraveyard.IsLine(card.Name, line)
                    || SpentManaEntry.IsLine(card, line)
                    || UncounterableSentence.Read(card.Name, line)
                    || MagicCardTypes.IsPermanent(card.Types) && UncounterableSentence.ReadStatic(line) is not null) continue;

                // "Offspring {cost}": the kicked cast pays it (Kicker reads the line); its entry trigger makes the 1/1 copy.
                if (Offspring.IsLine(line) && card.Types.Contains(MagicCardTypes.Creature))
                {
                    abilities.Add(Offspring.Ability(card.Id, line.Trim()));
                    continue;
                }
                // "Kicker {cost}": MagicRules offers the kicked cast beside the plain one (WithKickedOffers).
                if (Kicker.IsLine(line)) continue;
                // "Awaken N—{cost}": MagicRules offers the awakened cast beside the plain one (WithAwakenOffers).
                if (Awaken.IsLine(line)) continue;
                // "Bargain": a cast offer with the kicker choice and a sacrifice (Bargain).
                if (Bargain.IsLine(line)) continue;
                // "Multikicker {cost}": one cast offer per count (WithMultikickerOffers); its entry counters are a replacement.
                if (Multikicker.IsSquadLine(line) && card.Types.Contains(MagicCardTypes.Creature))
                {
                    abilities.Add(Multikicker.SquadAbility(card.Id, line.Trim()));
                    continue;
                }
                if (Conspire.IsLine(line) && (card.Types.Contains(MagicCardTypes.Instant) || card.Types.Contains(MagicCardTypes.Sorcery)))
                {
                    abilities.Add(Conspire.Ability(card.Id, line.Trim()));
                    continue;
                }
                // "Epic": the upkeep copy trigger (Epic); MagicRules marks the controller as the spell resolves.
                if (Epic.IsLine(line) && (card.Types.Contains(MagicCardTypes.Instant) || card.Types.Contains(MagicCardTypes.Sorcery)))
                {
                    abilities.Add(Epic.Ability(card.Id, line.Trim()));
                    continue;
                }
                // "Casualty N": the sacrifice is a cast offer (WithCasualtyOffers); the reflexive cast trigger copies the spell.
                if (Casualty.IsLine(line) && (card.Types.Contains(MagicCardTypes.Instant) || card.Types.Contains(MagicCardTypes.Sorcery)))
                {
                    abilities.Add(Casualty.Ability(card.Id, line.Trim()));
                    continue;
                }
                // "Replicate {cost}": the multikicker offers pay it; the cast trigger copies the spell (Replicate).
                if (Multikicker.IsReplicateLine(line) && (card.Types.Contains(MagicCardTypes.Instant) || card.Types.Contains(MagicCardTypes.Sorcery)))
                {
                    abilities.Add(Replicate.Ability(card.Id, line.Trim()));
                    continue;
                }
                if (Multikicker.IsLine(line)) continue;
                if (Multikicker.EntryCounterKind(card.Name, line) is not null && card.OracleText.Split('$').Any(Multikicker.IsLine)) continue;
                // "Buyback {cost}": MagicRules offers the buyback cast beside the plain one (WithBuybackOffers).
                if (Buyback.IsLine(line)) continue;
                // "Convoke": MagicRules offers a convoke cast (GetConvokeActions) and SpellCostFor reduces the cost.
                if (Convoke.IsLine(line)) continue;
                // "Storm": a cast trigger that copies the spell (Storm).
                if (Storm.IsLine(line) && (card.Types.Contains(MagicCardTypes.Instant) || card.Types.Contains(MagicCardTypes.Sorcery)))
                {
                    abilities.Add(Storm.Ability(card.Id, line.Trim()));
                    continue;
                }
                // "Reinforce N—{cost}": a hand ability (ReadReinforce).
                if (ReadReinforce(card, line) is { } reinforceAbility)
                {
                    abilities.Add(reinforceAbility);
                    continue;
                }
                // "Exploit" and "When ~ exploits a creature, ...": one entry trigger (Exploit).
                if (Exploit.IsCarried(card, line)) continue;
                if (EscapedEntry.Read(card, line, index) is { } escapedEntry)
                {
                    abilities.Add(escapedEntry);
                    continue;
                }
                if (Exploit.Read(card, line, index) is { } exploit)
                {
                    abilities.Add(exploit);
                    continue;
                }
                // "Blitz {cost}": MagicRules offers the blitzed cast (GetBlitzActions); the line is the granted death draw (Blitz).
                if (Blitz.Read(card, line, index) is { } blitz)
                {
                    abilities.Add(blitz);
                    continue;
                }
                if (Myriad.Read(card, line, index) is { } myriad)
                {
                    abilities.Add(myriad);
                    continue;
                }
                // "Mobilize N": an attack trigger creating attacking Warriors (Mobilize).
                if (Mobilize.Read(card, line, index) is { } mobilize)
                {
                    abilities.Add(mobilize);
                    continue;
                }
                // "Rebound": the cast trigger bound from exile at the owner's next upkeep (Rebound).
                if (Rebound.IsLine(line) && (card.Types.Contains(MagicCardTypes.Instant) || card.Types.Contains(MagicCardTypes.Sorcery)))
                {
                    abilities.Add(Rebound.Ability(card.Id, line.Trim()));
                    continue;
                }
                // "Foretell {cost}": a hand ability on your turn exiling the card face down; MagicRules offers the cast later (Foretell).
                if (Foretell.IsLine(line))
                {
                    abilities.Add(Foretell.Ability(card, line.Trim()));
                    continue;
                }
                // "Plot {cost}": a sorcery-timed hand ability exiling the card; MagicRules offers the free cast later (Plot).
                if (Plot.CostOf(line) is { } plotCost && ReadCostBlock(plotCost, card) is { Count: > 0 } plotPrice
                    && plotPrice.All(cost => cost is MagicManaCost or ResourceCost))
                {
                    abilities.Add(Plot.Ability(card, plotPrice, line.Trim()));
                    continue;
                }
                // "Suspend N—{cost}": a hand ability and its two exile triggers (Suspend).
                if (Suspend.Read(line) is var (suspendCount, suspendCost) && ReadCostBlock(suspendCost, card) is { Count: > 0 } suspendPrice
                    && suspendPrice.All(cost => cost is MagicManaCost or ResourceCost))
                {
                    abilities.AddRange(Suspend.Abilities(card, suspendCount, suspendPrice, line.Trim()));
                    continue;
                }
                // "Ninjutsu {cost}": a hand ability that returns an unblocked attacker as a cost.
                if (Ninjutsu.CostText(line) is { } ninjutsu && ReadCostBlock(ninjutsu, card) is { Count: > 0 } ninjaPrice
                    && ninjaPrice.All(cost => cost is MagicManaCost or ResourceCost))
                {
                    abilities.Add(Ninjutsu.Ability(card.Id, ninjaPrice, line.Trim()));
                    continue;
                }
                // "Commander ninjutsu {cost}": the same ability, which also functions from the command zone (CR 702.49d).
                if (Ninjutsu.CommanderCostText(line) is { } commanderNinjutsu && ReadCostBlock(commanderNinjutsu, card) is { Count: > 0 } commanderNinjaPrice
                    && commanderNinjaPrice.All(cost => cost is MagicManaCost or ResourceCost))
                {
                    abilities.Add(Ninjutsu.CommanderAbility(card.Id, commanderNinjaPrice, line.Trim()));
                    continue;
                }
                // "Madness {cost}": a trigger bound as the card is discarded into exile (MagicRules.BindMadness).
                if (Madness.IsLine(line))
                {
                    abilities.Add(Madness.Ability(card.Id, line.Trim()));
                    index++;
                    continue;
                }
                // "Cascade": a trigger bound to the spell as it is cast (MagicRules.BindCascade).
                if (Cascade.IsLine(line))
                {
                    for (var instance = 0; instance < Cascade.Instances(line); instance++)
                        abilities.Add(Cascade.Ability(card.Id, index, line.Trim(), instance));
                    index++;
                    continue;
                }
                // "Escape—{cost}, Exile N other cards from your graveyard." and "~ escapes with N +1/+1 counters on it.": MagicRules
                // offers the graveyard cast (GetEscapeActions) and LandEntryRules the entry counters.
                if (Escape.IsLine(line) || Escape.IsEscapesWithLine(card.Name, line) && card.OracleText.Split('$').Any(Escape.IsLine)) continue;
                // "Mayhem {cost}": MagicRules offers the graveyard cast the turn the card was discarded (Mayhem); "Assist": only another
                // player may choose to help pay, and nothing is offered.
                if (Mayhem.IsLine(line) || Assist.IsLine(line)) continue;
                // "You may cast ~ from your graveyard as long as you control ...": MagicRules offers
                // the conditional graveyard cast (GraveyardConditionCast) for the normal cost.
                if (GraveyardConditionCast.IsLine(line, card.Name)) continue;
                // "Sneak {cost}": MagicRules offers the declare-blockers cast returning an unblocked attacker (Sneak).
                if (Sneak.IsLine(line) || Emerge.IsLine(line) || WebSlinging.IsLine(line) || BorderpostAltCost.IsLine(line)) continue;
                // "Disturb {cost}": MagicRules offers the transformed graveyard cast (GetDisturbActions).
                if (Disturb.IsLine(line) && Transforming.IsFace(card.Name, card.SetName, card.CollectorNumber)) continue;
                // "Spectacle {cost}" / "Surge {cost}": MagicRules offers the alternative cost while it is available.
                if (ConditionalAlternativeCost.IsLine(line)) continue;
                // "Warp {cost}": MagicRules offers the warped cast (GetWarpActions) and exiles it at the next end step.
                if (MagicCardTypes.IsPermanent(card.Types) && Warp.IsLine(line)) continue;
                // "Dash {cost}": MagicRules offers the dashed cast (GetDashActions).
                if (card.Types.Contains(MagicCardTypes.Creature) && Dash.IsLine(line)) continue;
                // "Impending N--{cost}": MagicRules offers the impending cast (GetImpendingActions).
                if (MagicCardTypes.IsPermanent(card.Types) && Impending.IsLine(line)) continue;
                // "Morph {cost}": MagicRules offers the face-down cast and the face-up special action.
                // Any permanent card may have morph (Whetwheel, Zoetic Cavern), not only creatures.
                if (MagicCardTypes.IsPermanent(card.Types) && Morph.IsLine(line)) continue;
                // "You may cast ~ as though it had flash if you pay {2} more to cast it." (Rout):
                // MagicRules offers the flash-pay cast (GetFlashPayActions).
                if (FlashPayCast.IsLine(line, card.Name)) continue;
                if (EntryWatcher.ReadEvolve(card, line) is { } evolve)
                {
                    abilities.Add(evolve);
                    continue;
                }
                // "Modular N": entry counters (PrintedEntryCounterSentence) and the targeted death trigger (Modular).
                if (Modular.Read(card, line) is { } modular)
                {
                    abilities.Add(modular);
                    continue;
                }
                // "Graft N": entry counters (PrintedEntryCounterSentence) and the moving watcher (Graft).
                if (Graft.Read(card, line) is { } graft)
                {
                    abilities.Add(graft);
                    continue;
                }
                if (PersistUndying.Read(card, line) is { } returning)
                {
                    abilities.Add(returning);
                    continue;
                }
                if (Crew.Read(card, line) is { } crew)
                {
                    abilities.Add(crew);
                    continue;
                }
                // Saddle N: a declaration-time action (Saddle), not an ability of its own.
                if (Saddle.IsLine(line)) continue;
                if (GraveyardActivations.ReadUnearth(card, line) is { } unearth)
                {
                    abilities.Add(unearth);
                    continue;
                }
                if (Evoke.ReadTrigger(card, line) is { } evokeTrigger)
                {
                    abilities.Add(evokeTrigger);
                    continue;
                }
                if (MagicCardTypes.IsPermanent(card.Types) && !card.Types.Contains(MagicCardTypes.Land) && Hideaway.ReadTrigger(card, line, 0) is { } hiddenAway)
                {
                    abilities.Add(hiddenAway);
                    continue;
                }
                // "If ~ was kicked, it enters the battlefield with N +1/+1 counters on it." (MagicRules.PrintedEntryCounters)
                if (MagicCardTypes.IsPermanent(card.Types) && Kicker.EntryCounters(card.Name, line) is not null) continue;

                // "Flashback {cost}": MagicRules offers the graveyard cast and exiles the spell as it leaves the stack.
                if ((card.Types.Contains(MagicCardTypes.Instant) || card.Types.Contains(MagicCardTypes.Sorcery)) && Flashback.IsLine(line)) continue;
                // "Dredge N": MagicRules offers the dredge replacement at each draw.
                if (Dredge.IsLine(line)) continue;
                // "Splice onto Arcane {cost}" (CR 702.47): MagicRules offers the splice at cast (Splice).
                if (Splice.IsLine(line)) continue;
                // "Teamwork N": MagicRules offers the tap-creatures teamwork cast (Teamwork).
                if (Teamwork.IsLine(line)) continue;
                // "Spend only ... mana on X.": the payment scope restricts the generic part (SpendOnlyX).
                if (SpendOnlyX.IsLine(line)) continue;
                // "As an additional cost..., discard a card or pay ...": the cast choice (DiscardOrPay).
                if (DiscardOrPay.IsLine(line, card.Name)) continue;
                // "As an additional cost..., sacrifice ...": the cast choice (CastSacrifice).
                if (CastSacrifice.IsLine(line, card.Name)) continue;
                if (CastOnlyIfAnotherSpellThisTurnStatics.IsLine(card.Name, line)) continue;
                // "As an additional cost..., return ... to its owner's hand.": the cast choice (CastReturn).
                if (CastReturn.IsLine(line, card.Name)) continue;
                // "As an additional cost..., tap ... or pay ..." / "blight ... or pay ...": the cast choice (CastTapOrPay).
                if (CastTapOrPay.IsLine(line, card.Name)) continue;
                // "As an additional cost..., discard a card.": the discard casting cost (CastDiscardCost).
                if (CastDiscardCost.IsLine(line, card.Name)) continue;
                // "As an additional cost..., reveal a creature card from your hand.": the reveal cost (RevealCastCost).
                if (RevealCastCost.IsLine(line, card.Name)) continue;
                // "You may discard an Island card and another card rather than pay ...": the cast choice (FoilCast).
                if (FoilCast.IsLine(line, card.Name)) continue;
                // "you may pay N life rather than pay ~'s mana cost": the cast choice (LifeInsteadCost).
                if (LifeInsteadCost.IsLine(line, card.Name)) continue;
                // "Raid — If you attacked this turn, you may pay {cost} rather than pay ...": the cast choice (RaidAltCast).
                if (RaidAltCast.IsLine(line)) continue;
                // "Fuse (...)": layout for split cards; the halves are their own spell programs.
                if ((card.Types.Contains(MagicCardTypes.Instant) || card.Types.Contains(MagicCardTypes.Sorcery)) && Flashback.IsFuseLine(line)) continue;
                // Overload on a spell whose own text names one permanent target (Overload.Program; the spell itself must read).
                if (Overload.IsLine(line) && Overload.PrintsReadableOverload(card.OracleText, card.Types)) continue;

                // "~ doesn't untap during your untap step." is honoured by MagicRules.UntapAll.
                if (MagicCardTypes.IsPermanent(card.Types) && !MonolithArtifactRecipe.Knows(card.Name)
                    && DoesNotUntapSentence.IsLine(card.Name, line)) continue;

                // A counting characteristic-defining ability is read by CountingCharacteristics wherever stats are asked.
                if (CountingCharacteristics.IsSentence(card, line)) continue;
                // "A deck can have any number of cards named ~." is a deck-building rule (MagicDeckCopyLimit, CR 100.2a).
                if (line.TrimStart().StartsWith("A deck can have ", StringComparison.Ordinal) && MagicDeckCopyLimit.Of(card.Name, line.Trim()) is not null) continue;

                // "~ can't attack unless defending player controls an Island." / board/graveyard conditions are checked
                // when attackers are declared (AttackLandRequirement, AttackConditionStatics).
                if (card.Types.Contains(MagicCardTypes.Creature, StringComparer.OrdinalIgnoreCase)
                    && (AttackLandRequirement.Read(card.Name, line) is not null || AttackConditionStatics.IsLine(card.Name, line)
                        || AttackSetConditionStatics.IsLine(card.Name, line) || BlockConditionStatics.IsLine(card.Name, line))) continue;
                // Static flash-permission lines are consulted where cast timing is validated (FlashPermissions).
                if (MagicCardTypes.IsPermanent(card.Types) && FlashPermissions.IsLine(card.Name, line)) continue;
                // "Prevent all damage that would be dealt to ~." is MagicRules.PreventsAllPermanentDamage's (SelfDamagePrevention).
                if (MagicCardTypes.IsPermanent(card.Types) && SelfDamagePrevention.IsLine(line, card.Name)) continue;
                // Static prevention shields on a permanent or Aura are read at damage time (DamagePreventionStatics).
                if (MagicCardTypes.IsPermanent(card.Types) && DamagePreventionStatics.IsLine(
                    new CardDefinition { Id = card.Id, Name = card.Name, Types = card.Types, OracleText = card.OracleText }, line)) continue;
                // Static blocking exceptions (shadow, reach against a subtype, tapped blockers, negated landwalk).
                if (MagicCardTypes.IsPermanent(card.Types) && BlockPermissionStatics.IsLine(card.Name, line)) continue;
                // "~ can't block.", "~ can't be blocked." and "~ can block only creatures with flying." are enforced from the printed
                // text by MagicRules.CanBlock and EvasionBlockRestriction (PrintedRestrictions).
                if ((card.Types.Contains(MagicCardTypes.Creature, StringComparer.OrdinalIgnoreCase) || card.Types.Contains("Vehicle", StringComparer.OrdinalIgnoreCase))
                    && (PrintedRestrictions.IsCannotBlockLine(line, card.Name) || PrintedRestrictions.IsCannotBeBlockedLine(line, card.Name)
                        || PrintedRestrictions.IsCannotAttackOrBlockLine(line, card.Name)
                        || PrintedRestrictions.IsFlyingOnlyBlockerLine(line, card.Name)
                        // "~ can't block creatures with power 2 or less." / "~ can't be blocked by more than one creature.": CanBlock and
                        // MaxBlockersFor read them from the printed text.
                        || PrintedRestrictions.CannotBlockCreaturesWithPowerAtMost(line, card.Name) is not null
                        || PrintedRestrictions.CannotBlockByMoreThanOne(line, card.Name) is not null
                        || PrintedRestrictions.CannotBlockCreatureSubtype(line, card.Name) is not null
                        || PrintedRestrictions.CannotBlockCreatureQuality(line, card.Name) is not null
                        || PrintedRestrictions.CannotBlockCreaturesWithPowerOrGreater(line, card.Name) is not null
                        || PrintedRestrictions.CannotBlockCreatureQualityWithPowerOrGreater(line, card.Name) is not null
                        || PrintedRestrictions.CannotBlockOrBeBlockedByPowerOrGreater(line, card.Name) is not null
                        || PrintedRestrictions.CannotBeBlockedByPowerOrGreater(line, card.Name) is not null
                        || PrintedRestrictions.CannotBeBlockedByPowerAtMost(line, card.Name) is not null
                        || PrintedRestrictions.CannotBeBlockedByNonSubtype(line, card.Name) is not null
                        || PrintedRestrictions.CannotBeBlockedByTwoSubtypes(line, card.Name) is not null
                        || PrintedRestrictions.CannotBeBlockedByTokens(line, card.Name)
                        || PrintedRestrictions.CannotBeBlockedByEnchantedOrEnchantmentCreatures(line, card.Name)
                        || PrintedRestrictions.CannotBeBlockedByNamelessCreatures(line, card.Name)
                        || PrintedRestrictions.CannotBeBlockedBySubtypes(line, card.Name) is not null
                        || PrintedRestrictions.CannotBlockCreaturesWithPowerGreaterThanOwnPower(line, card.Name)
                        || PrintedRestrictions.CannotAttackOrBlockIfEnchantmentOnBattlefield(line, card.Name)
                        || PrintedRestrictions.CannotAttackDuringExtraTurns(line, card.Name)
                        || PrintedRestrictions.CannotAttackIfAttackedDuringYourLastTurn(line, card.Name)
                        || PrintedRestrictions.CannotAttackIfDefendingPlayerControlsUntappedCreatureWithPower(line, card.Name) is not null)) continue;
                // "Each creature you control can't be blocked by more than one creature." (Familiar Ground / Yuan Shao).
                if (line.Trim() == "Each creature you control can't be blocked by more than one creature.") continue;
                // "Each creature you control can't be blocked except by two or more creatures." (Goblin War Drums).
                if (line.Trim() == "Each creature you control can't be blocked except by two or more creatures.") continue;
                // "Creatures can't attack you unless their controller pays {2} for each ...": MagicRules.AttackTaxOf reads every permanent.
                if (MagicCardTypes.IsPermanent(card.Types) && ReadAttackTax(line) is not null) continue;
                // Split second on a permanent spell (CR 702.61): MagicRules.SplitSecondError reads it while the spell is on the stack.
                if (MagicCardTypes.IsPermanent(card.Types) && SplitSecond.IsLine(line)) continue;
                // "You may play lands from your graveyard.": OtherZoneLandPlays offers and validates the land play.
                if (MagicCardTypes.IsPermanent(card.Types) && OtherZoneLandPlays.IsLine(line)) continue;
                // "You may look at the top card of your library any time." / cast creatures from the top:
                // LibraryTopPermissions gates the inspection and the offers.
                if (MagicCardTypes.IsPermanent(card.Types) && LibraryTopPermissions.IsLine(line)) continue;
                // Rogue Class level 3's play-from-exile permission and Ninja Teen's graveyard sneak:
                // consulted where casts from exile and the graveyard are validated and offered.
                if (MagicCardTypes.IsPermanent(card.Types) && (RogueClassExile.IsLine(line) || NinjaTeenSneak.IsLine(line))) continue;
                // "(Legendary )creatures you control enter with an additional +1/+1 counter on them.":
                // MagicRules.GroupEntryCounters adds it as they enter.
                if (MagicCardTypes.IsPermanent(card.Types) && PrintedEntryCounterSentence.IsGroupEntryLine(line)) continue;
                // "Players skip their untap steps.", Seedborn Muse: MagicRules.UntapAll (UntapStepRules).
                if (MagicCardTypes.IsPermanent(card.Types) && (UntapStepRules.IsLine(line) || OthersUntapStep.IsLine(line) || KeywordAttackGate.IsLine(line) || GlobalLandTypeStatics.IsLine(line) || AllCreaturesBlockRule.IsLine(line, card.Name))) continue;
                // Island Sanctuary: the draw-skip replacement is offered by MagicRules at the draw step.
                if (MagicCardTypes.IsPermanent(card.Types) && IslandSanctuaryStatics.IsLine(line)) continue;
                // Library of Leng: the discard replacement is offered by MagicRules after a discard decision.
                if (MagicCardTypes.IsPermanent(card.Types) && LibraryOfLengStatics.IsLine(line)) continue;
                // Heliod, the Warped Eclipse: the flash grant and the opponents-drawn discount are
                // standing rules consulted live by MagicRules.
                if (MagicCardTypes.IsPermanent(card.Types) && (HeliodStatics.IsFlashLine(line) || HeliodStatics.IsCostLine(line))) continue;
                // Abundance: the draw replacement is offered by MagicRules at every draw.
                if (MagicCardTypes.IsPermanent(card.Types) && Abundance.IsLine(line)) continue;
                // Underrealm Lich's draw replacement is asked on the dredge question (UnderrealmLichDraw).
                if (MagicCardTypes.IsPermanent(card.Types) && UnderrealmLichDraw.IsLine(line)) continue;
                // Muldrotha's graveyard plays are offered and checked where cards are played (MuldrothaPermission).
                if (MagicCardTypes.IsPermanent(card.Types) && MuldrothaPermission.IsLine(line)) continue;
                // "You may choose not to untap ~ during your untap step." (storage lands): UntapAll asks.
                if (MagicCardTypes.IsPermanent(card.Types) && OptionalUntapChoice.IsLine(line, card.Name)) continue;
                // Time Vault: the turn-skip choice is asked as the turn would begin (TimeVaultSkip).
                if (MagicCardTypes.IsPermanent(card.Types) && TimeVaultSkip.IsLine(line)) continue;
                // "Skip your draw step.": MagicRules.AdvancePhase draws nothing for its controller (DrawStepRules).
                if (MagicCardTypes.IsPermanent(card.Types) && DrawStepRules.IsStaticLine(line)) continue;
                // "If a player would begin an extra turn, that player skips that turn instead.": TakeNextTurn discards it.
                if (MagicCardTypes.IsPermanent(card.Types) && DrawStepRules.IsExtraTurnSkipLine(line)) continue;
                // "Your opponents can't cast spells during your turn." and kin: MagicRules.CastRestrictionError.
                if (MagicCardTypes.IsPermanent(card.Types) && CastRestrictions.IsLine(line)) continue;
                // "Creatures your opponents control enter tapped.": MagicRules.ShouldEnterTapped (OpponentEntryTapped).
                if (MagicCardTypes.IsPermanent(card.Types) && OpponentEntryTapped.Read(line) is not null) continue;
                // Hardened Scales / Corpsejack Menace: MagicRules.ReplaceCountersPut (CounterReplacement).
                if (MagicCardTypes.IsPermanent(card.Types) && CounterReplacement.IsLine(line)) continue;
                // "~ can be your commander.": a deck-building rule (CR 903.3a), read by the format.
                if (MagicCardTypes.IsPermanent(card.Types) && OwnCommanderLine.IsLine(line, card.Name)) continue;
                // "If ~ is in your opening hand, you may begin the game with it on the battlefield.": MagicRules.Mulligans (CR 103.6a).
                if (MagicCardTypes.IsPermanent(card.Types) && OpeningHandPermanents.IsLine(line, card.Name)) continue;
                // Theros gods: MagicRules.UnanimatedTypeSymbols reads "As long as your devotion to X is less than N, ~ isn't a creature." (Devotion).
                if (MagicCardTypes.IsPermanent(card.Types) && Devotion.IsLine(line)) continue;
                // "If you would gain life, you gain twice that much life instead.": MagicRules.ReplaceLifeGain (LifeGainReplacement).
                if (MagicCardTypes.IsPermanent(card.Types) && (LifeGainReplacement.Read(line) is not null || LifeGainReplacement.IsPreventionLine(line))) continue;
                // "You may play an additional land on each of your turns.": a static permission the land-play allowance counts.
                if (MagicCardTypes.IsPermanent(card.Types) && LandPlayPermissionLines.Read(line) is not null) continue;
                // "Spells your opponents cast that target ~ cost {2} more to cast.": SpellGenericAdjustment adds it (TargetedSpellTax).
                if (MagicCardTypes.IsPermanent(card.Types) && TargetedSpellTax.Read(card.Name, line) is not null) continue;
                // An Equipment's "Equip {N}" and its one "Equipped creature ..." grant are EquipmentAttachment's (spell, equip
                // ability, P/T and keywords); its other fields are read here as abilities of the permanent.
                if (EquipmentAttachment.IsEquipmentType(card.Types) && EquipmentAttachment.IsProgramLine(line, card.Name)) continue;
                // Static death and graveyard-arrival replacements (ZoneChangeReplacements).
                if (ZoneChangeReplacements.IsProgramLine(line, card.Name, card.Types)) continue;
                // "Toxic 2": MagicRules.ApplyPlayerDamage adds the poison counters to combat damage dealt to a player.
                if (card.Types.Contains(MagicCardTypes.Creature, StringComparer.OrdinalIgnoreCase) && PoisonDamage.ReadToxic(line) is not null) continue;
                // Bloodthirst N is a replacement read by MagicRules.PrintedEntryCounters.
                if (card.Types.Contains(MagicCardTypes.Creature, StringComparer.OrdinalIgnoreCase) && MagicRules.ReadBloodthirst(line) is not null) continue;
                // "All creatures able to block ~ do so.": a blocking requirement MagicRules.PlanRequiredBlocks enforces.
                if (card.Types.Contains(MagicCardTypes.Creature, StringComparer.OrdinalIgnoreCase)
                    && (LureRequirement.IsOwnLine(card.Name, line) || LureRequirement.IsOwnMustBeBlockedLine(card.Name, line))) continue;
                // "You may have ~ assign its combat damage as though it weren't blocked.": MagicRules offers and validates it.
                if (card.Types.Contains(MagicCardTypes.Creature, StringComparer.OrdinalIgnoreCase) && UnblockedDamageAssignment.IsLine(card.Name, line)) continue;
                // "~ can block an additional creature each combat." is read by AdditionalBlocks when blockers are declared.
                if (card.Types.Contains(MagicCardTypes.Creature, StringComparer.OrdinalIgnoreCase) && AdditionalBlocks.Read(card.Name, line) is not null) continue;
                // "~ enters the battlefield with two +1/+1 counters on it.": MagicRules.PrintedEntryCounters puts them on as it enters.
                if (MagicCardTypes.IsPermanent(card.Types) && (PrintedEntryCounterSentence.Read(card.Name, line) is not null
                    || PrintedEntryCounterSentence.DeathCountEntry(card.Name, line) is not null
                    || PrintedEntryCounterSentence.GraveyardCountEntry(card.Name, line) is not null)) continue;
                if (MagicCardTypes.IsPermanent(card.Types) && CastSpentEntryCounters.IsLine(card, line)) continue;
                // "~ can't be blocked by Walls." and other own blocking restrictions are checked when blockers are declared.
                if (card.Types.Contains(MagicCardTypes.Creature, StringComparer.OrdinalIgnoreCase)
                    && (SelfEvasion.Read(card.Name, line) is not null || SelfEvasion.IsTeamLine(card.Name, line))) continue;
                // "~ can't attack or block alone." is checked against the whole declaration.
                if (card.Types.Contains(MagicCardTypes.Creature, StringComparer.OrdinalIgnoreCase)
                    && AloneRestriction.Read(card.Name, line) is not null) continue;
                // "~ attacks each combat if able." is a requirement checked when attackers are declared.
                if (card.Types.Contains(MagicCardTypes.Creature, StringComparer.OrdinalIgnoreCase)
                    && AttackRequirement.Read(card.Name, line)) continue;

                // "Prevent all combat damage that would be dealt to and dealt by ~ / enchanted creature.": a static prevention
                // consulted where combat damage is dealt (PreventCombatDamageToAndByTargetEffect.Applies).
                if (MagicCardTypes.IsPermanent(card.Types) && PreventCombatDamageToAndByTargetEffect.IsStaticLine(line, card.Name) is { } enchanted
                    && (!enchanted || card.Types.Contains("Aura", StringComparer.OrdinalIgnoreCase))) continue;

                // Deck-construction abilities (CR 702.124 partner and its variants, 702.124k choose a Background, 702.124m
                // Doctor's companion, friends forever) have no effect during a game.
                if (MagicCardTypes.IsPermanent(card.Types) && IsDeckConstructionOnly(line)) continue;

                // "Enchanted land has \"{T}: Add one mana of any color.\"" / "Lands you control have \"...\"" (GrantedAbilities).
                if (MagicCardTypes.IsPermanent(card.Types) && GrantedAbilities.IsLine(line)) continue;

                // "Whenever a land's ability causes you to add one or more mana of the chosen color, ..." (ChosenColorLandManaBonus).
                if (MagicCardTypes.IsPermanent(card.Types) && ChosenColorLandManaBonus.IsLine(line) && AsEntersColorChoice.Of(card.Name, card.Types, card.OracleText) is not null) continue;

                // "Whenever enchanted land is tapped for mana, its controller adds an additional {G}." (LandManaAura).
                if (card.Types.Contains("Aura", StringComparer.OrdinalIgnoreCase) && LandManaAura.IsLine(line)) continue;

                // Totem armor / umbra armor on an Aura (TotemArmor, CR 702.89).
                if (card.Types.Contains("Aura", StringComparer.OrdinalIgnoreCase) && TotemArmor.IsLine(line)) continue;

                // The Saga reminder "(As this Saga enters and after your draw step, add a lore counter. ...)" (Saga, CR 714.3).
                if (Saga.IsSaga(card.Types) && Saga.IsReminder(line)) continue;

                // "You have no maximum hand size." on a permanent: consulted at cleanup (MagicRules.MaximumHandSizeOf).
                if (MagicCardTypes.IsPermanent(card.Types) && line.Trim() == "You have no maximum hand size.") continue;

                // An Aura's enchant restriction and its "Enchanted creature ..." fields belong to its spell and its attachment
                // (GenericAura); only its other fields are abilities of the permanent.
                if (GenericAura.Of(card) is not null && GenericAura.IsProgramField(line)) continue;

                // A permanent's "<Kind> spells you cast cost {N} less" is applied by MagicRules.StandingCostReductionOf.
                if (MagicCardTypes.IsPermanent(card.Types) && KindCostReduction.Read(line) is not null) continue;
                // "Noncreature spells cost {1} more to cast.": MagicRules.SpellGenericAdjustment adds the tax.
                if (MagicCardTypes.IsPermanent(card.Types) && KindCostReduction.ReadIncrease(line) is not null) continue;
                // "<name> crews Vehicles as though its power were N greater.": Crew.BonusOf adds the bonus when a crew is counted.
                if (MagicCardTypes.IsPermanent(card.Types) && Crew.IsBonusLine(line, card.Name)) continue;
                // "This creature saddles Mounts and crews Vehicles using its toughness...": Crew.CrewPower counts toughness.
                if (MagicCardTypes.IsPermanent(card.Types) && Crew.IsToughnessLine(line, card.Name)) continue;
                // "During your turn, equipped creature has flying." (Dragoon's Lance): EquipmentAttachment.GrantsKeyword reads it live.
                if (line.StartsWith("During your turn, equipped creature has ", StringComparison.Ordinal)
                    && KeywordGrants.Parse(line["During your turn, equipped creature has ".Length..].TrimEnd('.')) is { Count: > 0 }) continue;
                // "Each Beast, ... creature you control is a Mount ... and has saddle 2." (Jandor): the type
                // projection and Saddle.RequirementOf(state, id) read it live off the battlefield.
                if (MagicCardTypes.IsPermanent(card.Types) && JandorMountGrant.IsLine(line, card.Name)) continue;
                // "If you would roll one or more dice, instead roll that many dice plus one and ignore the lowest roll."
                // (Barbarian Class): MagicDieRolls.Roll applies the replacement where every die is rolled.
                if (MagicCardTypes.IsPermanent(card.Types) && DiceRollTriggers.IsReplacementLine(line)) continue;
                // "If a source you control would deal noncombat damage ..., it deals that much damage plus 2 instead."
                // (Artist's Talent at its band): NoncombatDamageBonus is consulted where amounts are decided.
                if (MagicCardTypes.IsPermanent(card.Types) && NoncombatDamageBonus.IsLine(line)) continue;
                // OriginSpellDiscounts: consulted where generic spell costs are adjusted.
                if (MagicCardTypes.IsPermanent(card.Types)
                    && (OriginSpellDiscounts.IsNonHandLine(line) || OriginSpellDiscounts.IsFirstArtifactLine(line)
                        || OriginSpellDiscounts.IsSecondSpellLine(line))) continue;
                // "Affinity for artifacts", "This spell costs {1} less to cast for each ...": counted when the cost is determined.
                if (SelfCostCounting.Read(card.Name, line) is not null) continue;

                // "Other Elf creatures you control get +1/+1.", "All Sliver creatures have flying.": read from the board by
                // StaticCreatureGrants wherever stats and keywords are asked, never stamped on the creatures present.
                if (MagicCardTypes.IsPermanent(card.Types) && PlayerHexproofStatics.IsLine(line)) continue;
                if (MagicCardTypes.IsPermanent(card.Types) && PlayerShroudStatics.IsLine(line)) continue;
                if (MagicCardTypes.IsPermanent(card.Types) && SunglassesStatics.IsLine(line)) continue;
                if (MagicCardTypes.IsPermanent(card.Types) && ThunderstaffStatics.IsLine(line)) continue;
                if (MagicCardTypes.IsPermanent(card.Types) && DandanStatics.IsLine(line)) continue;
                if (MagicCardTypes.IsPermanent(card.Types)
                    && (StaticCreatureGrants.Read(line, card.Name) ?? StaticCreatureGrants.ReadSelf(line, card.Name)
                        ?? StaticCreatureGrants.ReadConditionalGroup(line, card.Name)) is not null) continue;
                if (MagicCardTypes.IsPermanent(card.Types) && StaticCreatureGrants.ReadsTwoSentenceField(line, card.Name)) continue;
                if (MagicCardTypes.IsPermanent(card.Types) && StaticCreatureGrants.ReadsCompoundConditional(line, card.Name)) continue;
                // Lieutenant self-grant: the stat half is a conditional static program and the
                // quoted trigger is granted to the permanent itself (GrantedAbilities).
                if (MagicCardTypes.IsPermanent(card.Types) && GrantedAbilities.IsSelfGrant(line, card.Name)) continue;
                // "As this creature transforms into ~, you get an emblem with ..." is granted by
                // TransformSelfEffect as the face turns up, not read as an ability of this face.
                if (Emblems.IsTransformLine(line, card.Name)) continue;

                // Cycling is activated from the hand, not the battlefield; the rules module offers it there.
                if (CyclingRecipe.TryReadAll(card, line) is { Count: > 0 } cycling)
                {
                    abilities.AddRange(cycling);
                    index++;
                    continue;
                }

                // Only the complete bounded program owns these entry/static clauses. The old
                // catalogue's WHEN spelling executes with the current AS-enters timing.
                if (ChosenTypeEntry.IsMetadata(card, line)) continue;

                // "You may exert ~ as it attacks.": offered with the declaration and applied there (Exert); a "When you do"
                // part is read below as its trigger.
                if (MagicCardTypes.IsPermanent(card.Types) && Exert.IsLine(line, card.Name) && Exert.Body(line, card.Name) is null) continue;

                // Executed by the rules module from the active permanent's definition, not as a resolving spell.
                if (MagicLossProtection.IsStaticProtectionLine(line)
                    && MagicLossProtection.HasPermanentType(card.Types))
                    continue;

                // "enters or dies" / "enters or attacks": two exact triggers with one body.
                if (ExactTriggerFallback.ReadDual(card, line, index) is { } dual)
                {
                    abilities.AddRange(dual);
                    index += dual.Length;
                    continue;
                }

                // A colored cast head is read exactly first: the shared reader would drop the color.
                // A generic single-target trigger (TargetedTriggerBody) is preferred over the legacy reader's shape of the same
                // sentence: only the generic shape is placed with its target and admitted.
                // "This ability triggers only once each turn." is a limit on the trigger, read apart from it (TriggerOncePerTurn).
                var oncePerTurn = TriggerOncePerTurn.Split(line);
                // Exert (CR 701.43): "When you do, X" is read as the self-attack trigger "Whenever ~ attacks, X" (Exert.Wrap).
                var exertBody = Exert.Body(line, card.Name);
                var triggerLine = exertBody is not null ? Exert.AttackSentence(card.Name, exertBody) : oncePerTurn ?? line;
                var genericTargeted = SelfCastTriggers.Read(card, triggerLine, $"{card.Id}:event{index}")
                    ?? AttachedAttackTriggers.Read(card, triggerLine, index) ?? AttachedCombatDamageTriggers.Read(card, triggerLine, index) ?? KazuulTriggers.Read(card, triggerLine, index) ?? FlyingAttackerTriggers.Read(card, triggerLine, $"{card.Id}:event{index}") ?? DrakusethTriggers.Read(card, triggerLine, $"{card.Id}:event{index}") ?? VendilionTriggers.Read(card, triggerLine, $"{card.Id}:event{index}") ?? SephirothBackTriggers.Read(card, triggerLine, $"{card.Id}:event{index}") ?? LolthEmblemTriggers.Read(card, triggerLine, $"{card.Id}:event{index}") ?? ZarielEmblemTriggers.Read(card, triggerLine, $"{card.Id}:event{index}") ?? DiscardTriggers.Read(card, triggerLine, index)
                    ?? GraveyardDepartureTriggers.Read(card, triggerLine, index) ?? GraveyardArrivalSelfTriggers.Read(card, triggerLine, index)
                    ?? GraveyardArrivalTriggers.Read(card, triggerLine, index) ?? SacrificeTriggers.Read(card, triggerLine, index)
                    ?? GraveyardArrivalBatchTriggers.Read(card, triggerLine, index)
                    ?? HeartbeatManaTriggers.Read(card, triggerLine, index) ?? EnchantedLandManaTriggers.Read(card, triggerLine, index)
                    ?? LandEventTriggers.Read(card, triggerLine, index) ?? PlayerActionTriggers.Read(card, triggerLine, index)
                    ?? AttackCountTriggers.Read(card, triggerLine, index)
                    ?? (ExactTriggerFallback.Read(card, triggerLine, index) is { } fallback
                        && (TargetedTriggerBody.IsGeneric(fallback) || fallback.Conditions is [DeathWatchCondition { AttachedHost: true }])
                        ? fallback : null);
                var trigger = genericTargeted ?? (ExactCastTrigger.IsColored(triggerLine) ? ExactTriggerFallback.Read(card, triggerLine, index) : null)
                    ?? PreferSupported(card, ExactCompoundBody(card, ReadTrigger(card, triggerLine, index)), () => ExactTriggerFallback.Read(card, triggerLine, index))
                    ?? ExactTriggerFallback.Read(card, triggerLine, index);
                if (exertBody is not null) trigger = Exert.Wrap(trigger, line);
                if (trigger is TriggeredAbility limited && oncePerTurn is not null) TriggerOncePerTurn.Mark(limited);

                if (trigger is not null)
                {
                    abilities.Add(trigger);
                    index++;

                    // The line became a trigger, and a printed word in it may still have been
                    // discarded on the way: "when you cast a creature spell" is read as a trigger that
                    // fires for every spell, because SpellCastFilter has no creature case and the
                    // collapse to Any is invisible on the ability.
                    //
                    // Reported here rather than refused, because refusing the ability would unregister
                    // the trigger - and HasUnavailableImportedTriggers refuses cards by looking at
                    // their triggers, so removing the trigger removes the veto. That mistake was
                    // measured last round: nine rows were admitted by exactly that edit. This puts the
                    // dropped rule where the audit already looks, and changes no behaviour at all.
                    if (trigger is TriggeredAbility castTrigger && castTrigger.Trigger == TriggerType.OnSpellCast)
                    {
                        // Two different things can be missing from a spell-cast trigger, and the reader
                        // says which: the KIND of spell the sentence names (a colour, a card type the
                        // filter cannot hold), or the CASTER. Measured 2026-11-05: with Contemplation
                        // out - "Whenever you cast a spell, you gain 1 life." - the opponent's paid
                        // cast gave this controller the life. The ability carries no condition and
                        // MagicRules.CompleteSpellCast hands Collect no event card, so nothing anywhere
                        // knows whose spell it was and the trigger watches every caster.
                        //
                        // A card that fires for the wrong player is worse than a card that fires never,
                        // so it may not be counted as performed text while the ledger looks away. The
                        // two EventTriggerTests that read such sentences now expect UNLESBAR, moved in
                        // the same change on purpose rather than as a side effect.
                        // Report the gap, not the sentence: a spell-cast trigger whose kind and caster
                        // are both represented is a read sentence and stays out of this list.
                        string? reason = castTrigger.Conditions.Any(condition => ExactCastTrigger.IsQualifiedCastCondition(condition)
                                || condition is CastItselfCondition)
                            ? null
                            // Only the trigger's head names the spell; the body's "creature token" is not a qualifier.
                            : DroppedSpellCastQualifier(line.IndexOf(", ", StringComparison.Ordinal) is > 0 and var headEnd ? line[..headEnd] : line) is { } kind
                            ? $"{kind} is printed but not represented on the trigger"
                            : castTrigger.Conditions.Any(condition =>
                                  condition is SpellCasterCondition or SpellCastCondition)
                              // "Whenever a player casts a spell, ...": every caster, so no caster condition is missing.
                              || castTrigger.Text.StartsWith("Whenever a player casts a spell, ", StringComparison.Ordinal)
                                ? null
                                : "the caster the sentence names is not represented on the trigger";
                        if (reason is not null)
                            unreadable.Add($"{line} ({reason})");
                    }

                    continue;
                }

                // A mana ability on a non-land is the same sentence a land uses. Llanowar Elves taps
                // for green, and a creature that cannot produce mana is a card a player would call
                // broken - it is the single most-read ability text in the game.
                if (TryReadManaAbility(card, line, out var manaAbility))
                {
                    abilities.Add(manaAbility);
                    continue;
                }

                // An artifact's own "{N}, {T}:" ability. Read here rather than in the land path
                // because it is not a land: Elixir of Immortality is in 21 of the 82 real Commander
                // decks and an artifact that gains life and does nothing else is a card nobody would
                // put in a deck on purpose.
                if (TryReadGraveyardShuffleAbility(card, line, out var utility))
                {
                    abilities.Add(utility);
                    continue;
                }

                // Und eine Aktivierung mit Kosten, die keine Manafähigkeit ist. Der Landpfad
                // hat diesen Zweig, seit die Länder ihn brauchten - und er gilt fuer jedes
                // Permanent, nicht nur fuer eines vom Typ Land. "Unbender Tine" tippt, um ein
                // Permanent zu enttippen, und eine Karte, die auf dem Feld liegt und nichts tut,
                // ist eine Karte, die niemand absichtlich in ein Deck legt.
                //
                // Gemessen, an den Karten selbst: Kher Keep (Land) hat eine Faehigkeit,
                // Staff of Zegon, Unbender Tine, Stun Sniper und Amulet of Kroog haben keine.
                var costAbility = ReadCostAbilityOnAnyPermanent(card, line);
                costAbility = OptionalLandAbility.Read(card, line) ?? costAbility;
                // "Level up {cost}": "{cost}: Put a level counter on ~. Activate only as a sorcery." (LevelUp).
                if (costAbility is null && LevelUp.CostOf(line) is { } levelCost && bandsRead is not null)
                    costAbility = ReadCostAbilityOnAnyPermanent(card, $"{levelCost}: Put a level counter on {card.Name}. Activate only as a sorcery.");

                if (costAbility is not null)
                {
                    abilities.Add(costAbility);
                    continue;
                }

                // Hybrid symbols in an activation cost: one variant per color split (CR 107.4e).
                if (HybridCostVariants.Read(card, line, ReadCostAbilityOnAnyPermanent) is { } hybridVariants)
                {
                    abilities.AddRange(hybridVariants);
                    continue;
                }

                // Clockwork reload: "{X}, {T}: Put up to X ... counters on ~. ... no more than N in total."
                if (ClockworkEndOfCombat.ReadReload(card, line) is { } clockworkReload)
                {
                    abilities.Add(clockworkReload);
                    continue;
                }

                // {X} in an activation cost: X announced while activating, the body read per X (XCostActivation).
                if (XCostActivation.Read(card, line, ReadCostAbilityOnAnyPermanent) is { } xActivation)
                {
                    abilities.Add(xActivation);
                    continue;
                }

                // Und eine Zeile ganz ohne Kosten: ein Zauber wie Colossal Might druckt
                // "Target creature gets +4/+2 and gains trample until end of turn" ohne
                // Doppelpunkt, weil ein Sofortwirkungszauber keine Aktivierung hat - er wird
                // bezahlt und wirkt. Der Zweig oben verlangt einen Doppelpunkt, also kam die
                // Karte unlesbar heraus, obwohl ihr Satz laesst sich lesen.
                //
                // Gemessen: 737 Karten dieser Form, alle vor diesem Zweig mit "1 unlesbar, 0
                // Faehigkeiten" gemeldet - und der Mustertreffer war da, er wurde nur nie gefragt.
                // Eine statische Faehigkeit auf einer Karte, die kein Zauber ist. Das ist der
                // Pfad fuer "Creatures you control have flying" - und er stand hier nicht, weil
                // ReadEffectWithoutCosts zwei Zeilen weiter bei Nicht-Zaubern auf null zurueck-
                // gibt, und diese Sorte Karte immer eine Kreatur, eine Aura oder eine Plane ist.
                //
                // 532 Karten drucken diese Form. Die Verteilung darunter ist flach - die groesste
                // Einzelform sind 48 "creatures you control get +1/+1" - also behaelt dieser
                // Zweig den einen Fall, der ohnehin der haeufigste traegt, und laesst die
                // Statistik-Aenderungen unangetastet, statt eine Zahl zu behaupten, die er nicht
                // liefert.
                if (ReadStaticKeywordGrant(line) is { } statically)
                {
                    abilities.Add(new StaticAbility(
                        $"{card.Id}:static{index}", line.Trim(), [statically]));
                    index++;
                    continue;
                }

                var ohneKosten = ReadEffectWithoutCosts(card, line);

                if (ohneKosten is not null)
                {
                    abilities.Add(ohneKosten);
                    continue;
                }

                // A keyword line is not an unreadable ability - it was read, as a keyword. Neither is
                // its reminder, nor a line that is only how the card looks. Only a line that claimed
                // to be an ability and was not taken is a gap worth counting; without that distinction
                // the report counts reminders and flavour as missing mechanics and stops meaning
                // anything. The exile additional cost (ExileCastCost) is paid by the cast machinery
                // (ValidatePlayCard / PayCastingCardCosts), not an ability of the card.
                if (!IsKeywordLine(card, line) && !IsReminderOnly(line) && !ExileCastCost.IsLine(line, card.Name) && !GiftCost.IsLine(line))
                    unreadable.Add(line);
            }

            return new Result(abilities, unreadable, keywords);
        }

        // A basic land carries no ability at all: the file gives it the type "Basic Land - Forest"
        // and the bare letter "G" as its text. The colour identity is in the type line, which is why
        // this has to read the type line and not just the text - every basic land in the game would
        // otherwise import as a land that produces nothing.
        var basic = BasicColorOf(card);
        if (basic is not null)
        {
            abilities.Add(TapForMana(card, basic.Value));
            return new Result(abilities, unreadable, keywords);
        }

        var landTriggerIndex = 0;
        // A Planet's station bands (Station): the non-land loop reads them above; a land takes the
        // same gate here, band activations conditioned on the charge counters (StationBandCondition).
        var landCraftRead = Station.Of(text) is { } landCraft
            && StaticCreatureGrants.ReadsBandLines(landCraft.Bands.SelectMany(band => band.Lines), card.Name,
                line => line.Contains(':') && ReadLandAbility(card, line) is ActivatedAbility)
            ? landCraft : null;
        // Split on xmage's "$", which is how it packs several abilities into one field.
        foreach (var part in text.Split('$'))
        {
            if (LandEntryRules.IsTappedClause(card.Name, card.Types, part)
                || LandEntryRules.TappedUnless(card.Name, card.Types, part) is not null
                || LandEntryRules.TappedIf(card.Name, card.Types, part) is not null
                || AsEntersLifePayment.Read(card.Name, card.Types, part) is not null
                || AsEntersReveal.Read(card.Name, card.Types, part) is not null
                || AsEntersColorChoice.Read(card.Name, card.Types, part) is not null
                || AsEntersBasicLandTypeChoice.Read(card.Name, card.Types, part)
                || OptionalUntapChoice.IsLine(part, card.Name)
                || AsEntersCreatureTypeChoice.Read(card.Name, card.Types, part)
                || AsEntersCopy.Read(card.Name, card.Types, part) is not null
                || card.Types.Contains(MagicCardTypes.Creature) && EntryCounterChoice.Read(part) is not null
                || MagicCardTypes.IsPermanent(card.Types) && EntryCounterChoice.IsGrantLine(part)
                || card.Types.Contains(MagicCardTypes.Creature) && Devour.Read(part) is not null
                || ShuffleInsteadOfGraveyard.IsLine(card.Name, part) || ExileInsteadOfGraveyard.IsLine(card.Name, part)
                || ZoneChangeReplacements.IsProgramLine(part, card.Name, card.Types)
                || SpentManaEntry.IsLine(card, part)
                || UncounterableSentence.Read(card.Name, part)) continue;
            // Legacy artifact lands spell out the land-play rule as a standalone reminder, not an ability.
            if (card.Types is [MagicCardTypes.Artifact, MagicCardTypes.Land]
                && part.Trim() == $"({card.Name} isn't a spell.)") continue;
            // "(Transforms from Storm the Vault.)" on a land back face is reminder text, as in the main loop (CR 207.2).
            if (Transforming.IsFace(card.Name, card.SetName, card.CollectorNumber)
                && part.Trim().StartsWith("(Transforms from ", StringComparison.Ordinal) && part.Trim().TrimEnd('/').EndsWith(')')) continue;
            // Dryad Arbor's reminder: a land creature is no spell, has summoning sickness and taps for its basic land type's mana
            // (CR 305.6, supplied by MagicRules' intrinsic land abilities) - reminder text, not an ability (CR 207.2).
            if (card.Types.Contains(MagicCardTypes.Creature) && LandCreatureReminder().Match(part.Trim()) is { Success: true } arbor
                && (arbor.Groups["who"].Value is "This land" || arbor.Groups["who"].Value == card.Name)
                && card.Types.Any(type => type.Split(' ').Contains(arbor.Groups["type"].Value switch
                    { "W" => "Plains", "U" => "Island", "B" => "Swamp", "R" => "Mountain", _ => "Forest" }, StringComparer.Ordinal))) continue;
            if (CyclingRecipe.TryReadAll(card, part) is { Count: > 0 } landCycling)
            {
                abilities.AddRange(landCycling);
                continue;
            }
            // Keyword lines of a land ("Exalted" on Cathedral of War, "Phasing" on Teferi's Isle)
            // and Graft on a land creature-to-be (Llanowar Reborn).
            if (IsKeywordLine(card, part))
            {
                foreach (var keyword in KeywordsOf(part.Trim()))
                    if (!keywords.Contains(keyword)) keywords.Add(keyword);
                continue;
            }
            if (Graft.Read(card, part) is { } landGraft)
            {
                abilities.Add(landGraft);
                continue;
            }
            // "Morph {cost}" on a land (Zoetic Cavern): MagicRules offers the face-down cast
            // and the face-up special action, like on any permanent.
            if (Morph.IsLine(part)) continue;
            if (Hideaway.ReadTrigger(card, part.Trim(), landTriggerIndex) is { } hideawayTrigger)
            {
                abilities.Add(hideawayTrigger);
                landTriggerIndex++;
                continue;
            }
            // Station on a Planet (see landCraftRead above): the keyword is the charge activation,
            // band lines are activations from their threshold on.
            if (landCraftRead is not null && Station.IsLine(part.Trim()))
            {
                abilities.Add(Station.Ability(card, part.Trim()));
                continue;
            }
            if (landCraftRead is not null && landCraftRead.BandLines.Contains(part.Trim()))
            {
                if (landCraftRead.Bands.FirstOrDefault(band => band.Lines.Contains(part.Trim())) is { } landStationBand
                    && ReadLandAbility(card, part.Trim()) is ActivatedAbility landStationAbility)
                    abilities.Add(new ActivatedAbility($"{landStationAbility.Id}:station{landStationBand.Min}", landStationAbility.Name, landStationAbility.Costs,
                        landStationAbility.Targets, landStationAbility.Effects, landStationAbility.Text, landStationAbility.CanActivateOnSelf,
                        [.. landStationAbility.Activation, new StationBandCondition(landStationBand.Min)], landStationAbility.IsManaAbility));
                continue;
            }
            // Path of Ancestry: the spent-mana rider rides in the tap-ability field; both abilities come from it.
            if (PathManaTriggers.Read(card, part.Trim(), landTriggerIndex) is { } pathTrigger)
            {
                abilities.Add(pathTrigger);
                landTriggerIndex++;
            }

            var ability = ReadLandAbility(card, part.Trim());

            if (ability is not null)
            {
                abilities.Add(ability);
                continue;
            }

            // A land's triggered abilities ("When this land enters, scry 1.") read like any permanent's (CR 603).
            if (part.Trim().StartsWith("When", StringComparison.Ordinal) || part.Trim().StartsWith("At ", StringComparison.Ordinal))
            {
                // As on any permanent, a generic single-target trigger is preferred over the legacy reader's shape (only the
                // generic shape is placed with its target), and the legacy shape gives way to a supported exact one.
                var landTrigger = (ExactTriggerFallback.Read(card, part.Trim(), landTriggerIndex) is { } landFallback
                        && TargetedTriggerBody.IsGeneric(landFallback) ? landFallback : null)
                    ?? PreferSupported(card, ExactCompoundBody(card, ReadTrigger(card, part.Trim(), landTriggerIndex)),
                        () => ExactTriggerFallback.Read(card, part.Trim(), landTriggerIndex))
                    ?? ExactTriggerFallback.Read(card, part.Trim(), landTriggerIndex);
                if (landTrigger is not null)
                {
                    abilities.Add(landTrigger);
                    landTriggerIndex++;
                    continue;
                }
            }

            // A land whose text is empty, or is only a reminder, needs no ability and is not a
            // failure. Anything else is a line the engine will not honour.
            if (part.Trim().Length > 0 && part.Trim() != "G" && part.Trim() != "W"
                && part.Trim() != "U" && part.Trim() != "B" && part.Trim() != "R")
                unreadable.Add(part.Trim());
        }

        return new Result(abilities, unreadable, keywords);
    }

    [GeneratedRegex(@"\A(?:<i>)?\((?<who>[^()]+?) isn't a spell, it's affected by summoning sickness, and it has ""\{(?:T|tap)\}: Add \{(?<type>[WUBRG])\}\.""\)(?:</i>)?\z",
        RegexOptions.CultureInvariant)]
    private static partial Regex LandCreatureReminder();

    /// <summary>
    /// The printed keywords on a card, in the engine's own spelling.
    /// </summary>
    /// <remarks>
    /// A printed line that is exactly one keyword name is a keyword. That is the rule, not a
    /// whitelist of what seems likely: xmage packs each keyword as its own "$"-separated field, and
    /// anything that is not exactly a keyword is left alone rather than guessed at. "Flying" is read;
    /// "Flying. This creature cannot be blocked by creatures with flying ability." is not a keyword
    /// line and is reported as unreadable, which is the honest answer.
    /// </remarks>
    /// <summary>
    /// The colours a printed "protection from ..." names, and nothing else.
    /// </summary>
    /// <remarks>
    /// <para>
    /// <b>Only fixed colours, and the refusal is the point.</b> 199 catalogue cards print
    /// "protection from red" or "protection from red and from green", and those are a fact about
    /// the card that the engine can honour without asking anyone anything. Another 61 print
    /// "protection from the color of your choice", which is a choice, and a choice needs somewhere
    /// to be stored before it can be an effect - reading it as protection from every colour would
    /// be a card protected from things its text never mentions, and reading it as a fixed colour
    /// would be a card that guessed.
    /// </para>
    /// <para>
    /// <b>"from red" is not the whole form.</b> The word "from" repeats on the second colour in
    /// real cards - "protection from red and from green" - and a pattern that stopped after the
    /// first would silently drop green from a card printed to protect from both.
    /// </para>
    /// </remarks>
    private static IReadOnlyList<string> ProtectionColorsOf(string text)
    {
        if (!text.Contains("protection", StringComparison.OrdinalIgnoreCase))
            return Array.Empty<string>();

        var farben = new List<string>();
        var rest = text;

        while (true)
        {
            var treffer = ProtectionFromPattern().Match(rest);

            if (!treffer.Success)
                break;

            farben.Add(treffer.Groups["color"].Value.ToLowerInvariant());
            rest = rest[(treffer.Index + treffer.Length)..];
        }

        return farben;
    }

    [GeneratedRegex(
        @"protection\s+from\s+(?<color>red|white|blue|black|green)\b",
        RegexOptions.IgnoreCase)]
    private static partial Regex ProtectionFromPattern();

    // "Protection from red", "Flying, protection from black", "Protection from black and from red": a keyword list.
    [GeneratedRegex(
        @"\A(?:[a-z]+(?: [a-z]+)?, )*protection from (?:red|white|blue|black|green)(?:,? and from (?:red|white|blue|black|green))*(?:(?:,| and) (?:[a-z]+(?: [a-z]+)?|protection from (?:red|white|blue|black|green)))*\z",
        RegexOptions.IgnoreCase)]
    private static partial Regex ProtectionKeywordLine();

    [GeneratedRegex(@"\Afrom (?:red|white|blue|black|green)\z", RegexOptions.IgnoreCase)]
    private static partial Regex FromColorPiece();

    public static IReadOnlyList<string> KeywordsOf(XmageCard card)
    {
        ArgumentNullException.ThrowIfNull(card);
        var text = XmageLegacyOracleCorrections.For(card) ?? card.OracleText;
        var keywords = KeywordsOf(text);
        // The older wording of indestructible: "~ is indestructible." (CR 702.12).
        return IsOwnIndestructibleLine(card, text) && !keywords.Contains(MagicKeywords.Indestructible)
            ? [.. keywords, MagicKeywords.Indestructible] : keywords;
    }

    private static bool IsOwnIndestructibleLine(XmageCard card, string text) =>
        text.Split('$').Select(field => ExactActivationBody.WithoutReminder(field.Trim()).Trim()).Any(field => field == card.Name + " is indestructible."
            || card.Name.Contains(',') && field == card.Name[..card.Name.IndexOf(',')] + " is indestructible.");

    private static IReadOnlyList<string> KeywordsOf(string oracleText, bool permanent = false)
    {
        var found = new List<string>();

        foreach (var part in oracleText.Split('$'))
        {
            var text = part.Trim();

            if (text.Length == 0)
                continue;

            // These fields describe the host's abilities, not keywords printed on the attachment.
            // Otherwise splitting "has flying and vigilance" incorrectly gives the source vigilance.
            if (text.StartsWith("Enchanted ", StringComparison.OrdinalIgnoreCase)
                || text.StartsWith("Equipped ", StringComparison.OrdinalIgnoreCase))
                continue;

            // xmage writes a keyword and its reminder in one field: "Vigilance (Attacking doesn't
            // cause this creature to tap.)". The keyword is what comes before the parenthesis, and
            // the parenthetical is the reminder text, not part of the keyword. A card that lists two
            // keywords has them in separate fields.
            var paren = text.IndexOf('(', StringComparison.Ordinal);
            var beforeParen = (paren >= 0 ? text[..paren] : text).Trim().TrimEnd('.').Trim();

            // "Flying. Creatures you control have flying." - die Keyword-Liste endet am ersten
            // Punkt, nicht am Ende des Satzes. Ohne diese Kuerzung sieht der Keyword-Leser einen
            // ganzen Satz, findet kein Schluesselwort darin, und die Karte verliert ihr Flying
            // UND ihren Grant - zwei Faehigkeiten an einem Punkt, und der Leser sah einen.
            //
            // Nach dem Punkt wird nur abgeschnitten, wenn dort ein neues Schluesselwort oder ein
            // neuer Satz beginnt: "First strike, then flying." ist eine Liste, keine zwei Saetze,
            // und ein Schnitt in der Mitte wuerde "flying" als eigenen Satz lesen - was harmlos
            // waere, weil es dasselbe Ergebnis hat. Der Fall, der wirklich stoert, ist der
            // Keyword-Satz am Anfang, und der faengt immer am Punkt.
            // Der Schnitt passiert nur, wenn der Rest ein EIGENER Satz ist - erkennbar an
            // "then" oder einem Substantiv, nicht an einem Komma. "First strike, then flying."
            // ist EINE Liste mit einem Komma und einem "then", und beide Woerter sind
            // Schluesselwoerter. Ein Schnitt an jedem Punkt nimmt "then flying" mit weg, und
            // die Karte verliert ein Schluesselwort das sie druckt - bei 8304 Karten mit einer
            // Keyword-Zeile.
            //
            // "first strike" faellt durch den Test, weil danach ein Komma und kein Substantiv
            // steht; "then flying" auch, weil "then" genau das Wort ist, an dem die beiden
            // sich unterscheiden. Der Punkt alleine ist kein Satzende.
            var punkt = beforeParen.IndexOf('.', StringComparison.Ordinal);

            if (punkt > 0)
            {
                var danach = beforeParen[(punkt + 1)..].Trim();

                if (danach.StartsWith("then ", StringComparison.OrdinalIgnoreCase))
                {
                    // "First strike, then flying" - eine Liste. Nichts abschneiden; der Keyword-
                    // Leser unten zerlegt sie an Komma und "then" von selbst.
                }
                else if (danach.Length > 0 && char.IsUpper(danach[0]))
                {
                    beforeParen = beforeParen[..punkt].Trim();
                }
            }

            // Protection traegt eine Farbe, und die gehoert mit ins Stichwort: "protection from red"
            // ist nicht dasselbe Wort wie "protection from green", und ein Listenelement, das nur
            // "protection" sagt, macht jede geschuetzte Karte gleich - das waere eine Regel, die
            // staerker ist als jede gedruckte. Das Format ist deshalb "protection from <farbe>".
            //
            // 199 Karten drucken eine feste Farbe oder zwei feste Farben. "protection from the
            // color of your choice" (61 Karten) bleibt draussen: das ist eine Wahl, und eine Wahl
            // braucht einen Ort, an dem sie steht - nicht eine Farbe, die jemand erfunden hat.
            // Only a keyword line grants the card protection: "Sacrifice ~: Enchanted creature ... gains protection from black"
            // or "{W}: Target creature gains protection from red" are instructions about other objects (CR 702.16).
            // Protection from a quality other than one colour ("protection from artifacts", "from Demons and from Dragons").
            if (ProtectionQuality.KeywordsOfLine(beforeParen) is { } qualityLine)
            {
                found.AddRange(qualityLine);
                continue;
            }
            if (ProtectionKeywordLine().IsMatch(beforeParen))
                foreach (var farbe in ProtectionColorsOf(beforeParen))
                {
                    found.Add(MagicKeywords.ProtectionColors.From(farbe));
                    continue;
                }

            var single = ReadKeywords.KeywordFor(beforeParen);

            if (single is not null)
            {
                found.Add(single);
                continue;
            }

            // A sentence that grants or conditions keywords ("As long as ~ is monstrous, it has hexproof and
            // indestructible") is not a keyword list: its last keyword is not printed on the card.
            if (permanent && System.Text.RegularExpressions.Regex.IsMatch(beforeParen, @"\b(?:has|have|gets?|gains?|lose|loses)\b|\AAs long as\b|\AIf\b"))
                continue;
            // "Flying and First strike" and "Flying, First strike" both occur; split on the separators
            // and take every part that is exactly a keyword.
            // "then" ist ein Fuellwort in einer Keyword-Liste, kein Schluesselwort und kein
            // Trennzeichen: "First strike, then flying" sind zwei Schluesselwoerter und ein
            // Komma. Ohne "then" im Trenner faellt das zweite Wort als "then flying" durch
            // und die Karte druckt ein Schluesselwort weniger als sie kann - still, weil sie
            // ja eine Faehigkeit hat.
            foreach (var piece in beforeParen.Split(
                         [", ", "; ", " and ", "then "], StringSplitOptions.RemoveEmptyEntries))
            {
                var wort = piece.Trim().TrimEnd('.').Trim();

                // "First strike, then flying" - nach dem Komma-Split haengt das "then" am
                // zweiten Stueck. Ohne das Abschneiden faellt "then flying" als ein Wort durch
                // und die Karte verliert ein Schluesselwort das sie druckt.
                if (wort.StartsWith("then ", StringComparison.OrdinalIgnoreCase))
                    wort = wort["then ".Length..].Trim();

                var keyword = ReadKeywords.KeywordFor(wort);

                if (keyword is not null)
                    found.Add(keyword);
            }
        }

        return found;
    }

    /// <summary>The printed keyword names, and the engine's spelling of each.</summary>
    public static class ReadKeywords
    {
        /// <summary>The keywords a card can carry, printed name first.</summary>
        private static readonly (string Printed, string Keyword)[] Known =
        {
            ("Flying", MagicKeywords.Flying),
            ("Trample", MagicKeywords.Trample),
            ("Vigilance", MagicKeywords.Vigilance),
            ("Haste", MagicKeywords.Haste),
            ("Deathtouch", MagicKeywords.Deathtouch),
            ("Lifelink", MagicKeywords.Lifelink),
            ("First strike", MagicKeywords.FirstStrike),
            ("Double strike", MagicKeywords.DoubleStrike),
            ("Reach", MagicKeywords.Reach),
            ("Menace", MagicKeywords.Menace),
            // Prowess is honoured by the cast-trigger rewrite of its printed line (ExactTriggerFallback)
            // and, on tokens, by the synthesized trigger in TokenRegistry.DefinitionOf.
            ("Prowess", MagicKeywords.Prowess),
            // Soulbond is honoured by the entry pairing choice and the live paired grants (Soulbond).
            ("Soulbond", MagicKeywords.Soulbond),
            // Enlist is honoured at attack declaration (Enlist): tap a greater-or-equal-power creature, counter on the attacker.
            ("Enlist", MagicKeywords.Enlist),
            ("Intimidate", MagicKeywords.Intimidate),
            ("Fear", MagicKeywords.Fear),
            ("Shadow", MagicKeywords.Shadow),
            ("Horsemanship", MagicKeywords.Horsemanship),
            ("Skulk", MagicKeywords.Skulk),
            ("Plainswalk", MagicKeywords.Plainswalk),
            ("Islandwalk", MagicKeywords.Islandwalk),
            ("Swampwalk", MagicKeywords.Swampwalk),
            ("Mountainwalk", MagicKeywords.Mountainwalk),
            ("Forestwalk", MagicKeywords.Forestwalk),
            ("Phasing", MagicKeywords.Phasing),
            ("Exalted", MagicKeywords.Exalted),
            ("Devoid", MagicKeywords.Devoid),
            ("Hexproof", MagicKeywords.Hexproof),
            ("Shroud", MagicKeywords.Shroud),
            ("Defender", MagicKeywords.Defender),
            ("Flash", MagicKeywords.Flash),
            ("Indestructible", MagicKeywords.Indestructible),
            // Honoured by MagicRules.CurrentSubtypeSymbols: every creature type, except face down (CR 702.73a, 708.2a).
            ("Changeling", MagicKeywords.Changeling),
            // Applied where source damage is dealt (MagicRules.DealSourceDamageToPermanent, ApplyPlayerDamage).
            ("Infect", MagicKeywords.Infect),
            ("Wither", MagicKeywords.Wither),
            // Speed (CR 702.178): the permanent grants its controller the speed counter rules (SpeedRules).
            ("Start your engines!", MagicKeywords.StartYourEngines),
            // Attack bands and the defending player's damage division (MagicRules.AttackBands, BlockerDamage) read the keyword.
            ("Banding", MagicKeywords.Banding),
            // The day/night designation turns these transforming faces (DayNight, CR 702.145).
            // The flanking trigger is BlockedTriggers' FlankingEffect; the keyword lets other flankers resist it.
            ("Flanking", MagicKeywords.Flanking),
            ("Daybound", MagicKeywords.Daybound),
            ("Nightbound", MagicKeywords.Nightbound),

            // "Cascade" is printed on real cards and is deliberately
            // absent here: the rules module has no behaviour for it, so a card carrying it gets
            // no keyword at all. Reading a keyword nothing implements would make the card look
            // handled in a log and a card list while behaving exactly as a vanilla creature.
        };

        /// <summary>
        /// The supported plain keywords plus protection with its colour.
        /// </summary>
        /// <remarks>
        /// <para>
        /// <b>Protection is a keyword with a parameter, and that is a new shape for this set.</b>
        /// Every other entry is a bare word, so the set was built from the printed-name table
        /// alone - and "protection:red" failed the membership test and was thrown away, which is why
        /// Repentant Blacksmith arrived with no keyword and its line in the unread list. The rule
        /// this set documents is the right one - a keyword nothing honours must not be granted -
        /// and the set has to be the complete list of honoured keywords, not only the parameterless
        /// ones.
        /// </para>
        /// </remarks>
        private static readonly HashSet<string> Set = Known
            .Select(k => k.Keyword)
            .Concat(MagicKeywords.ProtectionColors.All.Select(MagicKeywords.ProtectionColors.From))
            .ToHashSet(StringComparer.Ordinal);

        /// <summary>True when the engine honours this keyword.</summary>
        public static bool Add(string keyword) => Set.Contains(keyword) || ProtectionQuality.IsKeyword(keyword);

        /// <summary>The engine's spelling of a printed keyword, or null when it is not one.</summary>
        public static string? KeywordFor(string printed)
        {
            foreach (var (name, keyword) in Known)
            {
                if (printed.Equals(name, StringComparison.OrdinalIgnoreCase))
                    return keyword;
                if (printed.Length > name.Length && printed.StartsWith(name, StringComparison.OrdinalIgnoreCase))
                {
                    var rest = printed[name.Length..].TrimStart();
                    if (rest.Length == 0 || rest[0] is '(' or '<')
                        return keyword;
                }
            }

            // Narrow catalogue typo normalization.
            if (printed.Equals("deahtouch", StringComparison.OrdinalIgnoreCase))
                return MagicKeywords.Deathtouch;

            return null;
        }
    }

    /// <summary>
    /// "At the beginning of your upkeep, flip a coin. If you lose the flip, ..." - the trigger form,
    /// and most of the coin-flip cards in the catalogue: 23 of the 110.
    /// </summary>
    /// <remarks>
    /// <para>
    /// <b>Anchored at "at the beginning of", because the rest of the sentence depends on it.</b> Every
    /// one of those cards has the same shape, and a pattern that matched the flip anywhere would also
    /// match a card that flips as an effect - which is a different rule with a different timing, read
    /// by a different branch.
    /// </para>
    /// <para>
    /// <b>"your upkeep" and not "each upkeep".</b> The step belongs to the controller's turn, and
    /// who owns the turn is not this pattern's question - the rules module already answers it when
    /// it collects step triggers.
    /// </para>
    /// </remarks>
    /// <remarks>
    /// <para>
    /// <b>Anchored at "flip a coin", not at "at the beginning of".</b> The caller has already cut
    /// the step name off - it passes what follows "at the beginning of your upkeep" - so a pattern
    /// that expected the whole sentence would never match. Anchoring here instead is also correct
    /// on its own terms: this branch is reached only when a step trigger was recognised, so the
    /// timing is already established and re-reading it would be a second opinion about something
    /// the caller already decided.
    /// </para>
    /// </remarks>
    [GeneratedRegex(
        @"^flip a coin\.?\s*(?:(?:if you (?<result>win|lose) the flip)|"
        + @"(?:if it comes up (?<side>heads|tails)))[,]?\s*(?<rest>.+?)\s*\.?\s*$",
        RegexOptions.IgnoreCase | RegexOptions.Singleline)]
    private static partial Regex UpkeepCoinFlipText();

    /// <summary>
    /// "Whenever a creature attacks" - the largest missing trigger in the catalogue.
    /// </summary>
    /// <remarks>
    /// <para>
    /// <b>2485 cards print it, and none of the eleven trigger types was it.</b> That is why Skyclaw
    /// Thrash and its two thousand siblings were unread: the sentence is a CR 603 trigger and the
    /// engine had no word for it. Adding the word is most of the work.
    /// </para>
    /// <para>
    /// <b>Three subjects, because three sentences mean the same thing.</b> "Whenever a creature
    /// attacks" fires for any attacker, "Whenever <em>this</em> attacks" only for its own, and
    /// "Whenever a creature you control attacks" only for its controller's. A single pattern that
    /// took the subject out would have to decide what to do with it, and getting that wrong makes a
    /// card fire for someone else's attack - which is the kind of bug that looks like a rules
    /// dispute and is a parser.
    /// </para>
    /// </remarks>
    [GeneratedRegex(
        @"^whenever (?<subject>a creature|this|this creature|a creature you control|"
        + @"a creature an opponent controls|one or more creatures|another creature) "
        + @"(?<verb>attacks|blocks)\s*,\s*(?<rest>.+?)\s*\.?\s*$",
        RegexOptions.IgnoreCase | RegexOptions.Singleline)]
    private static partial Regex AttacksTriggerText();

    /// <summary>"At the beginning of your upkeep" and the other step triggers.</summary>
    [GeneratedRegex(
        @"^At the beginning of (?:your |you |each of your (?=\w+ main phases\b)|each player's |each opponent's |each |the )?(?<step>untap|upkeep|draw|precombat main|first main|combat|postcombat main|second main|end)(?: (?:step|phases?))?\b",
        RegexOptions.IgnoreCase)]
    private static partial Regex StepTriggerText();

    /// <summary>
    /// The event in "When you cast a spell" and its siblings, up to where the effect begins.
    /// </summary>
    /// <remarks>
    /// <para>
    /// <b>The event ends at the first comma, not at the first verb.</b> A lazy quantifier with a
    /// verb list as its lookahead reads "you control attacks alone" as the event of "Whenever a
    /// creature you control attacks alone" - the whole clause, including the subject, because
    /// "gets" is not in the list. Then the trigger lookup looks for "attacks" in that text, finds
    /// it, and builds a trigger whose name is a clause. The comma is the only boundary the printed
    /// text actually gives.
    /// </para>
    /// <para>
    /// <b>Or at "you" followed by a verb, for the sentences with no comma.</b> "Whenever you draw
    /// a card" has one clause and no comma; without this the event would run to the end of the
    /// sentence and there would be nothing left to read.
    /// </para>
    /// </remarks>
    [GeneratedRegex(
        @"^(?:whenever|when)\s+"
        + @"(?<event>[a-z][a-z' ]{2,40}?)"
        // Komma: das Ereignis endet. Zweite Alternative: ein Verb direkt nach "you", fuer die
        // Ein-Klausel-Saetze ohne Komma.
        + @"(?=\s*,\s|\s+you\s+(?:cast|draw|discard|gain|lose|sacrifice|put|return|"
        + @"counter|target|attack|activate|tap|untap|search|exile|reveal|shuffle))",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex CastAndStateEventText();

    [GeneratedRegex(
        @"^(?:When|Whenever) (?<qualifier>this|another|one|a|an) (?<kind>creature|permanent|land|planeswalker|artifact|enchantment)(?<rest>.*?)(?<event>dies|enters the battlefield|leaves the battlefield|attacks|is put into a graveyard from anywhere)",
        RegexOptions.IgnoreCase)]
    private static partial Regex EventTriggerText();


    /// <summary>Which step a printed trigger names, and which of the core's triggers that is.</summary>
    /// <remarks>
    /// Each step gets the trigger that fires in exactly that step. Mapping upkeep, draw and both main
    /// phases all onto <see cref="TriggerType.OnTurnStart"/> would be tidy and wrong: the engine fires
    /// that trigger in the untap step, so "at the beginning of your upkeep, draw a card" would draw
    /// before the untap, and every card that says it would be a card the engine gets a turn early.
    /// </remarks>
    /// <summary>
    /// Reads "Whenever a creature attacks, ..." into a triggered ability, or null when the
    /// sentence is not one this knows.
    /// </summary>
    /// <param name="card">The card the ability belongs to, for its id.</param>
    /// <param name="text">The printed sentence.</param>
    /// <param name="line">The field's index, so the id is unique per sentence.</param>
    /// <remarks>
    /// <para>
    /// <b>The subject is a condition, not part of the trigger.</b> CR 603.6b says "whenever a
    /// creature attacks" fires for any attacker; the printed subject narrows which. Putting it in a
    /// condition rather than in the trigger type is what lets one trigger type serve all six
    /// subjects - and a trigger type per subject would be six types where the rules have one.
    /// </para>
    /// <para>
    /// <b>Refuses when the tail is unreadable.</b> A trigger with no body is a card that waits and
    /// then does nothing, which is a card that appears to work and does not.
    /// </para>
    /// </remarks>
    public static TriggeredAbility? ReadAttacksTrigger(
        XmageCard card, string text, int index)
    {
        ArgumentNullException.ThrowIfNull(card);

        var match = AttacksTriggerText().Match(text.Trim());

        if (!match.Success)
            return null;

        var schwanz = match.Groups["rest"].Value.Trim().TrimEnd('.');
        var body = SpellInterpreter.ReadBody(schwanz);

        if (body is null || body.Effects.Count == 0)
            return null;

        var verb = match.Groups["verb"].Value.Equals("blocks", StringComparison.OrdinalIgnoreCase)
            ? TriggerType.OnBlocks
            : TriggerType.OnAttacks;

        return new TriggeredAbility(
            $"{card.Id}:atk{index}",
            $"{match.Groups["subject"].Value} {match.Groups["verb"].Value}",
            verb,
            Array.Empty<ICost>(),
            body.Targets,
            body.Effects,
            text,
            new ICondition[] { new AttackingSubjectCondition(match.Groups["subject"].Value) });
    }

    public static (TriggerType Trigger, string Phase)? StepTriggerOf(string text)
    {
        var match = StepTriggerText().Match(text.Trim());

        if (!match.Success)
            return null;

        var step = match.Groups["step"].Value.ToLowerInvariant();

        // "at the beginning of your precombat main phase" names the step and then the word "phase",
        // because the main phases are called phases and the others are called steps. The group
        // already stopped before that word; this is here so the switch below only ever sees a step.
        return step switch
        {
            "untap" => (TriggerType.OnUntapStep, nameof(MagicPhase.Untap)),
            "upkeep" => (TriggerType.OnTurnStart, nameof(MagicPhase.Upkeep)),
            "draw" => (TriggerType.OnTurnEnd, nameof(MagicPhase.Draw)),

            // The two main phases. Mapped to OnTurnEnd because the rules module collects them as
            // "a step has begun and a card is listening to it", and the step the ability names is
            // what separates a precombat trigger from a postcombat one. Nothing collects
            // OnTurnEnd during a main phase, so a trigger mapped there never fires - which is what
            // made Black Market, in 14 of the 82 decks, an enchantment that counts and never pays.
            // "first main phase" / "second main phase" are the current Oracle names of the two main phases.
            "precombat main" or "first main" => (TriggerType.OnTurnEnd, nameof(MagicPhase.PrecombatMain)),
            "combat" => (TriggerType.OnCombatDamageDealt, nameof(MagicPhase.Combat)),
            "postcombat main" or "second main" => (TriggerType.OnTurnEnd, nameof(MagicPhase.PostcombatMain)),
            "end" => (TriggerType.OnTurnEnd, nameof(MagicPhase.End)),
            _ => null,
        };
    }

    /// <summary>
    /// The "unless ... pays" condition, or null when the sentence has none this reads.
    /// </summary>
    /// <remarks>
    /// <para>
    /// 378 cards in the printed catalogue print "unless ... pays", and the fixed numbers are 178 of
    /// them. This is the largest single block of forms left, and it is one sentence with two names
    /// in it: who pays, and how much.
    /// </para>
    /// <para>
    /// Only the fixed numbers are read. "{X}" and "for each creature they control" are named, not
    /// answered, because answering them means building a value that reads the board and a question
    /// that has to be put to a player - and a condition that is half-read is a card that pays the
    /// wrong amount, which is worse than a card that refuses.
    /// </para>
    /// <para>
    /// The payer is the part that has to be right, because getting it wrong means asking nobody.
    /// "its controller" and "that player" are separate: the first is the controller of the thing the
    /// sentence is about, the second is the player the sentence names.
    /// </para>
    /// </remarks>
    public static UnlessPaymentCondition? UnlessPaymentOf(string text) => UnlessPrice.Read(text);

    /// <summary>
    /// The printed condition on a "whenever ... casts ..." sentence.
    /// </summary>
    /// <remarks>
    /// <para>
    /// Three answers from one sentence, and each of them is a printed word rather than a guess:
    /// "an opponent" makes it watch the others, "noncreature" narrows the kind, and "first" or
    /// "second" says which one in the sequence.
    /// </para>
    /// <para>
    /// A sentence with none of them watches every spell every player casts - which is what
    /// "Whenever a spell is cast" prints, and it is rarer than it looks. Defaulting to "opponent"
    /// would be right most of the time and silently wrong in the cases that matter, so the default
    /// follows the text: no "I" in the sentence means the caster is whoever caused it.
    /// </para>
    /// </remarks>
    // The event markers after which a trigger sentence's body starts. A card name may contain a comma, so the body is found
    // after the event, not after the first comma.
    private static readonly string[] TriggerBodyMarkers =
        [" dies, ", " spell, ", " to a player, ", " to an opponent, ", " enters the battlefield, ", " enters, ", " attacks, "];

    /// <summary>
    /// Replaces a compound body the shared reader shortened ("you gain 1 life and draw a card" read as the life alone) with the
    /// exact clause list, when every clause is a known instruction. Single-clause bodies and targeted abilities are unchanged.
    /// </summary>
    private static ICardAbility? ExactCompoundBody(XmageCard card, ICardAbility? read)
    {
        // "Whenever another creature enters ..." was read as this permanent's own entry trigger (Soul Warden gained life for
        // itself and never for another creature). It is a watcher, or it is not read at all.
        if (read is TriggeredAbility { Trigger: TriggerType.OnEnterBattlefield } watched && EntryWatcher.Head(watched.Text, card.Name) is not null)
            return EntryWatcher.Read(card, watched.Text, watched.Id);
        if (read is not TriggeredAbility { Targets.Count: 0, Costs.Count: 0 } trigger) return read;
        if (ExactSelfAttackTrigger.Rewrite(card.Name, trigger) is { } attack) return attack;
        var marker = TriggerBodyMarkers.FirstOrDefault(m => trigger.Text.Contains(m, StringComparison.Ordinal));
        if (marker is null || ExactTriggerBody.BodyAfter(trigger.Text, marker) is not { } body
            // "it" names the source only when the event is about the source; in "Whenever a creature you control attacks,
            // it gets +2/+0" it is the attacker.
            || !ExactTriggerBody.ItIsTheSource(trigger.Text[..trigger.Text.IndexOf(marker, StringComparison.Ordinal)], card.Name, body)
            || ExactTriggerBody.Read(body, card.Name) is not { Count: >= 1 } effects) return read;
        // The shared reading dropped the scry ("you gain 2 life and scry 1" became the life alone); the whole program cannot
        // be asked, so the sentence stays unread rather than performed in part.
        if (ExactTriggerBody.HasUnanswerableScry(effects)) return null;
        // A single clause is only replaced where the shared reader's version is wrong: "each opponent loses N life" was
        // read as one opponent's life change, which has no answer with more than two players.
        if (effects.Count == 1 && effects[0] is not (ChangeLifeForEachEffect or DrainEachEffect)) return read;
        return new TriggeredAbility(trigger.Id, trigger.Name, trigger.Trigger, trigger.Costs, trigger.Targets, effects, trigger.Text,
            trigger.Conditions, trigger.NeedsOnBattlefield, trigger.Step);
    }

    public static SpellCastCondition SpellCastConditionOf(string text)
    {
        var lower = text.ToLowerInvariant();

        var watcher = lower.Contains("you cast", StringComparison.Ordinal)
            ? SpellCastWatcher.You
            : SpellCastWatcher.Opponent;

        var filter = lower.Contains("noncreature", StringComparison.Ordinal)
            ? SpellCastFilter.Noncreature
            : lower.Contains("creature spell", StringComparison.Ordinal)
                ? SpellCastFilter.Any
                : SpellCastFilter.Any;

        var ordinal = 0;

        if (lower.Contains("second", StringComparison.Ordinal))
            ordinal = 1;
        else if (lower.Contains("third", StringComparison.Ordinal))
            ordinal = 2;

        return new SpellCastCondition(watcher, filter, ordinal);
    }

    /// <summary>
    /// What a spell-cast sentence prints that <see cref="SpellCastCondition"/> cannot hold, or null
    /// when the condition says everything the sentence says.
    /// </summary>
    /// <remarks>
    /// Only the event's own qualifiers are checked here - who cast it and which spell it watches. The
    /// condition models "you"/"an opponent", "noncreature" and the first/second/third count; a colour
    /// or any other card type is a rule the card prints and the engine would ignore, so the caller is
    /// told which word was dropped instead of being handed a trigger that fires too often.
    /// </remarks>
    public static string? DroppedSpellCastQualifier(string text)
    {
        var lower = text.ToLowerInvariant();
        if (!lower.Contains("cast", StringComparison.Ordinal)) return null;
        var colour = SpellCastColour().Match(lower);
        if (colour.Success) return $"a {colour.Groups["colour"].Value} spell";
        var kind = SpellCastCardType().Match(lower);
        if (kind.Success) return $"a {kind.Groups["type"].Value} spell";
        return null;
    }

    [System.Text.RegularExpressions.GeneratedRegex(
        @"(?<!non)\b(?<colour>black|blue|green|red|white)\s+spell",
        System.Text.RegularExpressions.RegexOptions.IgnoreCase | System.Text.RegularExpressions.RegexOptions.CultureInvariant)]
    private static partial System.Text.RegularExpressions.Regex SpellCastColour();

    [System.Text.RegularExpressions.GeneratedRegex(
        @"(?<!non)\b(?<type>creature|artifact|instant|sorcery|enchantment|planeswalker|tribal|hero|scheme|conspiracy|battle)(?:\s+spell)?\b",
        System.Text.RegularExpressions.RegexOptions.IgnoreCase | System.Text.RegularExpressions.RegexOptions.CultureInvariant)]
    private static partial System.Text.RegularExpressions.Regex SpellCastCardType();

    /// <summary>
    /// Which of the core's triggers a printed "when ..." sentence names.
    /// </summary>
    /// <remarks>
    /// Null when the sentence is about something the engine has no trigger for. That is the honest
    /// answer for most of them, and guessing would be worse: a "whenever an opponent casts a spell"
    /// ability read as a spell-cast trigger would fire on the caster's own spells, which is not a
    /// small error to find in a replay.
    /// </remarks>
    public static TriggerType? EventTriggerOf(string text)
    {
        var t = text.Trim();
        var lower = t.ToLowerInvariant();

        // "When you cast a spell" steht VOR dem Sterbe-Zweig, und zwar weil "cast" sonst in
        // keinem der Ereigniswoerter vorkommt und die Funktion null zurueckgibt - die
        // haeufigste Trigger-Anweisung im Spiel, mit keinem Zweig.
        //
        // "you cast" und nicht "cast": "When a creature casts" gibt es nicht, aber "Whenever you
        // cast an artifact" ist eine Ability, die den Text selbst ausloest, und der Unterschied
        // zwischen beiden ist die Ausnahme, nicht die Regel.
        if (lower.Contains("you cast", StringComparison.Ordinal))
            return TriggerType.OnSpellCast;

        if (lower.Contains("dies", StringComparison.Ordinal) || lower.Contains("put into a graveyard", StringComparison.Ordinal))
            return TriggerType.OnDestroyed;

        if (lower.Contains("enters the battlefield", StringComparison.Ordinal))
            return TriggerType.OnEnterBattlefield;

        if (lower.Contains("leaves the battlefield", StringComparison.Ordinal))
            return TriggerType.OnLeavesBattlefield;

        // Farsight Mask: "Whenever a source an opponent controls deals damage to you, ..."
        if (lower.Contains("deals damage to you", StringComparison.Ordinal))
            return TriggerType.OnDealtDamageToPlayer;

                // "attacks" und "deals combat damage" sind ZWEI Ereignisse an ZWEI Zeitpunkten, und der
        // Unterschied ist der ganze Unterschied zwischen den Karten, die sie drucken.
        //
        //   "Whenever enchanted creature attacks"        - Shiny Impetus. feuert BEVOR der
        //                                                       Verteidiger Blocker waehlt.
        //   "Whenever enchanted creature deals combat
        //    damage to a player"                          - Curiosity. feuert NACH dem Schaden.
        //
        // Beide auf denselben Typ zu legen hiesse, dass eine Karte zur falschen Zeit ausloest. Bei
        // "Shiny Impetus" waere das der Unterschied zwischen einer Karte, die den Verteidiger bindet,
        // und einer, die nach der Schadensfrage zu spaet kommt, um etwas zu aendern - und zu spaet
        // heisst hier: nach dem Spielzugschaden.
        //
        // "deals combat damage" wird deshalb ZUERST geprueft. Wer zuerst auf "attacks" prueft, laesst
        // "deals combat damage" am Angriffstrigger vorbeikommen, und die Reihenfolge entscheidet
        // die Karte.
        if (lower.Contains("deals combat damage", StringComparison.Ordinal)
            || lower.Contains("deals damage", StringComparison.Ordinal))
        {
            return TriggerType.OnCombatDamageDealt;
        }

        if (lower.Contains("attacks", StringComparison.Ordinal))
            return TriggerType.OnDeclaredAsAttacker;

        // "Whenever an opponent casts their first noncreature spell each turn" - CR 603.2.
        //
        // Ohne diesen Zweig war jede Karte, die auf einen Zauber wartet, eine Karte, die nichts tat:
        // der Typ TriggerType.OnSpellCast war deklariert, aber kein "casts" im Text erreichte ihn,
        // und 59 Karten in der Testsammlung (19 davon Esper Sentinel) blieben damit stehen.
        if (lower.Contains("casts", StringComparison.Ordinal)
            && (lower.Contains("opponent", StringComparison.Ordinal) || lower.Contains("you cast", StringComparison.Ordinal)))
            return TriggerType.OnSpellCast;

        return null;
    }

    /// <summary>
    /// Whether a death sentence's subject is the card itself - "When Onulet dies", "When this
    /// creature dies", "When this permanent dies".
    /// </summary>
    /// <remarks>
    /// The subject is what separates "When this creature dies, draw a card" from "Whenever another
    /// creature dies, you may gain 1 life". Both are read as <see cref="TriggerType.OnDestroyed"/>,
    /// and the trigger engine collects by walking the battlefield: only the first is a sentence
    /// about the card's own death, and only the first can be collected from the permanent that just
    /// died. The card's name is the printed subject for most cards - "When Solemn Simulacrum dies" -
    /// because the catalogue does not rewrite a name to "this creature".
    /// </remarks>
    internal static bool DemisesItself(string cardName, string text)
    {
        var trimmed = text.Trim();

        foreach (var subject in new[] { "this creature", "this permanent", "this artifact", cardName })
        {
            if (trimmed.StartsWith($"When {subject} dies", StringComparison.OrdinalIgnoreCase)
                || trimmed.StartsWith($"Whenever {subject} dies", StringComparison.OrdinalIgnoreCase))
                return true;
        }

        return false;
    }

    /// <summary>"a basic land card" - the search filter, checked before the effect is read.</summary>
    [GeneratedRegex(@"search your library", RegexOptions.IgnoreCase)]
    private static partial Regex SearchLibrary();

    /// <summary>
    /// The part of a trigger sentence that says what it does, which is everything after the event.
    /// </summary>
    /// <remarks>
    /// A trigger reads as "when &lt;event&gt;, &lt;what it does&gt;", and only the second half is an
    /// instruction. Matching the effect against the whole sentence never matches, because the
    /// sentence starts with "when" - which is why "When Solemn Simulacrum dies, you may draw a
    /// card" was dropped while "When this creature dies, draw a card" was read, when the two say
    /// the same thing.
    /// </remarks>
    private static string AfterEventClause(string text)
    {
        var lower = text.ToLowerInvariant();
        var marker = lower.IndexOf(',');

        // No comma: the whole sentence is the clause, which is what "When this creature dies draw a
        // card" prints. An event trigger without one is rare enough not to be worth refusing.
        if (marker < 0)
            return text;

        return text[(marker + 1)..].Trim();
    }

    /// <summary>"draw a card" - the one trigger effect the engine already runs.</summary>
    /// <remarks>
    /// "you may draw a card" is the same instruction as "draw a card" with the decision moved in
    /// front of it. The rules do not make it a different effect, so the reader does not either: a
    /// player who may decline is a player who answers, and the answer is not what the effect says.
    /// </remarks>
    [GeneratedRegex(@"^(?:you )?(?:may |choose whether to )?draw a card\.?", RegexOptions.IgnoreCase)]
    private static partial Regex DrawACard();

    /// <summary>
    /// The whole printed sentence of a fixed draw, optionally followed by the life loss printed with
    /// it: "draw a card", "you draw two cards and you lose 2 life".
    /// </summary>
    /// <remarks>
    /// <para>
    /// Consume the whole mandatory instruction. A draw prefix must not discard life loss,
    /// discard choices, computed quantities or delayed timing. Optional draws need a separate
    /// decision and are not represented by this effect list.
    /// </para>
    /// <para>
    /// The count is a printed word and is read as one. Restricting it to "a" meant Phyrexian
    /// Gargantua's "you draw two cards and you lose 2 life" was not read at all, while restricting
    /// it to four keeps an "X" or a computed count out of a reader that cannot evaluate one.
    /// </para>
    /// </remarks>
    [GeneratedRegex(
        @"\A(?:you )?draw (?<count>a|one|two|three|four) cards?(?: and (?:you )?lose (?<loss>[1-9][0-9]*) life)?\.?\z",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex DrawAndLifeBody();

    [GeneratedRegex(@"\A(?:you )?(?:may |choose whether to )?draw\b[^$]*\bloses?\b[^$]*\blife\b",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex DrawLifeActivationCandidate();

    /// <summary>The effects of a complete fixed draw, or null when the sentence says more.</summary>
    private static IReadOnlyList<IEffect>? ReadDrawAndLifeBody(string text)
    {
        var match = DrawAndLifeBody().Match(text.Trim());
        if (!match.Success) return null;

        var count = match.Groups["count"].Value.ToLowerInvariant() switch
        {
            "a" or "one" => 1,
            "two" => 2,
            "three" => 3,
            "four" => 4,
            _ => 0,
        };
        if (count == 0) return null;

        if (!match.Groups["loss"].Success) return new IEffect[] { new DrawCardsEffect(count) };
        if (!int.TryParse(match.Groups["loss"].Value, System.Globalization.NumberStyles.None,
                System.Globalization.CultureInfo.InvariantCulture, out var loss)) return null;
        return new IEffect[] { new DrawCardsEffect(count), new ChangeLifeEffect(-loss) };
    }

    /// <summary>
    /// A mandatory beginning-of-step draw. The step certification still accepts one card only, so
    /// this wrapper keeps that rule while sharing the reader with the event path.
    /// </summary>
    /// <remarks>
    /// Neither this wrapper nor the shared reader implements optional choices. The existing step
    /// contract additionally limits the draw count to one.
    /// </remarks>
    private static IReadOnlyList<IEffect>? ReadMandatoryStepDrawBody(string text)
    {
        if (text.Contains("may", StringComparison.OrdinalIgnoreCase)
            || text.Contains("choose whether", StringComparison.OrdinalIgnoreCase)) return null;
        var body = ReadDrawAndLifeBody(text);
        return body is [DrawCardsEffect { Count: 1 }, ..] ? body : null;
    }

    internal static bool IsSupportedBeginningStepDraw(TriggeredAbility ability)
    {
        var step = StepTriggerOf(ability.Text);
        if (step is null || step.Value.Trigger != ability.Trigger || step.Value.Phase != ability.Step
            || ability.Step is not (nameof(MagicPhase.Untap) or nameof(MagicPhase.Upkeep) or nameof(MagicPhase.End))) return false;
        var header = StepTriggerText().Match(ability.Text);
        var expected = ReadMandatoryStepDrawBody(ability.Text[header.Length..].TrimStart(' ', ',').Trim());
        return expected is not null && expected.Count == ability.Effects.Count
            && expected.Select((effect, index) => effect switch
            {
                DrawCardsEffect draw => ability.Effects[index] is DrawCardsEffect actual && actual.Count == draw.Count,
                ChangeLifeEffect life => ability.Effects[index] is ChangeLifeEffect actual && actual.Amount == life.Amount,
                _ => false,
            }).All(matches => matches);
    }

    /// <summary>
    /// Reads a trigger whose whole effect is a single known action.
    /// </summary>
    /// <remarks>
    /// Deliberately narrow. A trigger is read only when the sentence after the comma is exactly one
    /// effect the engine implements, with no condition and no choice. The "at the beginning of your
    /// upkeep" lines in the catalogue are mostly <em>not</em> like that - seven of the most common
    /// are "if you control a creature with power 4 or greater" - and reading one of those as a plain
    /// trigger would fire an ability that should not have fired, which is the kind of bug a player
    /// blames on the rules rather than on the import.
    /// </remarks>
    /// <summary>
    /// The chapter a printed sentence names, or null when it names none.
    /// </summary>
    /// <remarks>
    /// <para>
    /// Both printed forms, because xmage writes both: "I -- Target opponent" and "I — Mill three
    /// cards" appear in the same catalogue. A pattern for one of them would report 231 of 307
    /// Sagas as having no chapters - a number that is right and a conclusion that is wrong.
    /// </para>
    /// <para>
    /// Only the roman numerals a Saga actually uses. "I" through "VI" is more than any printed card
    /// needs and stops a card whose effect text happens to start with a capital I from being read as
    /// a chapter.
    /// </para>
    /// </remarks>
    private static bool IsDeckConstructionOnly(string line)
    {
        var text = System.Text.RegularExpressions.Regex.Replace(line, @"\s*\([^)]*\)", string.Empty).Trim().TrimEnd('.');
        return text is "Partner" or "Choose a Background" or "Doctor's companion" or "Friends forever"
            || (text.StartsWith("Partner--", StringComparison.Ordinal) || text.StartsWith("Partner\u2014", StringComparison.Ordinal)
                || text.StartsWith("Partner \u2014 ", StringComparison.Ordinal)) && !text.Contains(" with ", StringComparison.Ordinal);
    }

    public static int? SagaChapterOf(string text)
    {
        var trimmed = text.TrimStart();

        foreach (var (token, chapter) in ChapterTokens)
        {
            if (!trimmed.StartsWith(token, StringComparison.Ordinal))
                continue;

            // "III" beginnt mit "II" - also muss die Grenze stimmen, nicht nur der Anfang.
            var rest = trimmed[token.Length..];

            if (rest.Length > 0 && !rest.StartsWith(" --", StringComparison.Ordinal)
                && !rest.StartsWith(" \u2014", StringComparison.Ordinal)
                && !char.IsWhiteSpace(rest[0]))
            {
                continue;
            }

            return chapter;
        }

        return null;
    }

    /// <summary>Chapter tokens in both printed forms, longest first so "III" wins over "II".</summary>
    private static readonly (string Token, int Chapter)[] ChapterTokens =
    {
        ("VI \u2014", 6), ("V \u2014", 5), ("IV \u2014", 4), ("III \u2014", 3), ("II \u2014", 2), ("I \u2014", 1),
        ("VI --", 6), ("V --", 5), ("IV --", 4), ("III --", 3), ("II --", 2), ("I --", 1),
    };

    /// <summary>
    /// Reads one chapter of a Saga into a triggered ability whose condition is its chapter number.
    /// </summary>
    /// <remarks>
    /// <para>
    /// The chapter is a condition on an <see cref="TriggerType.OnChapter"/> trigger, not a number
    /// baked into the effect. Chapter II of a Saga is the same effect whichever way the permanent
    /// got there - it entered, or it gained a counter - and a card whose effect carried "chapter 2"
    /// would have to be re-read for every chapter, which is a card per chapter instead of one card
    /// with a counter.
    /// </para>
    /// <para>
    /// Null when the chapter's own sentence cannot be read. A Saga with one unread chapter stays
    /// unreadable rather than losing that chapter silently - five chapters of which four work is a
    /// card that looks complete and is not.
    /// </para>
    /// </remarks>
    private static TriggeredAbility? ReadSagaChapter(XmageCard card, string text, int chapter, int index)
    {
        var body = ChapterBody(text);

        if (body.Length == 0)
            return null;

        // Der Kapiteltext ist eine ganz normale Anweisung - "Target opponent reveals their hand",
        // "Mill three cards" - und laeuft durch denselben Spell-Leser wie alles andere. Das ist der
        // Punkt am Kapitelmodell: es fuegt eine Bedingung hinzu, nicht eine zweite Sprache.
        var gelesen = SpellInterpreter.ReadBody(body);

        if (gelesen is null || gelesen.Effects.Count == 0)
            return null;

        return new TriggeredAbility(
            $"{card.Id}:chapter{chapter}",
            $"Chapter {chapter}",
            TriggerType.OnChapter,
            Array.Empty<ICost>(),
            gelesen.Targets,
            gelesen.Effects,
            text,
            new ICondition[] { new SagaChapterCondition(chapter) },
            step: string.Empty);
    }

    /// <summary>What a chapter sentence says, without its numeral and its separator.</summary>
    private static string ChapterBody(string text)
    {
        var trimmed = text.TrimStart();

        foreach (var (token, _) in ChapterTokens)
        {
            if (!trimmed.StartsWith(token, StringComparison.Ordinal))
                continue;

            return trimmed[token.Length..].TrimStart('-', '\u2014', ' ', ',').Trim();
        }

        return string.Empty;
    }

    // Detection is deliberately wider than the supported grammar: an unread conditional
    // entry must not fall through to a legacy reader that discards its condition.
    [GeneratedRegex(@"^\s*when(?:ever)?\b.*\benters\b.*\bif\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex ConditionalEntryCandidate();

    internal static bool IsConditionalEntryCandidate(string text) => ConditionalEntryCandidate().IsMatch(text);

    // Candidate detection is wider than execution: unread tails and subjects must remain in the
    // import refusal ledger even when no TriggeredAbility could be constructed.
    [GeneratedRegex(@"\bwhen(?:ever)?\b[^$]*\benters?\b[^$]*,\s*(?:you )?(?:may |choose whether to )?draw\b",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex EntryDrawCandidateText();

    internal static bool IsEntryDrawCandidate(string text) => EntryDrawCandidateText().IsMatch(text);

    [GeneratedRegex(@"\b(?:when(?:ever)?|at the beginning)\b[^$]*,\s*(?:you )?(?:may |choose whether to )?draw\b",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex DrawTriggerCandidateText();

    internal static bool IsDrawTriggerCandidate(string text) => DrawTriggerCandidateText().IsMatch(text);

    [GeneratedRegex(@"\A(?:When|Whenever) (?<subject>.+?) enters(?: the battlefield)?,\s*(?<body>.+)\z",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex SelfEntryDrawText();

    private static TriggeredAbility? ReadSelfEntryDraw(XmageCard card, string text, int index)
    {
        var match = SelfEntryDrawText().Match(text);
        if (!match.Success) return null;
        var subject = match.Groups["subject"].Value;
        var isSelf = subject.Equals(card.Name, StringComparison.OrdinalIgnoreCase)
            || subject.Equals("this creature", StringComparison.OrdinalIgnoreCase)
                && card.Types.Contains(MagicCardTypes.Creature, StringComparer.OrdinalIgnoreCase)
            || subject.Equals("this permanent", StringComparison.OrdinalIgnoreCase)
                && MagicLossProtection.HasPermanentType(card.Types);
        if (!isSelf) return null;
        var effects = ReadDrawAndLifeBody(match.Groups["body"].Value);
        return effects is null ? null : new TriggeredAbility($"{card.Id}:trigger{index}", "Triggered ability",
            TriggerType.OnEnterBattlefield, Array.Empty<ICost>(), Array.Empty<ITargetSpec>(), effects, text);
    }

    public static TriggeredAbility? ReadTrigger(XmageCard card, string text, int index)
    {
        var trimmed = text.Trim();
        // This entire printed program is mandatory and target-free. Do not interpret a prefix:
        // an additional clause, different subject or different condition is a different ability.
        if (card.Types.Contains(MagicCardTypes.Creature, StringComparer.OrdinalIgnoreCase)
            && card.OracleText.Trim().Equals(trimmed, StringComparison.Ordinal)
            && trimmed.Equals($"When {card.Name} enters the battlefield, if you control a green permanent, draw a card.",
                StringComparison.OrdinalIgnoreCase))
        {
            var filter = new MagicFilter
            {
                Kind = MagicFilter.PermanentKind.AnyPermanent,
                Predicates = [new ColorPredicate(MagicColors.Green)],
                Message = "green permanent",
                Count = 1,
            };
            return new TriggeredAbility($"{card.Id}:trigger{index}", "Triggered ability", TriggerType.OnEnterBattlefield,
                Array.Empty<ICost>(), Array.Empty<ITargetSpec>(),
                new IEffect[] { new CompositeEffect(new IEffect[] { new DrawCardsEffect(1) }) }, trimmed,
                new ICondition[] { new ControllerControlsPermanentCondition(filter) });
        }
        // Do not let a malformed or unsupported conditional entry be read as unconditional.
        if (IsConditionalEntryCandidate(trimmed))
            return null;

        if (IsEntryDrawCandidate(trimmed))
            return ReadSelfEntryDraw(card, trimmed, index);

        // Eine Saga-Kapitelgrenze schlaegt jede andere Lesart. Das Kapitel ist die Bedingung und
        // nicht der Ausloeser: "I -- Target opponent" feuert nicht, weil etwas passiert ist, sondern
        // weil die Karte einen Lore-Counter hat. Als Saetzen gelesen waere das ein Trigger, der bei
        // jedem Ereignis feuert und dennoch in der richtigen Reihenfolge - aber die falsche Zahl
        // von Malen, weil jede der fuenf Kapitelzeilen ein eigener Trigger waere.
        //
        // 307 Karten im Katalog sind Sagas, 28 davon in den 82 Decks. Keine davon wurde vorher
        // gelesen, weil kein Zweig "Chapter" kannte.
        // Saga chapters are read by the shared trigger-body readers (Saga.Read, via ExactTriggerFallback) so targeted and
        // multi-chapter lines ("I, II -- ...") share one runtime: MagicRules.CollectChapterTriggers.
        if (SagaChapterOf(trimmed) is { } kapitel && !Saga.IsSaga(card.Types))
            return ReadSagaChapter(card, trimmed, kapitel, index);

        // "Whenever a creature attacks" steht VOR dem Schritt-Trigger, weil "attacks alone" im
        // Klartext "whenever a creature ... attacks" enthaelt und der Schritt-Zweig es als
        // StepTriggerOf nicht erkennt - aber die Reihenfolge ist hier trotzdem die richtige: ein
        // Satz, der mit "whenever" beginnt, ist nie ein Schritt-Trigger, und ein Satz, der mit "at
        // the beginning of" beginnt, ist nie ein Angriffs-Trigger.
        var angriff = ReadAttacksTrigger(card, trimmed, index);

        if (angriff is not null)
            return angriff;

        var step = StepTriggerOf(trimmed);
        IEffect? effect = null;
        // A sentence that is more than one effect arrives as a list: the entry path resolves every
        // printed instruction, so "draw two cards and you lose 2 life" is not a draw with a note.
        IReadOnlyList<IEffect>? effectList = null;
        TriggerType trigger;
        var stepName = string.Empty;

        if (step is not null)
        {
            trigger = step.Value.Trigger;
            stepName = step.Value.Phase;

            // Only what actually follows the step name may be read. Taking the match's own length
            // rather than searching for the phase name again: a card whose name contains "end" or
            // "combat" would otherwise be cut in the wrong place.
            var match = StepTriggerText().Match(trimmed);
            var after = trimmed[match.Length..].TrimStart(' ', ',').Trim();

            // Ein Token-Zweig auch hier, und zwar derselbe Leser wie im Zauber-Weg. Kemba, Kha
            // Regent druckt "put a 2/2 white Cat creature token ... for each Equipment attached to
            // Kemba" als Upkeep-Trigger und castet nichts - zwei Wege in dieselbe Regel, und zwei
            // Kopien dieser Regel waeren zwei Karten, die auseinanderlaufen.
            //
                        // Der Muenzwurf kommt vor TokenSentence, weil er die haeufigste Form ist: 23 der 110
                        // Karten, die einen Wurf drucken, tun es genau so. Und er muss davor stehen, weil
                        // TokenSentence.Read den ganzen Satz als eine Anweisung liest und "flip a coin" darin
                        // als etwas anderes deutet - es waere dann eine Karte, die ein Token erzeugt.
                        //
                        // Und deshalb ist es ein Ast und keine eigene Kette: die Kette laeuft weiter, wenn der
                        // Wurf sie liest, und ein Zweig daneben wuerde den Rest des Satzes nie sehen.
                        if (ChosenTypeTopCardEffect.Reads(after))
                        {
                            effect = new ChosenTypeTopCardEffect();
                        }
                        else if (UpkeepCoinFlipText().Match(after) is { Success: true } wurf)
                        {
                            var schwanz = wurf.Groups["rest"].Value.Trim().TrimEnd('.');

                            if (schwanz.Length > 0)
                            {
                                var innen = SpellInterpreter.ReadBody(schwanz);

                                // Der Schwanz muss wirklich lesbar sein. Eine halbe Karte zu melden ist
                                // schlimmer als sie abzuweisen: der Spieler liest "Mana Crypt wirft bei Kopf
                                // eine Muenze und du verlierst 3 Leben" und sieht eine Karte, die 3 Leben gibt.
                                if (innen is not null && innen.Effects.Count > 0)
                                {
                                    // Die Richtung ist der ganze Unterschied, und sie ist nicht "gewonnen gegen
                                    // verloren" - sie ist, welcher Ast der Karte der Gewinn ist. "If you lose
                                    // the flip" ist die Form in 19 der 23 Karten, weil eine Verlustbedingung
                                    // ein Spiel beschleunigt und eine Gewinnbedingung es verzoegert. Und ein Ast,
                                    // den die Karte nicht nennt, ist kein Ast - der andere bleibt null und tut
                                    // nichts, was genau das ist, was die Karte sagt.
                                    var verliert = wurf.Groups["result"].Success
                                        && wurf.Groups["result"].Value.Equals(
                                            "lose", StringComparison.OrdinalIgnoreCase);

                                    effect = verliert
                                        ? new CoinFlipEffect(null, innen.Effects[0])
                                        : new CoinFlipEffect(innen.Effects[0]);
                                }
                            }
                        }
                        else if (TokenSentence.Read(after) is { } tokenSchritt)
                        {
                            effect = tokenSchritt;
                        }
                        else if (DrawACard().IsMatch(after))
            {
                // Consume the entire mandatory body: a draw prefix must not discard life loss,
                // conditions or optional instructions printed after it.
                var body = ReadMandatoryStepDrawBody(after);
                if (body is null) return null;
                return new TriggeredAbility($"{card.Id}:trigger{index}", "Triggered ability", trigger,
                    Array.Empty<ICost>(), Array.Empty<ITargetSpec>(), body, trimmed, step: stepName);
            }
            else if (CounterScaledManaText().IsMatch(after))
            {
                var scaled = CounterScaledManaText().Match(after);

                // The symbol is "{B}" and ColourOf wants the letter: the braces come off through
                // ManaSymbol, which already knows how to read a symbol from the file.
                var letter = ManaSymbol().Match(scaled.Groups["color"].Value);
                var colour = letter.Success ? ColourOf(letter.Groups["symbol"].Value) : null;

                if (colour is null)
                    return null;

                // A mana ability that scales: the count is read at resolution, because the number of
                // counters on the card changes every time a creature dies.
                effect = new ScaledManaEffect(
                    colour.Value,
                    new CountCountersOnSource(scaled.Groups["counter"].Value));
            }
        }
        else
        {
            var byEvent = EventTriggerOf(trimmed);

            if (byEvent is null)
                return null;

            trigger = byEvent.Value;

            if (trigger == TriggerType.OnDealtDamageToPlayer
                && PlayerDamageTriggers.ReadOpponentSourceDamageToYou(card, trimmed, $"{card.Id}:trigger{index}") is { } farsight)
                return farsight;
            if (trigger == TriggerType.OnDealtDamageToPlayer
                && PlayerDamageTriggers.ReadSourceDamageToYouDestroy(card, trimmed, $"{card.Id}:trigger{index}") is { } destroyOnDamage)
                return destroyOnDamage;

            // Only what follows the event may be read. Matching the pattern against the whole
            // sentence - "When Solemn Simulacrum dies, you may draw a card" never starts with
            // "draw a card" - meant every trigger that named its own card was silently dropped,
            // which is most of them.
            var afterEvent = AfterEventClause(trimmed);

            // The event classifier only looks for "enters the battlefield" somewhere in the sentence, and the bodies below are about the
            // card itself. "Whenever ~ or another enchantment enters ..." is a different event, so an entry head must name only the card.
            if (trigger == TriggerType.OnEnterBattlefield && !IsOwnEntryHead(trimmed, afterEvent, card.Name))
                return null;

            // The whole body, not its first three words. "When this enters, draw a card and you
            // lose 1 life" is two instructions; reading only the prefix omitted the life loss.
            effectList = ReadDrawAndLifeBody(afterEvent);

            // Supported self-entry draws were handled above. The broad legacy event classifier
            // does not represent another creature's entry or a qualified entry event.
            if (effectList is not null && trigger == TriggerType.OnEnterBattlefield) return null;

            // A sentence that opens with a draw but continues past it is refused rather than
            // truncated: reading only the prefix is how printings whose real instruction is
            // "then discard a card", "for each creature you control" or "at the beginning of the
            // next turn's upkeep" were stored as plain draws and admitted.
            if (effectList is null && DrawACard().IsMatch(afterEvent))
                return null;

            if (effectList is null
                && (SearchLibrary().IsMatch(afterEvent) || afterEvent.Contains("search your library", StringComparison.OrdinalIgnoreCase)))
            {
                // "When Solemn Simulacrum enters the battlefield, you may search your library for a
                // basic land card" - a search as a trigger rather than as a spell. Read through the
                // same filter the spell reader uses, so the two cannot drift apart and start reading
                // the same printed sentence two different ways.
                // The search has to be the whole body, as behind an activation's colon: "for each opponent, destroy target ... For each
                // permanent destroyed this way, search ..." or a sentence behind the search is part of what the trigger does.
                var searched = SearchIsWholeBody().IsMatch(MayPrefix().Replace(afterEvent.Trim(), "")) ? SpellInterpreter.ReadSearch(afterEvent) : null;

                if (searched is not null)
                {
                    // "you may" makes the trigger optional: a player who cannot or will not search
                    // may decline, and a trigger that forced the question would be a card that takes
                    // a turn deciding by itself.
                    effect = searched;
                }
            }
            else if (effectList is null && ChooseCreatureTypeText().IsMatch(afterEvent))
            {
                effect = new ChooseCreatureTypeEffect();
            }
            else if (effectList is null && SelfCounterText().IsMatch(afterEvent))
            {
                var selfCounter = SelfCounterText().Match(afterEvent);
                effect = new AddCounterToSelfEffect(selfCounter.Groups["counter"].Value);
            }
            else if (effectList is null && ReturnFromGraveyardText().IsMatch(afterEvent))
            {
                // The target, not just the effect. A trigger with an effect and no target is a
                // creature that enters, finds nothing to return, and logs that it found nothing -
                // which is a card that works in a deck with no graveyard and silently fails in a
                // deck with one.
                return new TriggeredAbility(
                    $"{card.Id}:trigger{index}",
                    "Triggered ability",
                    trigger,
                    Array.Empty<ICost>(),
                    new ITargetSpec[] { MagicTargets.CardInOwnGraveyard },
                    new IEffect[] { new ReturnToHandEffect { ToController = true } },
                    trimmed,
                    step: stepName);
            }
        }

        // Der letzte Versuch: ein benanntes Ereignis und dann ein Effekt, den der Zauber-Leser
        // versteht. Bis hierher war jede Zeile ueber einen eigenen Zweig erreichbar - Saga, Angriff,
        // Schritt, Mana, Wurf, Zahlung - und alles andere fiel durch, egal wie gewoehnlich der
        // Satz war.
        //
        // "When you cast a spell, sacrifice Illusory Demon" ist genau so ein Satz: das Ereignis ist
        // bekannt, der Effekt liest, und es fehlte nur der Zweig dazwischen. 864 Opfer-Karten waren
        // aus diesem Grund unlesbar, ohne dass eine davon einen unbekannten Effekt hatte.
        //
        // Er steht HIER und nicht weiter oben, weil er der breiteste ist: er nimmt jeden Satz, den
        // die Zweige davor nicht genommen haben. Ein eigener Zweig davor wuerde den Saga- und
        // Angriffs-Zweigen die Faelle wegnehmen, in denen der Effekt dort besser laesst.
        if (effect is null
            && effectList is null
            && CastAndStateEventText().Match(trimmed) is { Success: true } ereignis
            && EventTriggerOf(trimmed) is { } ausloeser)
        {
            var schwanz = trimmed[ereignis.Length..].TrimStart(' ', ',').Trim().TrimEnd('.');

            if (schwanz.Length > 0
                && SpellInterpreter.ReadBody(schwanz) is { Effects.Count: > 0 } body)
            {
                // The sentence says whose spell it waits for, and this branch used to return an
                // ability that could not answer that question: the conditions list is built further
                // down and never reached from here. Measured on Contemplation - Conditions.Count 0,
                // and the opponent's cast paid its controller.
                var eventConditions = new List<ICondition>();
                if (ausloeser == TriggerType.OnSpellCast)
                {
                    eventConditions.Add(new SpellCasterCondition(SpellCastConditionOf(trimmed).Watcher));
                    // "a noncreature/creature/artifact/enchantment/instant or sorcery spell": the printed kind is carried.
                    if (CastSpellKindCondition.KindOf(trimmed) is { } kind)
                        eventConditions.Add(new CastSpellKindCondition(kind));
                }

                // The generic event branch builds its own condition list before the shared one is
                // reached, so the death subject is added here as well. Same rule as below: without
                // it the sentence fires for every other creature that dies, which is what the audit
                // would then certify.
                if (ausloeser == TriggerType.OnDestroyed && DemisesItself(card.Name, trimmed))
                    eventConditions.Add(new DiesAsItselfCondition());

                return new TriggeredAbility(
                    $"{card.Id}:event{index}",
                    trimmed[..ereignis.Length].Trim(),
                    ausloeser,
                    Array.Empty<ICost>(),
                    body.Targets,
                    body.Effects,
                    trimmed,
                    eventConditions);
            }
        }

        if (effect is null && effectList is null)
            return null;
        // "draw a card unless that player pays {X}" - der Zahlungssatz haengt am Effekt, nicht an
        // der Faehigkeit.        // Trigger feuerte: dazwischen kann der Stack drei Zauber lang sein, und der Gegner soll den
        // Preis sehen, fuer den er jetzt zahlt, nicht den, den er vor drei Zuegen gesehen hat.
        //
        // Als Wrapper um den Effekt, nicht als Feld an DrawCardsEffect: "unless ... pays" steht im
        // Katalog hinter jeder Art von Anweisung, und ein Feld an acht Effektklassen ist ein Feld,
        // das jede neue Effektklasse wieder vergessen kann.
        // A printed price that is not understood refuses the sentence: without it the effect would simply happen.
        if (UnreadPrice().IsMatch(trimmed) && UnlessPaymentOf(trimmed) is null)
            return null;
        if (effect is not null && UnlessPaymentOf(trimmed) is { } paymentOnEffect
            && effect is EffectComponent wrapped)
        {
            effect = new UnlessPaymentEffect(paymentOnEffect, wrapped);
        }


        // Der Zauber-Cast-Trigger traegt seine Bedingung aus dem gedruckten Text, nicht aus dem
        // Effekt: wer (ich oder ein Gegner), welcher Typ (beliebig oder Nicht-Kreatur) und welcher
        // in der Reihe ("ihr erster", "ihr zweiter") sind drei Angaben, die der Text macht und die
        // kein Effekt kennt. "Esper Sentinel" und "Monologue Tax" teilen sich damit die Regel und
        // unterscheiden sich nur in der Zahl.
        // Zwei Bedingungen sind moeglich und beide gehoeren an denselben Trigger: wann er feuert
        // (ihr erster Nicht-Kreatur-Zauber) und ob er dann wirkt (ausser der Gegner zahlt).
        // Esper Sentinel druckt beides in einem Satz, und ein Trigger mit nur einer davon ist eine
        // Karte, die zur falschen Zeit feuert oder die zur richtigen Zeit das Falsche tut.
        var conditions = new List<ICondition>();

        if (trigger == TriggerType.OnSpellCast && CastSpellKindCondition.KindOf(trimmed) is { } castKind)
        {
            // "Whenever you cast a creature spell" fires for every such spell, not only the first one this turn.
            conditions.Add(new SpellCasterCondition(SpellCastWatcher.You));
            conditions.Add(new CastSpellKindCondition(castKind));
        }
        else if (trigger == TriggerType.OnSpellCast)
            conditions.Add(SpellCastConditionOf(trimmed));

        // "Whenever enchanted creature attacks" - die Bedingung nennt das Wesen, der Trigger
        // nennt den Zeitpunkt. Beides aus dem gedruckten Satz, und beides gehoert an denselben
        // Trigger: ein Trigger ohne die Bedingung feuert bei JEDEM Angriff im Spiel, ein Trigger
        // ohne den Zeitpunkt wartet auf den falschen.
        if (trigger == TriggerType.OnDeclaredAsAttacker && EnchantedAttackerCondition.IsThis(trimmed))
            conditions.Add(new EnchantedAttackerCondition());

        // "When Onulet dies, you gain 2 life." - the printed subject is the card itself, and the
        // collect scan walks the battlefield, so without this condition the sentence fires for every
        // other creature that dies. An event that names no card cannot satisfy it.
        if (trigger == TriggerType.OnDestroyed && DemisesItself(card.Name, trimmed))
            conditions.Add(new DiesAsItselfCondition());

        if (UnlessPaymentOf(trimmed) is { } payment)
            conditions.Add(payment);

        return new TriggeredAbility(
            $"{card.Id}:trigger{index}",
            "Triggered ability",
            trigger,
            Array.Empty<ICost>(),
            Array.Empty<ITargetSpec>(),
            effectList ?? new IEffect[] { effect! },
            trimmed,
            conditions,
            step: stepName);
    }

    /// <summary>True when a line is a keyword or a keyword with its reminder, and was read as one.</summary>
    /// <summary>
    /// Whether a line is nothing but keywords - so that it is read, and not reported as missing.
    /// </summary>
    /// <remarks>
    /// <para>
    /// <b>It has to ask the reader, not the keyword table.</b> The table only knows the
    /// parameterless words - Flying, Trample, Menace - so a line reading "Protection from red"
    /// looked like no keyword at all, went into the unread list, and Repentant Blacksmith was
    /// reported as a card the engine cannot read while it was sitting on the battlefield blocking
    /// red attackers correctly. A card that works and is reported broken is worse than a card that
    /// does not work: the report is what tells us which of the two we have.
    /// </para>
    /// <para>
    /// Every piece is checked, not the first. "Flying, first strike" is two keywords in one line,
    /// and a check that stopped at the first would call "first strike, menace" a keyword line on the
    /// strength of a word nobody honours there - which is how a report starts lying about numbers
    /// nobody can then use to choose the next card.
    /// </para>
    /// </remarks>
    private static bool IsKeywordLine(XmageCard card, string line)
    {
        if (IsOwnIndestructibleLine(card, line)) return true;
        var beforeParen = line.Split('(')[0].Trim().TrimEnd('.').Trim();
        if (ProtectionQuality.KeywordsOfLine(beforeParen) is not null) return true;

        // Every piece: "Sacrifice ~: ... gain protection from black and from red" or "... gains first strike and vigilance"
        // contain keyword words but are instructions, not keyword lines.
        var pieces = beforeParen.Split(new[] { " and ", ", ", ";" }, StringSplitOptions.RemoveEmptyEntries);
        return pieces.Length > 0 && pieces.All(piece => ReadKeywords.KeywordFor(piece.Trim()) is not null
            || ProtectionKeywordLine().IsMatch(piece.Trim())
            || FromColorPiece().IsMatch(piece.Trim()) && ProtectionKeywordLine().IsMatch(beforeParen));
    }

    /// <summary>True when a line carries no verb - a reminder, not an instruction.</summary>
    /// <remarks>
    /// A parenthetical on its own is the reminder xmage prints after a keyword. Counting it as an
    /// unreadable ability would inflate the report by tens of thousands of lines that were never
    /// abilities to begin with.
    /// </remarks>
    private static bool IsReminderOnly(string line)
    {
        var trimmed = line.Trim();

        if (!trimmed.StartsWith('('))
            return false;

        // "At the beginning of your upkeep (this is not a trigger)" is still an ability sentence with
        // a reminder; only a line that is nothing but a parenthetical is a reminder.
        return !trimmed[..trimmed.IndexOf('(')].Trim().Any(char.IsLetter);
    }

    /// <summary>The colour of a basic land, from its type line.</summary>
    /// <remarks>
    /// A basic land's own name is its colour in the real game ("Forest"), and the file puts the
    /// colour in the type line's subtype: "Basic Land - Forest". Reading the subtype is what makes
    /// the rule general; matching a list of five names would need a new entry for every basic land
    /// variant a publisher invents, and would miss the ones nobody remembered.
    /// </remarks>

    private static MagicColors? BasicColorOf(XmageCard card)
    {
        // The type line has already been split by the parser: "Basic Land - Forest" arrives as
        // ["Basic", "Land", "Forest"]. Looking for the whole unsplit string, or for a subtype behind
        // a dash, would never match - which is what left every basic land in the game with no
        // ability at all and no report that they were missing one.
        var isBasic = false;

        foreach (var type in card.Types)
        {
            if (type.Equals("Basic", StringComparison.OrdinalIgnoreCase))
            {
                isBasic = true;
                break;
            }
        }

        if (!isBasic)
            return null;

        // The colour is the subtype: the last entry, or the first one that names a colour. A basic
        // land is "Basic Land - <colour>" and nothing else, so either finds it.
        for (var i = card.Types.Count - 1; i >= 0; i--)
        {
            var colour = ColourOfName(card.Types[i]);

            if (colour is not null)
                return colour;
        }

        return null;
    }

    /// <summary>
    /// Maps a basic land's printed subtype to the colour it produces.
    /// </summary>
    /// <remarks>
    /// The printed name is the land's own name, not the colour's: the subtype of "Basic Land - Forest"
    /// is "Forest" and the colour it produces is green. Four of the five match by name, the fifth -
    /// "Swamp" is black - does not, and matching on the enum's name would have given four basic lands
    /// an ability and left Swamp with none, which is a bug that only shows up in a black deck.
    /// </remarks>
    private static MagicColors? ColourOfName(string name)
    {
        if (name.Length == 0)
            return null;

        foreach (var pair in BasicLandColours)
        {
            if (name.Equals(pair.Name, StringComparison.OrdinalIgnoreCase))
                return pair.Colour;
        }

        return null;
    }

    /// <summary>Each basic land's printed name and the colour it produces (CR 106).</summary>
    private static readonly (string Name, MagicColors Colour)[] BasicLandColours =
    {
        ("Plains", MagicColors.White),
        ("Island", MagicColors.Blue),
        ("Swamp", MagicColors.Black),
        ("Mountain", MagicColors.Red),
        ("Forest", MagicColors.Green),
    };

    /// <summary>
    /// The mana cost printed in front of an activated ability: the "{1}, " of "{1}, {T}: Add {B}{R}."
    /// </summary>
    /// <remarks>
    /// Structural rather than a symbol list, because an ability's mana cost is paid as generic mana
    /// and has no colours to remember - the rule that a cost without symbols is generic is CR 107.4b
    /// and the engine already pays for the starter cards this way. Reading the number and dropping it
    /// made Rakdos Signet, in 9 of the 82 decks, a free dual-source land that costs nothing to play:
    /// strictly better than the card, and better in a way a player would notice immediately.
    /// </remarks>
    [GeneratedRegex(@"^\s*\{(?<amount>[0-9]+)\},\s*(?=\{)", RegexOptions.IgnoreCase)]
    private static partial Regex AbilityManaCost();

    /// <summary>The mana cost an activated ability prints before its other costs, if any.</summary>
    private static IReadOnlyList<ICost> LeadingManaCost(string text)
    {
        var match = AbilityManaCost().Match(text);

        if (!match.Success)
            return Array.Empty<ICost>();

        var amount = int.Parse(match.Groups["amount"].Value, CultureInfo.InvariantCulture);

        return amount <= 0 ? Array.Empty<ICost>() : new ICost[] { new ResourceCost("mana", amount) };
    }

    /// <summary>
    /// "Creatures can't attack you unless their controller pays {2} for each creature they control
    /// that's attacking you."
    /// </summary>
    /// <remarks>
    /// Propaganda (12 decks) and Ghostly Prison (9) print it, and a long tail of the same shape
    /// exists. Matched as a whole sentence rather than on its parts, because the condition is the
    /// card: a version that matched only "creatures can't attack you" would also match Propaganda's
    /// own printed reminder, and a version that took the number from anywhere would invent a tax on
    /// a card that prints none.
    /// </remarks>
    [GeneratedRegex(
        @"Creatures can't attack you unless their controller pays \{(?<amount>[0-9]+)\} for each creature they control that's attacking you",
        RegexOptions.IgnoreCase)]
    private static partial Regex AttackTaxText();

    /// <summary>"When Herald's Horn enters the battlefield, choose a creature type."</summary>
    /// <remarks>
    /// <para>
    /// A choice, not an effect, and the choice belongs to the permanent rather than to the player:
    /// Herald's Horn (10 decks), Vanquisher's Banner (6) and a long tail all ask the same question,
    /// and a reader per card would mean three questions for one sentence.
    /// </para>
    /// <para>
    /// Matched against the text after the event, not the whole sentence: the caller has already cut
    /// the "when Herald's Horn enters the battlefield" part off, so a pattern that wanted the whole
    /// sentence would never see a match. That is the same reason <see cref="AfterEventClause"/>
    /// exists, and matching the wrong half reads as "the trigger was not understood".
    /// </para>
    /// </remarks>
    [GeneratedRegex(@"^choose a creature type", RegexOptions.IgnoreCase)]
    private static partial Regex ChooseCreatureTypeText();

    /// <summary>
    /// "Return target card from your graveyard to your hand." - Eternal Witness and a long tail.
    /// </summary>
    /// <remarks>
    /// Matched after the event, like every other trigger body. A target from a graveyard is a card
    /// that is not on the battlefield, and the target spec is what says so - the effect runs after
    /// the target has been chosen, so a graveyard check inside the effect would be a check arriving
    /// too late to protect the choice.
    /// </remarks>
    [GeneratedRegex(
        @"^(?:you may )?return target (?<what>card|creature card|land card|permanent card) from your graveyard to your hand",
        RegexOptions.IgnoreCase)]
    private static partial Regex ReturnFromGraveyardText();

    /// <summary>
    /// "Put a charge counter on Black Market" - a counter on the card that printed the sentence.
    /// </summary>
    /// <remarks>
    /// The card names itself rather than saying "on this enchantment", and the difference is not
    /// cosmetic: this is a trigger with <em>no target</em>, because the text named the card and the
    /// card is the trigger's own source. Read as a target-bearing counter it would ask the player to
    /// choose their own enchantment as the target of its own trigger.
    /// </remarks>
    [GeneratedRegex(@"^put an? (?<counter>\w+) counter on (?<subject>[^.]+?)\.?$", RegexOptions.IgnoreCase)]
    private static partial Regex SelfCounterText();

    /// <summary>
    /// "Add {B} for each charge counter on Black Market" - a mana ability scaled by counters.
    /// </summary>
    /// <remarks>
    /// The most common scaling still missing. The count is read off the source's own counters at
    /// resolution, not when the text is read: the number changes every time a creature dies, and a
    /// value fixed at cast time would be a Black Market that produces the mana it could at the moment
    /// it was cast.
    /// </remarks>
    [GeneratedRegex(
        @"^add (?<color>\{[WUBRGC]\}) for each (?<counter>\w+) counter on (?<subject>[^.]+?)\.?$",
        RegexOptions.IgnoreCase)]
    private static partial Regex CounterScaledManaText();

    /// <summary>The "cost 1 less" a card's own text grants to creature spells of a chosen type.</summary>
    [GeneratedRegex(
        @"creature spells you cast of the chosen type cost (?<amount>[0-9]+) less",
        RegexOptions.IgnoreCase)]
    private static partial Regex CreatureTypeCostReductionText();

    /// <summary>
    /// How much cheaper a card makes creature spells of a chosen creature type, or zero when it
    /// makes none.
    /// </summary>
    /// <remarks>
    /// A standing cost modifier rather than a property of the spell, because that is what the text
    /// says: Herald's Horn makes creature spells of the chosen type cheaper for as long as it is on
    /// the battlefield, and the spells it makes cheaper are not the ones that carry the sentence.
    /// Read here rather than in the rules module so the deck audit can see it - a card whose whole
    /// text is this sentence does something, and a report that only looks at abilities calls such a
    /// card broken when it is not.
    /// </remarks>
    public static int CreatureTypeCostReductionOf(string oracleText)
    {
        foreach (var line in oracleText.Split('$'))
        {
            var match = CreatureTypeCostReductionText().Match(line.Trim());

            if (match.Success)
                return int.Parse(match.Groups["amount"].Value, System.Globalization.CultureInfo.InvariantCulture);
        }

        return 0;
    }

    /// <summary>The tax a card's own text charges for attacking, or null when it charges none.</summary>
    /// <remarks>
    /// Read from the printed sentence, not from a list of card names, so a card nobody has heard of
    /// that prints the same sentence gets the same behaviour. The first match wins because a card
    /// that printed two different taxes would be a card the rules do not have.
    /// </remarks>
    public static AttackTaxRule? ReadAttackTax(string oracleText)
    {
        foreach (var line in oracleText.Split('$'))
        {
            var match = AttackTaxText().Match(line.Trim());

            // An amount no int holds is not a tax this engine can charge: the line stays unread.
            if (match.Success)
                return int.TryParse(match.Groups["amount"].Value, NumberStyles.None, CultureInfo.InvariantCulture, out var amount)
                    ? new AttackTaxRule(amount) : null;
        }

        return null;
    }

    /// <summary>Reads one land ability, or null when this interpreter does not know it.</summary>
    /// <summary>
    /// Reads a land's own ability, whether it produces mana or does something else.
    /// </summary>
    /// <remarks>
    /// Maze of Ith is in 24 of the 82 real Commander decks and prints a land ability that is not a
    /// mana ability: "{T}: Untap target attacking creature. Prevent all combat damage that would be
    /// dealt to and dealt by that creature this turn." Reading only mana abilities left it inert, and
    /// a land that does nothing is a card a player would not put in a deck on purpose.
    /// </remarks>
    [GeneratedRegex(@"\AYou may play the exiled card without paying its mana cost(?: if (?<cond>.+))?\.?\z", RegexOptions.CultureInvariant)]
    private static partial Regex HideawayPayoffBody();

    /// <summary>"{G}, {T}: You may play the exiled card without paying its mana cost if ..." (Hideaway lands, CR 702.74):
    /// the trailing "if" is an activation condition, read state-only like every ActivateOnlyIfCondition.</summary>
    private static ActivatedAbility? ReadHideawayPayoff(XmageCard card, string text)
    {
        var colon = text.IndexOf(": ", StringComparison.Ordinal);
        if (colon <= 0) return null;
        if (HideawayPayoffBody().Match(text[(colon + 2)..].Trim()) is not { Success: true } body) return null;
        if (ReadCostBlock(text[..colon], card) is not { Count: > 0 } costs) return null;
        ICondition[] conditions = [];
        if (body.Groups["cond"].Success)
        {
            var condition = body.Groups["cond"].Value.Trim().TrimEnd('.');
            if (InterveningIfGate.ReadStateCondition(condition, card.Name) is not { } holds) return null;
            conditions = [new ActivateOnlyIfCondition(condition, holds)];
        }
        return new ActivatedAbility($"{card.Id}:ability", "Play the exiled card", costs,
            Array.Empty<ITargetSpec>(), [new HideawayPlayEffect()], text, activation: conditions);
    }

    private static ICardAbility? ReadLandAbility(XmageCard card, string text)
    {
        if (TryReadManaAbility(card, text, out var ability))
        {
            return ability;
        }

        if (TryReadColonCostAbility(card, text, out var colonCost))
        {
            return colonCost;
        }


        if (TryReadLandUtilityAbility(card, text, out var utility)) return utility;

        // Hideaway payoff: "{G}, {T}: You may play the exiled card without paying its mana cost if ..."
        if (ReadHideawayPayoff(card, text) is { } hideawayPayoff) return hideawayPayoff;

        // Any other activated ability a land prints ("{R}{G}, {T}: Target creature gets +1/+1 and gains trample until end of
        // turn.") is read like the same ability on any permanent (CR 602): the land path only knew mana and utility shapes.
        if (text.Contains(':') && ReadCostAbilityOnAnyPermanent(card, text) is ActivatedAbility { IsManaAbility: false } activation)
            return activation;
        // "{X}{R}{G}, {T}: Target creature gets +X/+0 ...": the announced-X activation (XCostActivation) on a land too.
        if (text.Contains("{X}", StringComparison.Ordinal) && XCostActivation.Read(card, text, ReadCostAbilityOnAnyPermanent) is { } xActivation)
            return xActivation;
        return null;
    }

    /// <summary>
    /// An activation cost on a permanent that is not a land: "{3}, {T}: Target creature gets -2/-0".
    /// </summary>
    /// <remarks>
    /// <para>
    /// <b>5,921 cards print an activation cost, and the reader behind the colon was a land
    /// reader.</b> Measured, on the cards themselves:
    /// </para>
    /// <list type="bullet">
    /// <item>Kher Keep (a land): 1 ability - read.</item>
    /// <item>Staff of Zegon, Unbender Tine, Stun Sniper, Amulet of Kroog: 0 abilities.</item>
    /// </list>
    /// <para>
    /// The first is a land and the rest are not, and that is the whole difference: a cost before a
    /// colon is an activation cost, and an activation cost belongs to any permanent, not to a
    /// category of card. "Unbender Tine" is an artifact that taps to untap a permanent, and a card
    /// that sits on the battlefield doing nothing is a card a player would not put in a deck.
    /// </para>
    /// <para>
    /// The effect half goes to the spell reader, and the costs to the cost block - the same split
    /// the land path already makes, for the same reason: the spell patterns are anchored at the
    /// start of a sentence, and a cost block in front moves that start.
    /// </para>
    /// </remarks>
    /// <summary>
    /// A line that is an effect with no activation cost - an instant or a sorcery sentence.
    /// </summary>
    /// <remarks>
    /// <para>
    /// The engine had two ways to read a permanent: a mana ability, or an activation with a cost
    /// before a colon. An instant has neither - it is paid for by being cast and then resolves -
    /// so its sentence fell through both and landed in the unread list while the effect pattern
    /// below it matched perfectly. Colossal Might is the smallest proof: "Target creature gets +4/+2
    /// and gains trample until end of turn", a sentence the interpreter reads, refused by a branch
    /// that was waiting for a colon the card never prints.
    /// </para>
    /// <para>
    /// <b>Only for card types that resolve on their own.</b> A creature or artifact whose text has
    /// no colon is a permanent with no ability - printed empty, which exists. A sorcery or instant
    /// with no readable effect is a card that sits in a hand and does nothing, so that is refused
    /// rather than registered as an empty spell.
    /// </para>
    /// </remarks>
    /// <summary>
    /// "Creatures you control have flying" - a printed state, not a sentence with a duration.
    /// </summary>
    /// <remarks>
    /// <para>
    /// <b>Only "have", never "get".</b> "creatures you control get +1/+1 until end of turn" is a
    /// temporary change and goes through the turn-bound path; "have flying" is the state from now
    /// on and has no end. Reading both here would have put 532 cards on a turn-bound clock they do
    /// not print, and the game would have forgotten every one of them at the end of the turn the
    /// card was played.
    /// </para>
    /// <para>
    /// <b>Only keywords the rules module knows.</b> "have prowess" and "have chump" are printed
    /// words this engine cannot honour, so a card that grants one stays unread. The alternative -
    /// granting a keyword nothing reads - produces a creature the combat rules mis-handle with no
    /// report anywhere, which is the worse of the two failures.
    /// </para>
    /// <para>
    /// <b>Not a trigger, and that matters.</b> CR 300.7: this applies to the permanents the player
    /// controls now, not to ones that arrive later. It is a static ability precisely because it is
    /// not re-applied, and modelling it as a trigger would fire it once and then never again.
    /// </para>
    /// </remarks>
    private static IEffect? ReadStaticKeywordGrant(string line)
    {
        // "Flying. Creatures you control have flying." - die beiden Saetze stehen durch einen
        // Punkt getrennt, nicht durch das Trennzeichen des Katalogs, und der Keyword-Leser gibt
        // den Punkt mit zurueck. Der Grant steckt im zweiten Satz.
        //
        // "Flying. Creatures you control have flying." - zwei Saetze an einem Punkt. Der letzte
        // Punkt ist der Satzabschluss, deshalb wird nicht geschnitten sondern zerlegt und jeder
        // Teil geprueft: der Keyword-Satz scheitert am Muster, der Grant-Satz nicht.
        //
        // Ein Schnitt am LETZTEN Punkt war der erste Versuch und hat nie ausgeloest - bei einem
        // Satz, der mit einem Punkt endet, liegt der letzte Punkt am Ende, und die Bedingung
        // "es steht noch etwas danach" ist immer false. Ein Zweig, der nie ausloest, sieht aus
        // wie ein Feature das man noch nicht braucht.
        Match? match = null;

        foreach (var teil in line.Trim().Split('.'))
        {
            var kandidat = teil.Trim();

            if (kandidat.Length == 0)
                continue;

            if (ControlGrantText().Match(kandidat) is { Success: true } treffer)
            {
                match = treffer;
                break;
            }
        }

        if (match is not { Success: true })
            return null;

        var keywords = new List<string>();

        foreach (var teil in match.Groups["keywords"].Value
                     .Split([",", " and "], StringSplitOptions.RemoveEmptyEntries
                         | StringSplitOptions.TrimEntries))
        {
            if (KnownKeywordOf(teil) is { } keyword)
                keywords.Add(keyword);
        }

        // Ein Wort, das kein Keyword ist, macht den ganzen Satz unlesbar. Eine Liste, in der nur
        // die ersten zwei Woerter eine Grant ausloesen, waere eine Karte die weniger kann als sie
        // druckt - und das faellt niemandem auf, weil sie ja eine Faehigkeit hat.
        if (keywords.Count == 0
            || keywords.Count != match.Groups["keywords"].Value
                .Split([",", " and "], StringSplitOptions.RemoveEmptyEntries
                    | StringSplitOptions.TrimEntries)
                .Length)
            return null;

        return new GrantKeywordOnEnteredEffect(keywords.ToArray());
    }

    [GeneratedRegex(
        @"^(?:creatures|artifacts|creatures you control|creatures you|artifact creatures|"
        + @"lands you control|other creatures you control|creatures you don't control)\s+"
        + @"you\s+control\s+have\s+(?<keywords>[a-z' ]+(?:,\s*[a-z' ]+|\s+and\s+[a-z' ]+)*)\.?$",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex ControlGrantText();

    /// <summary>The keyword a printed word means, or null for a word that names none.</summary>
    private static string? KnownKeywordOf(string printed)
    {
        var w = printed.Trim().TrimEnd('.').ToLowerInvariant();

        return w switch
        {
            MagicKeywords.Flying => MagicKeywords.Flying,
            MagicKeywords.FirstStrike => MagicKeywords.FirstStrike,
            MagicKeywords.DoubleStrike => MagicKeywords.DoubleStrike,
            MagicKeywords.Deathtouch => MagicKeywords.Deathtouch,
            MagicKeywords.Lifelink => MagicKeywords.Lifelink,
            MagicKeywords.Trample => MagicKeywords.Trample,
            MagicKeywords.Vigilance => MagicKeywords.Vigilance,
            MagicKeywords.Haste => MagicKeywords.Haste,
            MagicKeywords.Defender => MagicKeywords.Defender,
            "tapping" => MagicKeywords.Tap,
            MagicKeywords.Indestructible => MagicKeywords.Indestructible,
            MagicKeywords.Hexproof => MagicKeywords.Hexproof,
            MagicKeywords.Shroud => MagicKeywords.Shroud,
            MagicKeywords.Menace => MagicKeywords.Menace,
            MagicKeywords.Horsemanship => MagicKeywords.Horsemanship,
            MagicKeywords.Fear => MagicKeywords.Fear,
            "flash" => "flash",
            "persist" => "persist",
            _ => null,
        };
    }

    private static ICardAbility? ReadEffectWithoutCosts(XmageCard card, string line)
    {
        if (!card.Types.Contains(MagicCardTypes.Instant)
            && !card.Types.Contains(MagicCardTypes.Sorcery))
            return null;

        // Und nur, wenn die Karte wirklich EINEN Wirkungssatz hat - in ihrem GANZEN Text, nicht in
        // der Zeile, die gerade hier ankommt. Das ist der Unterschied, und er ist der ganze
        // Fehler.
        //
        // Disrupt Decorum druckt zwei: "Goad all creatures you don't control" und den
        // Klammerzusatz "Until your next turn, those creatures attack each combat if able and
        // attack a player other than you if able". Der xmage-Text trennt die beiden mit "$", und
        // diese Schleife hier bekommt jede Seite einzeln. Die erste Seite liest, und ein Zweig, der
        // nur die Seite ansieht, hat keine Ahnung, dass es eine zweite gibt.
        //
        // Das Ergebnis war eine Karte mit einer Faehigkeit und dem Befund "supported" - also eine
        // Karte, die Goad macht und die Angriffswahl nicht, was der eigentliche Grund des Spiels
        // mit ihr ist. DisruptDecorumIsRefusedAndNotReadInHalf hat das gefunden, und der Test hatte
        // recht: "supported" heisst nicht "irgendein Teil las sich", sondern "die Karte tut, was
        // sie druckt".
        //
        // Also fragt der Zweig die KARTENZAHL. Und die Abfrage muss ausgewertet werden, nicht nur
        // gestellt sein - ein Querverweis, den niemand liest, ist kein Test.
        var teile = card.OracleText.Split('$')
            .Select(p => p.Trim())
            .Where(p => p.Length > 0 && !Flashback.IsOtherZoneField(p, card.Name))
            .ToList();

        // Other lines may stand beside the spell sentence when each is a rule of its own that a reader of its own reads or
        // refuses (a graveyard trigger, a granted ability, a static line). A parenthesised sentence is an instruction that
        // no reader sees, and a splice line stays refused (Splice.IsLine), so those still keep the card out.
        var thisLine = line.Trim();
        if (teile.Count != 1 && (teile.Count(p => p == thisLine) != 1
            || teile.Any(p => p != thisLine && (p.StartsWith('(') || Splice.IsLine(p)))))
            return null;

        // Ein Klammerzusatz ist eine Erinnerung - ausser er enthaelt eine Regel. Der Zweig weiter
        // unten liest die Zeile als Wirkung, und eine Wirkung in Klammern ist keine Erinnerung,
        // sondern eine Anweisung, die haette gelesen werden muessen.
        //
        // Gemessen, und das ist der Grund fuer die Pruefung: Disrupt Decorum druckt
        // "Goad all creatures you don't control.$(Until your next turn, those creatures attack each
        // combat if able and attack a player other than you if able.)". Der erste Satz liest, der
        // zweite stand als "Erinnerung" durch - und die Karte meldete Supported, obwohl die
        // zweite Regel, die ihr eigentlicher Grund ist, in dieser Engine nicht existiert. Der Test
        // DisruptDecorumIsRefusedAndNotReadInHalf hat das gefunden, und er hatte recht.
        //
        // Also: ein Instant-Satz in Klammern wird nicht gelesen. Die Karte verliert damit den
        // ersten Teil auch, was sie vorher nicht hatte - sie war vorher abgelehnt, und sie bleibt
        // abgelehnt, nur jetzt aus dem richtigen Grund.
        if (line.TrimStart().StartsWith('('))
            return null;

        var definition = new CardDefinition
        {
            Id = card.Id,
            Name = card.Name,
            OracleText = line,
            Types = card.Types,
        };

        var gelesen = SpellInterpreter.Read(
            definition, new MagicMana.ManaCost(0, Array.Empty<MagicColors>()));

        if (gelesen is not { Effects.Count: > 0 })
            return null;

        // Ein Zauber ist eine Aktivierung ohne Kosten: er wird auf die Sekunde bezahlt, in der
        // der Spieler ihn legt, und dann aufgeloest. Das ist der einzige der vier Faehigkeitstypen,
        // der das ohne einen eigenen Typ abbilden kann - ein leerer Kostenblock ist die
        // Sekundenregel, nichts sonst.
        return new ActivatedAbility(
            $"{card.Id}:spell",
            gelesen.Effects[0].Describe(),
            Array.Empty<ICost>(),
            gelesen.Targets,
            gelesen.Effects,
            line);
    }

    private static ICardAbility? ReadCostAbilityOnAnyPermanent(XmageCard card, string text)
    {
        if (ReadHelldozerActivated(card, text) is { } helldozer) return helldozer;
        // Outlast N: "{N}, {T}: Put a +1/+1 counter on ~. Activate only as a sorcery."
        if (KeywordActivations.Expand(card, text) is { } expanded)
            return ReadCostAbilityOnAnyPermanent(card, expanded);
        // Exhaust — {cost}: effect (activate only once, CR 702.177a).
        if (KeywordActivations.ExhaustBody(text) is { } exhausted)
            return ReadCostAbilityOnAnyPermanent(card, exhausted) is ActivatedAbility { IsManaAbility: false } exhaust
                ? new ActivatedAbility(exhaust.Id, exhaust.Name, exhaust.Costs, exhaust.Targets, exhaust.Effects, text.Trim(),
                    exhaust.CanActivateOnSelf, [.. exhaust.Activation, new ActivateOnlyOnce(text.Trim())])
                : null;
        // Power-up — cost: effect (once; cheaper the turn it entered) and Boast — cost: effect (once each turn, after attacking).
        if (KeywordActivations.PowerUpOrBoastBody(text) is var (powerUp, rest))
            return ReadCostAbilityOnAnyPermanent(card, rest) is ActivatedAbility { IsManaAbility: false } keyed
                ? new ActivatedAbility(keyed.Id, keyed.Name, keyed.Costs, keyed.Targets, keyed.Effects, text.Trim(), keyed.CanActivateOnSelf,
                    powerUp ? [.. keyed.Activation, new ActivateOnlyOnce(text.Trim()), PowerUpCostReduction.Instance]
                        : [.. keyed.Activation, AttackedThisTurnCondition.Instance, new ActivationsPerTurnLimit(1, text.Trim())])
                : null;
        // Embalm / Eternalize / Encore {cost}: a sorcery-speed graveyard activation that exiles the card for a token copy.
        if (KeywordActivations.GraveyardTokenCopyOf(text) is var (copyMode, copyCost) && MagicCardTypes.IsPermanent(card.Types))
            return ReadCostBlock(copyCost, card) is { } copyPrice && copyPrice.All(cost => cost is MagicManaCost or ResourceCost)
                ? new ActivatedAbility($"{card.Id}:{copyMode}", char.ToUpperInvariant(copyMode[0]) + copyMode[1..], [.. copyPrice, new ExileSelfFromGraveyardCost()], [],
                    [new GraveyardTokenCopyEffect(copyMode)], text.Trim(), activation: [FromGraveyardCondition.Instance, SorceryTimingCondition.Instance])
                : null;
        // Transmute {cost} (CR 702.53): "{cost}, Discard this card: Search your library for a card with the same mana value as this card,
        // reveal it, put it into your hand, then shuffle. Transmute only as a sorcery."
        if (TransmuteLine().Match(text.Trim()) is { Success: true } transmute && card.ManaCost is { } printedCost)
            return ReadCostBlock(transmute.Groups["cost"].Value, card) is { } transmutePrice && transmutePrice.All(cost => cost is MagicManaCost or ResourceCost)
                ? new ActivatedAbility($"{card.Id}:transmute", "Transmute", [.. transmutePrice, new DiscardSelfCost()], [],
                    [new SearchLibraryEffect(1, FetchDestination.Hand, optional: true) { ManaValue = checked((int)MagicPermanentManaValue.OfPrinted(printedCost)) }],
                    text.Trim(), activation: [FromHandCondition.Instance, SorceryTimingCondition.Instance])
                : null;
        // Scavenge {cost}: "{cost}, Exile this card from your graveyard: Put a number of +1/+1 counters equal to this card's power
        // on target creature. Scavenge only as a sorcery."
        if (KeywordActivations.ScavengeCost(text) is { } scavenge)
            return ReadCostBlock(scavenge, card) is { } price && price.All(cost => cost is MagicManaCost or ResourceCost)
                ? new ActivatedAbility($"{card.Id}:scavenge", "Scavenge", [.. price, new ExileSelfFromGraveyardCost()], [MagicTargets.Creature],
                    [new ScavengeCountersEffect()], text.Trim(), activation: [FromGraveyardCondition.Instance, SorceryTimingCondition.Instance])
                : null;
        // "Channel — {cost}, Discard ~: ..." / "Bloodrush — ...": the ability word names a hand ability (CR 207.2c).
        if (HandAbilityWord().Match(text.Trim()) is { Success: true } word)
        {
            // "This ability costs {1} less to activate for each legendary creature you control." (the Kamigawa channel lands):
            // the last sentence reduces the generic part of this ability's own cost (CR 601.2f, 602.2b).
            var handText = word.Groups["rest"].Value;
            ActivationCostReductionForEach? reduction = null;
            if (ActivationCostReductionForEach.Read(handText, card.Name) is { } reading)
                (handText, reduction) = reading;
            return ReadCostAbilityOnAnyPermanent(card, handText) is ActivatedAbility { Activation: var zone } handAbility
                && zone.Any(condition => condition is FromHandCondition)
                && (reduction is null || handAbility.Costs.Any(cost => cost is MagicManaCost or ResourceCost { ResourceType: "mana" }))
                ? new ActivatedAbility(handAbility.Id, handAbility.Name, handAbility.Costs, handAbility.Targets, handAbility.Effects,
                    text.Trim(), handAbility.CanActivateOnSelf, reduction is null ? handAbility.Activation : [.. handAbility.Activation, reduction],
                    handAbility.IsManaAbility)
                : null;
        }
        var read = WithCostZone(ReadCostAbilityOnAnyPermanentZoneless(card, text));
        return read is ActivatedAbility activation ? LoyaltyCost.WithTiming(activation) : read;
    }

    // "{B}{B}{B}, {T}: Destroy target land. If that land was nonbasic, untap Helldozer."
    private static ICardAbility? ReadHelldozerActivated(XmageCard card, string text)
    {
        var m = System.Text.RegularExpressions.Regex.Match(text.Trim(),
            @"\A(?<cost>.+?): Destroy target land\. If that land was nonbasic, untap (?<name>.+?)\.\z",
            System.Text.RegularExpressions.RegexOptions.CultureInvariant);
        if (!m.Success) return null;
        if (!string.Equals(m.Groups["name"].Value, card.Name, StringComparison.Ordinal)) return null;
        if (ReadCostBlock(m.Groups["cost"].Value, card) is not { Count: > 0 } costs) return null;
        return new ActivatedAbility($"{card.Id}:helldozer", "Destroy target land", costs,
            [new TargetSpec("target land", (state, chooser, id) => state.Cards.TryGet(id) is { Zone.Kind: ZoneKind.Battlefield } && MagicRules.HasCurrentType(state, id, MagicCardTypes.Land))],
            [new DestroyTargetLandIfNonbasicUntapSourceEffect()], text.Trim());
    }

    // "This artifact deals 1 damage to you." is the permanent naming itself (current wording), not a rule about the mana.
    [GeneratedRegex(@"\A(?<head>[^:$]+: Add [^.$]+\.) (?<rest>(?!Activate|Spend|If |This (?!(?:artifact|creature|land|enchantment|Equipment|Vehicle|permanent) deals )|It |That )[A-Z][^$]*\.)\z", RegexOptions.CultureInvariant)]
    private static partial Regex ManaWithRider();

    // "{1}: Add {W}. If this ability has been activated four or more times this turn, sacrifice ~ at the beginning of the next end step."
    [GeneratedRegex(@"\A(?<cost>[^:$]+): Add (?<colors>(?:\{[WUBRGC]\})+)\. If this ability has been activated (?<n>one|two|three|four|five|six|seven|eight|nine|ten|\d+) or more times this turn, sacrifice (?<sac>.+?) at the beginning of the next end step\.\z", RegexOptions.CultureInvariant)]
    private static partial Regex ManaWithCountSacrifice();

    [GeneratedRegex(@"\ATransmute (?<cost>(?:\{[0-9WUBRG]\})+)(?:\s*(?:<i>)?\([^()]*\)(?:</i>)?)?\z", RegexOptions.CultureInvariant)]
    private static partial Regex TransmuteLine();

    [GeneratedRegex(@"\A(?:Channel|Bloodrush) ?(?:--|-|\u2014|\u2013|\uFFFD) (?<rest>.+)\z", RegexOptions.CultureInvariant)]
    private static partial Regex HandAbilityWord();

    /// <summary>Reinforce N—{cost} (CR 702.77a): "{cost}, Discard this card: Put N +1/+1 counters on target creature." from the hand.</summary>
    internal static ActivatedAbility? ReadReinforce(XmageCard card, string line) =>
        ReinforceLine().Match(line.Trim()) is { Success: true } reinforce
        && ReadCostAbilityOnAnyPermanent(card, $"{reinforce.Groups["cost"].Value}, Discard {card.Name}: Put "
                + (reinforce.Groups["n"].Value switch { "1" => "a", "2" => "two", "3" => "three", "4" => "four", "5" => "five", "6" => "six", var n => n })
                + $" +1/+1 counter{(reinforce.Groups["n"].Value == "1" ? "" : "s")} on target creature.")
            is ActivatedAbility { Activation: var zone } reinforced && zone.Any(condition => condition is FromHandCondition)
            ? new ActivatedAbility(reinforced.Id, "Reinforce", reinforced.Costs, reinforced.Targets, reinforced.Effects, line.Trim(),
                reinforced.CanActivateOnSelf, reinforced.Activation, reinforced.IsManaAbility)
            : null;

    internal static bool IsReinforceLine(string line) => ReinforceLine().IsMatch(line.Trim());

    [GeneratedRegex(@"\AReinforce (?<n>[1-9])\s*(?:--|-|\u2014|\u2013|\uFFFD)\s*(?<cost>(?:\{(?:\d{1,2}|[WUBRGC])\})+)(?:\s*(?:<i>)?\([^()]*\)(?:</i>)?)?\z", RegexOptions.CultureInvariant)]
    private static partial Regex ReinforceLine();

    // An ability that discards or exiles its own card from the graveyard functions only from that zone.
    private static ICardAbility? WithCostZone(ICardAbility? read) => read is ActivatedAbility { IsManaAbility: false } ability
        && (ability.Costs.Any(cost => cost is DiscardSelfCost) ? (ICondition)FromHandCondition.Instance
            : ability.Costs.Any(cost => cost is ExileSelfFromGraveyardCost) ? FromGraveyardCondition.Instance : null) is { } zone
        && !ability.Activation.Any(condition => condition is FromHandCondition or FromGraveyardCondition)
            ? new ActivatedAbility(ability.Id, ability.Name, ability.Costs, ability.Targets, ability.Effects, ability.Text,
                ability.CanActivateOnSelf, [.. ability.Activation, zone], ability.IsManaAbility)
            : read;

    private static ICardAbility? ReadCostAbilityOnAnyPermanentZoneless(XmageCard card, string text)
    {
        // "Threshold - {G}{W}: ..." / "Metalcraft - ..." / "Delirium -- ...": the ability word is
        // naming the ability (CR 207.2c), not part of its cost; the condition it announces is printed
        // in the activation text and read below (ActivateOnlyIfCondition).
        var stripped = AbilityWords.Strip(text.Trim());
        if (stripped != text.Trim())
            return ReadCostAbilityOnAnyPermanentZoneless(card, stripped);

        // Trailing reminder text after the last sentence is not rules text (CR 207.2): "{G}: Regenerate ~. (The next time ...)"
        // and "{T}: Add {C}. ({C} represents colorless mana.)" are read without it.
        if (TrailingReminder().Match(text) is { Success: true } reminder)
            return ReadCostAbilityOnAnyPermanentZoneless(card, text[..reminder.Index].TrimEnd());

        // A printed sorcery-timing limit is likewise a condition on activating (CR 602.5d).
        if (SorceryTimingCondition.Split(text.Trim()) is { } untimed)
            return ReadCostAbilityOnAnyPermanent(card, untimed) is ActivatedAbility { IsManaAbility: false } timed
                ? new ActivatedAbility(timed.Id, timed.Name, timed.Costs, timed.Targets, timed.Effects, text.Trim(), timed.CanActivateOnSelf,
                    [.. timed.Activation, SorceryTimingCondition.Instance])
                : null;
        // "Activate only during your upkeep / your turn / combat": a window on activating (ActivationWindowCondition).
        if (ActivationWindowCondition.Split(text.Trim()) is { } windowed)
            return ReadCostAbilityOnAnyPermanent(card, windowed.Body) is ActivatedAbility { IsManaAbility: false } inWindow
                ? new ActivatedAbility(inWindow.Id, inWindow.Name, inWindow.Costs, inWindow.Targets, inWindow.Effects, text.Trim(),
                    inWindow.CanActivateOnSelf, [.. inWindow.Activation, windowed.Condition])
                : null;
        if (ActivateOnlyIfCondition.Split(text.Trim(), card.Name) is { } gated)
            return ReadCostAbilityOnAnyPermanent(card, gated.Body) is ActivatedAbility { IsManaAbility: false } onlyIf
                ? new ActivatedAbility(onlyIf.Id, onlyIf.Name, onlyIf.Costs, onlyIf.Targets, onlyIf.Effects, text.Trim(),
                    onlyIf.CanActivateOnSelf, [.. onlyIf.Activation, gated.Condition])
                : null;
        // "Activate only once.": a condition on activating, once per object.
        if (ActivateOnlyOnce.Split(text.Trim()) is { } once)
            return ReadCostAbilityOnAnyPermanentCore(card, once) is ActivatedAbility read && !read.IsManaAbility
                ? new ActivatedAbility(read.Id, read.Name, read.Costs, read.Targets, read.Effects, text.Trim(), read.CanActivateOnSelf,
                    [.. read.Activation, new ActivateOnlyOnce(text.Trim())])
                : null;
        // A printed per-turn limit is a condition on activating, not part of the body the readers below know.
        if (ActivationsPerTurnLimit.Split(text.Trim()) is { } limited)
            return ReadCostAbilityOnAnyPermanentCore(card, limited.Body) is ActivatedAbility read
                ? new ActivatedAbility(read.Id, read.Name, read.Costs, read.Targets, read.Effects, text.Trim(), read.CanActivateOnSelf,
                    [.. read.Activation, new ActivationsPerTurnLimit(limited.Maximum, text.Trim())], read.IsManaAbility)
                : null;
        return ReadCostAbilityOnAnyPermanentCore(card, text);
    }

    [GeneratedRegex(@"\s*(?:<i>)?\([^()]*\)(?:</i>)?\s*\z", RegexOptions.CultureInvariant)]
    private static partial Regex TrailingReminderText();

    private static ICardAbility? ReadCostAbilityOnAnyPermanentCore(XmageCard card, string text)
    {
        var colon = text.IndexOf(':');

        if (colon <= 0)
            return null;

        // Kein Doppelpunkt am Anfang, und kein Text, der nur aus Kosten besteht - das waere
        // eine Karte ohne Wirkung, und die gibt es nicht.
        var kostenText = text[..colon];

        // Self-naming costs ("... from Hoofprints of the Stag") share the same budget as the
        // shortened "this enchantment" wording they replaced; count the self-reference as "~".
        var costShape = card.Name.Length > 0
            ? kostenText.Replace(card.Name, "~", StringComparison.OrdinalIgnoreCase)
            : kostenText;

        // "{1}{W}, Sacrifice two other artifacts and/or creatures, Pay 2 life" (a Phyrexian variant of Mondrak's cost) is 67.
        if (costShape.Length > 80)
            return null;

        // Eine Klammer ist der Normalfall, aber nicht der einzige. "Sacrifice a creature: Draw a
        // card" und "Discard a card: Draw a card" sind Aktivierungen, und ihre Kosten stehen im
        // Klartext statt in geschweiften Klammern. Die alte Regel hier verlangte eine Klammer
        // und hat damit 767 Opfer-Kosten und 155 Discard-Kosten ungelesen gelassen - die
        // haeufigsten Kosten im Spiel, die nicht Mana sind.
        //
        // Der Schutz, den die Klammer angeblich bietet, ist an anderer Stelle: ReadCostBlock
        // gibt null zurueck wenn es nichts erkennt, und "Whenever you cast a spell: ..." faellt
        // an der Verb-Liste weiter unten durch. Diese Zeile hat also Kostenlos-Saetze gar nicht
        // verhindert, sondern nur die mit Wortkosten.
        if (!kostenText.Contains('{') && !SentenceCostText().IsMatch(kostenText) && LoyaltyCost.Read(kostenText, card) is null)
            return null;

        var kosten = ReadCostBlock(kostenText, card);

        if (kosten is null || kosten.Count == 0)
            return null;

        var wirkungText = text[(colon + 1)..].TrimStart();
        // A trailing parenthetical is reminder text ("({snow} can be paid with one mana from a snow
        // permanent.)"), never part of the effect sentence the readers below walk.
        while (TrailingReminderText().Match(wirkungText) is { Success: true } reminder && reminder.Index > 0)
            wirkungText = wirkungText[..reminder.Index].TrimEnd();

        // "Draw a card. Activate (?:this ability )?only if you created a token this turn." (Idol of Oblivion):
        // the limit sentence gates activation; the readers below walk the body without it.
        ICondition[] tokenLimit = CreatedTokenActivationLimit().IsMatch(wirkungText)
            ? [new CreatedTokenThisTurnCondition()] : [];
        if (tokenLimit.Length > 0)
            wirkungText = Regex.Replace(wirkungText, @"\s*Activate (?:this ability )?only if you created a token this turn\.?\z", "", RegexOptions.IgnoreCase);
        // "Activate this ability only during your turn." (Humble Defector): likewise an activation limit.
        ICondition[] yourTurnLimit = Regex.IsMatch(wirkungText, @"\s*Activate this ability only during your turn\.?\z", RegexOptions.IgnoreCase)
            ? [new YourTurnActivationCondition()] : [];
        if (yourTurnLimit.Length > 0)
            wirkungText = Regex.Replace(wirkungText, @"\s*Activate this ability only during your turn\.?\z", "", RegexOptions.IgnoreCase);
        var activationLimits = tokenLimit.Concat(yourTurnLimit).ToArray();

        if (wirkungText.Length == 0)
            return null;

        // "{2}{B}: Return ~ from your graveyard to the battlefield tapped." functions from the graveyard.
        // A generic-only mana cost ("{6}") is read as a ResourceCost.
        // Its costs may also select cards ("Sacrifice two artifacts", "Discard a card"); at most one such selection.
        if (GraveyardActivations.ReadReturn(wirkungText, card.Name) is { } fromGraveyard && kosten.All(GraveyardActivations.IsPayableFromGraveyard)
            && kosten.Count(GraveyardActivations.SelectsCards) <= 1)
            return new ActivatedAbility($"{card.Id}:graveyard", fromGraveyard.Describe(), kosten, Array.Empty<ITargetSpec>(),
                [fromGraveyard], text, activation: [FromGraveyardCondition.Instance]);

        // "{2}{G}: Transform ~." on a transforming double-faced card (CR 701.28).
        if (Transforming.IsFace(card.Name, card.SetName, card.CollectorNumber) && Transforming.IsTransformSentence(wirkungText, card.Name))
            return new ActivatedAbility($"{card.Id}:ability", "Transform", kosten, Array.Empty<ITargetSpec>(),
                [new TransformSelfEffect()], text);

        var wirkung = new CardDefinition
        {
            Id = card.Id,
            Name = card.Name,
            OracleText = wirkungText,
            Types = card.Types,
        };

        // "Add {C}{C}" ist kein Effekt den der Zauber-Leser kennt: es ist Mana in einer
        // frei gewaehlten Farbe, und der Zauber-Leser liest Karten, keine Landfaehigkeiten. Die
        // Infrastruktur existiert - AnyColourMana nimmt eine Anzahl und baut daraus genau so
        // viele getrennte Effekte - sie war nur nie von hier aus aufgerufen.
        //
        // Vor dem Zauber-Leser, weil dieser "Add {C}{C}" nicht liest und dann die Faehigkeit
        // ablehnt: es waere eine Karte mit Kosten und ohne Wirkung, also eine die beim
        // Aktivieren nichts tut und kein Mana gibt.
        // Only "of any color" is a color choice. A bare "Add {C}{C}" is that many colorless mana with exactly the printed costs;
        // this branch used to turn it into one mana of any color and append a second {T} to them.
        // "..., Sacrifice ~: Add one mana of any color. Draw a card." (CR 605.1a): the mana ability read from its first sentence,
        // with the following plain instructions done right after the mana is added.
        if (Regex.Match(wirkungText, @"\A(?<head>Add [^.]+\.) (?<rest>(?!Activate|Spend|If |This |It |That )[A-Z][^.]*\.)\z", RegexOptions.CultureInvariant) is { Success: true } rider
            && ReadCostAbilityOnAnyPermanentCore(card, $"{kostenText}: {rider.Groups["head"].Value}") is ActivatedAbility { IsManaAbility: true } manaHead
            && ExactTriggerBody.Read(AsTriggerBody(rider.Groups["rest"].Value, card.Name), card.Name) is { Count: > 0 } riderEffects
            && riderEffects.All(effect => effect is DrawCardsEffect or ChangeLifeEffect or DamagePlayerEffect or MillSelfEffect))
            return new ActivatedAbility(manaHead.Id, manaHead.Name, manaHead.Costs, manaHead.Targets, [.. manaHead.Effects, .. riderEffects],
                text, manaHead.CanActivateOnSelf, manaHead.Activation, isManaAbility: true);

        if (Regex.Match(wirkungText, @"\AAdd (?<symbols>(?:\{C\})+)\.\z", RegexOptions.CultureInvariant) is { Success: true } colorless)
        {
            var amount = colorless.Groups["symbols"].Value.Length / 3;
            return new ActivatedAbility($"{card.Id}:ability", $"Add {amount} colorless mana", kosten, Array.Empty<ITargetSpec>(),
                [new AddManaEffect(MagicColors.Colorless, amount)], text, isManaAbility: true);
        }

        if (ScaledManaActivation.Read(card, text, wirkungText, kosten) is { } scaledMana)
            return scaledMana;

        if (AddChosenColorManaEffect.Read(card.Name, card.Types, card.OracleText, wirkungText) is { } chosenColor)
            return new ActivatedAbility($"{card.Id}:ability", chosenColor.Describe(), kosten, Array.Empty<ITargetSpec>(),
                [chosenColor], text, isManaAbility: true);

        if (wirkungText is "Add one mana of any color." or "Add one mana of any colour."
            or "Add one mana of any color to your mana pool." or "Add one mana of any colour to your mana pool."
            or "Add one mana of any color to your manan pool.")
            return new ActivatedAbility($"{card.Id}:ability", "Add one mana of any color", kosten, Array.Empty<ITargetSpec>(),
                [new AddAnyManaEffect()], text, isManaAbility: true);

        if (AnyColourManaInEffect(wirkungText) is { } anzahl
            && wirkungText.Contains(" of any ", StringComparison.OrdinalIgnoreCase))
        {
            return AnyColourMana(card, text, anzahl, kosten);
        }

        // "{B}: Nantuko Shade gets +1/+1 until end of turn." targets nothing: the source is the
        // recipient, so the spell reader's target-based pump cannot express it. Read it here, on the
        // activation path; a different subject falls through to the spell reader below.
        // Only the source's own name is this branch's business. "Target creature gets +1/+1 until
        // end of turn" has the same shape with a different subject and belongs to the spell reader,
        // so a mismatched name must fall through instead of being claimed and refused.
        if (SourceStatsPump().Match(wirkungText) is { Success: true } pump
            && pump.Groups["name"].Value.Equals(card.Name, StringComparison.OrdinalIgnoreCase))
        {
            if (!int.TryParse(pump.Groups["power"].Value, out var power)
                || !int.TryParse(pump.Groups["toughness"].Value, out var toughness)
                || (power == 0 && toughness == 0))
                return null;

            return new ActivatedAbility(
                $"{card.Id}:ability",
                new ModifySourceStatsEffect(power, toughness).Describe(),
                kosten,
                Array.Empty<ITargetSpec>(),
                new IEffect[] { new ModifySourceStatsEffect(power, toughness) },
                text);
        }

        if (SourceSelfBody.Read(card.Name, wirkungText) is { } self)
            return new ActivatedAbility($"{card.Id}:ability", self.Describe(), kosten, Array.Empty<ITargetSpec>(), [self], text);

        if (FlipCards.ReadActivation(card, wirkungText) is { } flip)
            return new ActivatedAbility($"{card.Id}:ability", flip.Effects[0].Describe(), kosten, flip.Targets, flip.Effects, text, activation: activationLimits);

        if (ExactActivationBody.Read(card.Name, wirkungText) is { } exact)
            return new ActivatedAbility($"{card.Id}:ability", exact.Effects[0].Describe(), kosten, exact.Targets, exact.Effects, text, activation: activationLimits);

        if (ReadTapDrawDiscardBody(card, text, wirkungText, kosten, activationLimits) is { } loot)
            return loot;

        if (ReadTargetTapDrawDiscardBody(card, text, wirkungText, kosten) is { } targetedLoot)
            return targetedLoot;

        // The activation's body is an instruction, not a whole instant or sorcery. Reuse the
        // complete mandatory draw/life program instead of the spell reader's lossy draw prefix.
        if (ReadDrawAndLifeBody(wirkungText) is { } drawEffects)
        {
            return new ActivatedAbility(
                $"{card.Id}:ability",
                drawEffects[0].Describe(),
                kosten,
                Array.Empty<ITargetSpec>(),
                drawEffects,
                text, activation: activationLimits);
        }

        // "You gain 1 life for each Elf on the battlefield." / "Draw a card for each creature you control.": the counted
        // trigger-body instruction (ForEachCount) is the same program on an activation.
        if (wirkungText.Contains(" for each ", StringComparison.Ordinal) || wirkungText.Contains("where X is the number of", StringComparison.Ordinal))
            if (ExactTriggerBody.Read(AsTriggerBody(wirkungText, card.Name), card.Name) is { Count: > 0 } counted
                && counted.All(effect => effect is CountedGainOrDrawEffect or CountedSelfPumpEffect
                    || effect is CountedProgramEffect program && program.Effects().All(IsPlainActivationEffect)))
                return new ActivatedAbility($"{card.Id}:ability", counted[0].Describe(), kosten, Array.Empty<ITargetSpec>(), counted, text);

        // A recognized draw/life body with unread quantity, recipient or continuation is owned
        // refusal, not permission to fall back to a draw-only activation.
        if (DrawLifeActivationCandidate().IsMatch(wirkungText))
            return null;

        // "Tap target <creature>. It doesn't untap ... for as long as ~ remains tapped." (Ice Floe):
        // the spell walk refuses a land's own text, so the freeze is read here like the Hideaway payoff.
        if (SpellInterpreter.ReadFreezeTap(wirkungText, card.Name) is { } freeze)
            return new ActivatedAbility($"{card.Id}:ability", "Tap target creature", kosten, [freeze.Spec], [freeze.Effect], text);

        var gelesen = SpellInterpreter.Read(
            wirkung, new MagicMana.ManaCost(0, Array.Empty<MagicColors>()));

        // A complete multi-clause untargeted body the exact-trigger reader reads whole is a full activation program.
        // This catches bodies where SpellInterpreter partially reads only the first sentence.
        if (wirkungText.Length > 1
            && ExactTriggerBody.Read(AsTriggerBody(wirkungText, card.Name), card.Name) is { Count: > 1 } fullClauses
            && fullClauses.All(IsPlainActivationEffect))
            return new ActivatedAbility($"{card.Id}:ability", fullClauses[0].Describe(), kosten, Array.Empty<ITargetSpec>(), fullClauses, text);

        // An untargeted body the strict trigger-body clauses read completely ("Creatures you control gain indestructible
        // until end of turn.", "You gain 2 life and draw a card.") is the same program on an activation, as long as it asks
        // no question bound to a trigger.
        if (gelesen is not { Effects.Count: > 0 } && wirkungText.Length > 1
            && ExactTriggerBody.Read(AsTriggerBody(wirkungText, card.Name), card.Name) is { Count: > 0 } clauses
            && clauses.All(IsPlainActivationEffect))
            return new ActivatedAbility($"{card.Id}:ability", clauses[0].Describe(), kosten, Array.Empty<ITargetSpec>(), clauses, text);

        // A single-target body the trigger readers read whole ("~ deals 1 damage to target player.", "Target creature gets
        // +1/+1 and gains trample until end of turn.") is the same program on an activation; the target is chosen as the
        // ability is activated (CR 602.2b) instead of as a trigger is put on the stack.
        // "You may tap or untap target creature." is the same question with a third answer (do neither).
        if (gelesen is not { Effects.Count: > 0 } && wirkungText.Length > 1
            && TargetedTriggerBody.Read(AsTriggerBody(wirkungText, card.Name), card.Name) is { } targeted
            && (!wirkungText.StartsWith("You may ", StringComparison.Ordinal) || targeted.Effects is [TapOrUntapTargetEffect { Optional: true }])
            && targeted.Effects.Count > 0 && targeted.Effects.All(effect => effect is not (OptionalTriggerEffect or TargetedBody)))
            return new ActivatedAbility($"{card.Id}:ability", targeted.Describe(), kosten, [targeted.Spec], targeted.Effects, text);

        if (gelesen is not { Effects.Count: > 0 })
            return null;

        return new ActivatedAbility(
            $"{card.Id}:ability",
            gelesen.Effects[0].Describe(),
            kosten,
            gelesen.Targets,
            gelesen.Effects,
            text,
            // A fully read, untargeted fixed-mana body is a mana ability even without a tap cost.
            isManaAbility: gelesen.Targets.Count == 0 && gelesen.Effects.All(effect => effect is AddManaEffect)
                && Regex.IsMatch(wirkungText, @"\AAdd (?:\{[WUBRGC]\})+\.\z", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant));
    }

    /// <summary>
    /// How many "{C}" symbols the effect asks for, or null when it is not a mana effect.
    /// </summary>
    /// <remarks>
    /// <para>
    /// <b>The whole text has to be the mana, not a part of it.</b> "Add {C}{C}, then draw a card"
    /// is two effects and reading only the first would give a card that adds mana and loses the
    /// rest of the sentence. That is a card which does less than it prints, which is the failure
    /// this whole line of work keeps refusing to produce.
    /// </para>
    /// <para>
    /// <b>"of any one color" and "of any color" are the same effect.</b> {C} already means "any
    /// one colour" and the words are the printed form of it; counting symbols rather than words
    /// means the count is right for both.
    /// </para>
    /// </remarks>
    [GeneratedRegex(@"(?<=\.)\s*\((?![^()]*\{(?:snow|S)\})[^()]*\)\s*\z", RegexOptions.CultureInvariant)]
    private static partial Regex TrailingReminder();

    // The legacy reader reads some sentences lossily into a shape no gate admits, while the exact fallback reads the same
    // sentence into a supported one ("Whenever a creature you control dies, you draw a card and lose 1 life."): take the
    // supported reading. A legacy reading that is admitted, or a fallback that is not, keeps the legacy result.
    private static ICardAbility? PreferSupported(XmageCard card, ICardAbility? read, Func<TriggeredAbility?> fallback)
    {
        if (read is not TriggeredAbility legacy) return read;
        var definition = new CardDefinition
        {
            Id = card.Id, Name = card.Name, Types = card.Types, OracleText = card.OracleText,
            SetCode = card.SetName, CollectorNumber = card.CollectorNumber,
        };
        // Exact recipes keep the legacy shape they certify (Black Market's death counter).
        if (MagicRules.SupportsAutomaticTrigger(definition, legacy) || legacy.Text == BlackMarketRecipe.DeathText) return legacy;
        return fallback() is { } exact && exact.Text == legacy.Text && MagicRules.SupportsAutomaticTrigger(definition, exact) ? exact : legacy;
    }

    // A sentence as it reads after a trigger's comma: lower-case first word, except the card's own name.
    private static string AsTriggerBody(string sentence, string cardName) =>
        sentence.StartsWith(cardName, StringComparison.Ordinal)
        || cardName.Contains(',') && sentence.StartsWith(cardName[..cardName.IndexOf(',')], StringComparison.Ordinal)
            ? sentence : char.ToLowerInvariant(sentence[0]) + sentence[1..];

    private static bool IsPlainActivationEffect(IEffect effect) => effect is DrawCardsEffect or ChangeLifeEffect or SacrificedValueEffect
        or SwitchSourcePowerToughnessEffect or RemoveSourceFromCombatEffect
        or ChangeLifeForEachEffect or DamagePlayerEffect or DamageEachOpponentEffect or AttackSelfPumpEffect or CounterOnEachCreatureEffect or MillSelfEffect
        or PlusOneCounterOnSourceEffect or SacrificeSourceEffect or ExileSourceEffect or ExileEnchantedCreatureEffect or SelfExtraTurnRecipe.ExtraTurnInstruction or ReturnSourceToHandEffect or ModifyControlledCreatureStatsEffect
        or UntapSourceEffect or UntapControlledCreaturesEffect or UntapAttackedCreaturesEffect or UntapAttackingCreaturesEffect or UntapSourceAndControlledSubtypeCreaturesEffect or AdditionalCombatEffect or CreateTokenEffect or TakeDesignationEffect or DrawEachPlayerEffect or LoseLifeEachPlayerEffect
        or GetEnergyEffect or CountedSelfPumpEffect or CountedGainOrDrawEffect
        or PlayersMillEffect or LoseHalfLifeEffect or ShuffleGraveyardIntoLibraryEffect or ShuffleTargetGraveyardIntoLibraryEffect or GraveyardReturnSweepEffect or SourceToLibraryTopEffect
        or PreventAllCombatDamageUntilEndOfTurnEffect or ExploreSourceEffect or AmassEffect or PopulateEffect
        or GrantSourceKeywordEffect or SourceTurnRestrictionEffect or NamedCounterOnSourceEffect or SubjectGroupEffect or TopCardsPickEffect or TopCardSortEffect or TopCardMayPutEffect or SubjectDamageSweepEffect or RevealTakeAllEffect or SourceDamageSweepEffect or EachPlayerWheelEffect or HandWheelEffect or DiscardEffect
        or SourceCanAttackIgnoringDefenderEffect or LoseSourceKeywordEffect or TargetCanAttackIgnoringDefenderEffect or BasePowerToughnessEffect
        // "Return a tapped land you control to its owner's hand." (Living Twister): chosen on resolution, answered as the activation resolves.
        or ReturnOwnPermanentEffect
        or DestroyEachTypeManaValueAtMostEffect
        or CreateTokenCopyEffect { Target: false }
        || effect is CountedProgramEffect counted && counted.Effects().All(IsPlainActivationEffect);

    private static int? AnyColourManaInEffect(string text)
    {
        var m = AddAnyColourMana().Match(text.Trim().TrimEnd('.'));

        if (!m.Success)
            return null;

        return m.Groups["symbols"].Value.Count(c => c == '{') / 2;
    }

    [GeneratedRegex(
        @"^add\s+(?<symbols>(?:\{C\}\s*)+)(?:of any (?:one )?colou?r)?$",
        RegexOptions.IgnoreCase)]
    private static partial Regex AddAnyColourMana();

    /// <summary>
    /// A land whose activation costs more than a tap: something before the colon, something after.
    /// </summary>
    /// <remarks>
    /// <para>
    /// Two printed forms share this shape, and they are the whole of it in the 82 decks - 42 distinct
    /// cards:
    /// </para>
    /// <list type="bullet">
    /// <item>the fetch lands, 35 of them:
    /// "{tap}, Pay 1 life, Sacrifice Misty Rainforest: Search your library for a Forest or Island
    /// card and put it onto the battlefield. Then shuffle your library."</item>
    /// <item>the life-payment duals, 7 of them: "Waterlogged Grove, Silent Clearing, Sunbaked
    /// Canyon" and their kin print "{T}, Pay 1 life: Add {G} or {U}." and a second, mana-costing
    /// "{1}, {T}, Sacrifice &lt;this land&gt;: Draw a card."</item>
    /// </list>
    /// <para>
    /// Both are one field with a colon in the middle, and every pattern in the interpreter is
    /// anchored at the start of a sentence. Read as one string, all forty-two fail - not because the
    /// effect is unknown but because the effect is behind the colon and no reader here looked there.
    /// </para>
    /// <para>
    /// The costs are read from the block before the colon, never guessed: a tap, a number of life,
    /// and a sacrifice. The sacrifice is paid by the source, because every card that prints it names
    /// itself and nothing else.
    /// </para>
    /// </remarks>
    private static bool TryReadColonCostAbility(
        XmageCard card,
        string text,
        [NotNullWhen(true)] out ICardAbility? ability)
    {
        ability = null;

        var colon = text.IndexOf(':');

        if (colon < 0)
            return false;

        var costText = text[..colon];
        var effectText = text[(colon + 1)..].TrimStart();

        var costs = ReadCostBlock(costText, card);

        if (costs is null)
            return false;

        if (ReadTapDrawDiscardBody(card, text, effectText, costs) is { } loot)
        {
            ability = loot;
            return true;
        }

        // A fetch, or mana. Anything else behind the colon is a card this reader does not know, and
        // is refused rather than given an effect it did not print.
        // The search has to be the whole body: an instruction before or behind it ("Destroy target nonbasic land ...", "Return ~ to its
        // owner's hand ...", "Activate only if ...") is part of what the player pays for.
        var search = SearchIsWholeBody().IsMatch(effectText) ? SpellInterpreter.ReadSearch(effectText) : null;

        if (search is not null)
        {
            ability = new ActivatedAbility(
                $"{card.Id}:fetch",
                "Fetch a basic land",
                costs,
                Array.Empty<ITargetSpec>(),
                new IEffect[] { search },
                text);

            return true;
        }

        // "Draw a card." - the second half of every life-payment dual: "{1}, {T}, Sacrifice
        // <this land>: Draw a card." is how Waterlogged Grove, Silent Clearing and Sunbaked Canyon
        // turn a basic land into a card. Without it a dual land is a strictly worse single land.
        //
        // One card only, and refused otherwise. "Draw a card" and "draw three cards" are different
        // cards, and a reader that quietly took one for the other would be a card that lies in the
        // direction a player cannot check.
        if (System.Text.RegularExpressions.Regex.IsMatch(
                effectText,
                @"^Draw a card\.\s*$",
                System.Text.RegularExpressions.RegexOptions.IgnoreCase))
        {
            ability = new ActivatedAbility(
                $"{card.Id}:draw",
                "Draw a card",
                costs,
                Array.Empty<ITargetSpec>(),
                new IEffect[] { new DrawCardsEffect(1) },
                text);

            return true;
        }

        // "Add {G} or {U}" - the same mana reader every other land uses, given the costs from the
        // block before the colon. It is handed the effect half alone: its patterns are anchored at
        // the start of a sentence, and "{T}, Pay 1 life: Add {G} or {U}." begins with the costs.
        // Handed the whole field it matches nothing, which is how Waterlogged Grove, Silent
        // Clearing and Sunbaked Canyon stayed unreadable in seven decks.
        // The tap is put back in front of the effect. Every mana pattern is anchored at "{T}: Add",
        // and a land that printed its tap in a cost block before the colon has no such prefix - so
        // handed the effect half alone, "Add {G} or {U}." matches nothing at all.
        //
        // Only the tap. The {1} of "{1}, {T}, Sacrifice this land: Draw a card." is the mana cost of
        // the *other* ability, and putting it here would let a card that pays one mana produce two
        // mana for a tap.
        var hasTap = TapInCost().IsMatch(costText);
        var manaEffect = hasTap ? $"{{T}}: {effectText}" : effectText;

        if (TryReadManaAbility(card, manaEffect, out var mana))
        {
            // CR 605.1a: no target, adds mana, not a loyalty ability - so this IS a mana ability,
            // and CR 605.3b resolves it without the stack. The flag was left at its default here,
            // which put every life-payment land's mana half on the stack: it could not be activated
            // inside a payment window, it could be responded to, and the shared choice adapter
            // (DualManaChoices) refuses to offer modes for an ability it does not classify as mana -
            // so Mana Confluence, Waterlogged Grove and their kin offered one mode instead of five.
            // The `:draw` half above stays a non-mana ability on purpose.
            ability = new ActivatedAbility(
                $"{card.Id}:tap_mana_life",
                mana.Name,
                costs,
                Array.Empty<ITargetSpec>(),
                mana.Effects,
                text,
                isManaAbility: true);

            return true;
        }

        return false;
    }

    /// <summary>
    /// The costs printed before a colon, or null when the block is not a cost at all.
    /// </summary>
    /// <remarks>
    /// <para>
    /// Null rather than an empty list, because "no costs before the colon" is a different thing from
    /// "costs this reader does not know". A land with an unknown cost is refused; a land with no cost
    /// is not a land that fetches anything.
    /// </para>
    /// <para>
    /// A tap, "Pay N life" and "Sacrifice &lt;name&gt;" are the whole vocabulary here. Anything else in
    /// the block gives null, so a card paying with a card from hand is left unimplemented rather than
    /// given a cheaper version of itself.
    /// </para>
    /// </remarks>
    /// <summary>
    /// A cost printed as a sentence rather than in braces: "Sacrifice a creature", "Discard a
    /// card", "Pay 3 life".
    /// </summary>
    /// <remarks>
    /// <para>
    /// <b>Closed list of verbs, not a pattern.</b> The cost list in the engine has four members -
    /// mana, tap, life, sacrifice, discard - and a card whose cost uses a verb outside that list is
    /// a card the engine cannot pay for. Accepting any verb would read it and then fail at the
    /// moment of paying, which is a worse place to find out.
    /// </para>
    /// <para>
    /// <b>The number is read from the verb's own object.</b> "Sacrifice three creatures" is a
    /// different card from "Sacrifice a creature" and costs three permanents; ReadCostBlock reads
    /// the count and this only decides whether to try.
    /// </para>
    /// </remarks>
    [GeneratedRegex(
        @"^\s*(?:Sacrific\w*|Discard\s+|Pay\s+(?:\d+|\{[A-Z0-9]+\})|"
        + @"Exile\s+|Return\s+|Reveal\s+the\s+top|Remove\s+|Tap\s+(?:an?|one|two|three|four|five|\d+)\s+untapped|Put\s+an?\s+[-+]\d)\b",
        RegexOptions.IgnoreCase)]
    private static partial Regex SentenceCostText();

    private static List<ICost>? ReadCostBlock(string text, XmageCard source)
    {
        // A name with a comma ("Discard Otawara, Soaring City") is the card itself; the cost parts below split at commas.
        if (source.Name.Contains(',', StringComparison.Ordinal))
            text = text.Replace("Discard " + source.Name, "Discard this card", StringComparison.Ordinal);
        var costs = new List<ICost>();
        if (LoyaltyCost.Read(text, source) is { } loyalty) return [loyalty];

        // Keep generic-only legacy costs, but preserve every colored/colorless requirement.
        // Activation-only mana costs have no comma; tap/life/source costs can follow a comma.
        var mana = ManaBeforeCostBlock().Match(text);

        // Hybrid symbols ({W/B}, {2/R}) are paid by an announced half each (HybridManaCost, CR 107.4e, 602.2b).
        if (mana.Success && HybridMana.Has(mana.Groups["amount"].Value))
        {
            if (HybridMana.Cost(mana.Groups["amount"].Value, null) is null) return null;
            costs.Add(new HybridManaCost(mana.Groups["amount"].Value.ToUpperInvariant()));
        }
        else if (mana.Success)
        {
            var generic = 0;
            var snow = 0;
            var colors = new List<MagicColors>();
            foreach (System.Text.RegularExpressions.Match symbol in System.Text.RegularExpressions.Regex.Matches(mana.Groups["amount"].Value, @"\{([^}]+)\}"))
            {
                var value = symbol.Groups[1].Value;
                if (value.Equals("snow", StringComparison.OrdinalIgnoreCase) || value == "S") snow++;
                else if (value.Length == 1 && ColourOf(value) is { } color) colors.Add(color);
                else if (int.TryParse(value, out var amount) && amount >= 0 && (long)generic + amount <= int.MaxValue)
                    generic += amount;
                else return null;
            }
            if ((long)generic + colors.Count + snow > int.MaxValue) return null;
            if (colors.Count > 0 || snow > 0) costs.Add(new MagicManaCost(new(generic, colors, snow)));
            else costs.Add(new ResourceCost("mana", generic));
        }
        else if (text.TrimStart().StartsWith('{') && !text.TrimStart().StartsWith("{T}", StringComparison.OrdinalIgnoreCase)
            && !text.TrimStart().StartsWith("{tap}", StringComparison.OrdinalIgnoreCase)) return null;

        var remaining = mana.Success ? text[mana.Length..] : text;
        // Selected-card costs that the older readers below would only read in part: filtered or several discards, returns
        // of a permanent you control, several or alternative sacrifices (SelectedCardsCost, paid through the chosen cards).
        if (SelectedDiscardInCost().Match(remaining) is { Success: true } discardSome && CountWord(discardSome.Groups["n"].Value) is { } discardCount
            && (discardCount > 1 || discardSome.Groups["kind"].Success)
            && (discardSome.Groups["kind"].Success ? SelectedFilter(discardSome.Groups["kind"].Value.Trim()) : "card") is { } discardFilter)
        {
            costs.Add(new SelectedCardsCost(false, discardFilter, discardCount) { Mode = SelectedCardsMode.Discard });
            remaining = SelectedDiscardInCost().Replace(remaining, " ");
        }
        else if (SelectedReturnInCost().Match(remaining) is { Success: true } returning && CountWord(returning.Groups["n"].Value) is { } returnCount
                 && AlternativeFilter(returning.Groups["kind"].Value) is { } returnFilter)
        {
            costs.Add(new SelectedCardsCost(false, returnFilter, returnCount) { Mode = SelectedCardsMode.Return });
            remaining = SelectedReturnInCost().Replace(remaining, " ");
        }
        else if (SelectedSacrificeInCost().Match(remaining) is { Success: true } sacrificing
                 && (sacrificing.Groups["kind"].Value.Contains(" or ", StringComparison.Ordinal) || sacrificing.Groups["n"].Value is not ("a" or "an" or "another"))
                 && (sacrificing.Groups["n"].Value is "a" or "an" or "another" ? 1 : CountWord(sacrificing.Groups["n"].Value)) is { } sacrificeCount
                 && (AlternativeFilter(sacrificing.Groups["kind"].Value) ?? SelectedPermanentFilter(sacrificing.Groups["kind"].Value)) is { } sacrificeFilter)
        {
            costs.Add(new SelectedCardsCost(false, sacrificeFilter, sacrificeCount)
            {
                Mode = SelectedCardsMode.Sacrifice,
                Another = sacrificing.Groups["n"].Value == "another" || sacrificing.Groups["other"].Success,
            });
            remaining = SelectedSacrificeInCost().Replace(remaining, " ");
        }
        // "Exile ~": the source exiles itself from the battlefield (ExileSourceActivationCost).
        else if (ExileSelfInCost().Match(remaining) is { Success: true } exileSelf && IsSourceSacrificeSubject(source, exileSelf.Groups["who"].Value.Trim()))
        {
            costs.Add(new ExileSourceActivationCost());
            remaining = ExileSelfInCost().Replace(remaining, " ");
        }
        var taps = TapInCost().Matches(remaining);
        if (taps.Count > 1) return null;
        if (taps.Count == 1)
        {
            costs.Add(new TapCost());
            remaining = TapInCost().Replace(remaining, " ");
        }
        // "{Q}": the untap symbol (UntapSourceCost); never together with {T}.
        var untaps = UntapInCost().Matches(remaining);
        if (untaps.Count > 1 || untaps.Count == 1 && taps.Count == 1) return null;
        if (untaps.Count == 1)
        {
            costs.Add(new UntapSourceCost());
            remaining = UntapInCost().Replace(remaining, " ");
        }
        // "Exert ~" (CR 701.43): the source won't untap during your next untap step (ExertSourceCost).
        if (ExertSelfInCost().Matches(remaining) is { Count: 1 } exerts && IsSourceSacrificeSubject(source, exerts[0].Groups["who"].Value.Trim()))
        {
            costs.Add(new ExertSourceCost());
            remaining = ExertSelfInCost().Replace(remaining, " ");
        }

        var colorLives = CommanderColorLifeInCost().Matches(remaining);
        if (colorLives.Count > 1) return null;
        if (colorLives.Count == 1)
        {
            costs.Add(new CommanderColorLifeCost());
            remaining = CommanderColorLifeInCost().Replace(remaining, " ");
        }

        var lives = PayLifeInCost().Matches(remaining);
        if (lives.Count > 1) return null;
        var life = PayLifeInCost().Match(remaining);

        if (life.Success)
        {
            if (!int.TryParse(life.Groups["count"].Value, out var paid) || paid <= 0)
                return null;

            costs.Add(new LifeCost(paid));
            remaining = PayLifeInCost().Replace(remaining, " ");
        }

        var sacrifices = SacrificeInCost().Matches(remaining);
        if (sacrifices.Count > 1) return null;
        if (sacrifices.Count == 1)
        {
            var subject = sacrifices[0].Groups["subject"].Value.Trim();
            // The source itself, or one permanent the player selects while activating (CR 602.2b, 118.3).
            ICost? sacrifice = IsSourceSacrificeSubject(source, subject) ? new SacrificeCost(1) : subject switch
            {
                "a creature" => new SacrificeCreatureActivationCost(),
                "another creature" => new SacrificeCreatureActivationCost(AnotherCreature: true),
                "a land" => new SacrificeLandActivationCost(),
                "an artifact" => new SacrificeArtifactActivationCost(),
                // "Sacrifice a Goblin" / "Sacrifice a Treasure": one permanent of that subtype the player selects.
                _ => SacrificedSubtype(subject) is { } subtype ? new SacrificeSubtypeActivationCost(subtype) : SacrificeSubjectCost(subject),
            };
            if (sacrifice is null) return null;

            costs.Add(sacrifice);
            remaining = SacrificeInCost().Replace(remaining, " ");
        }

        // "Discard ~" (a hand ability, CR 602.1) and "Exile ~ from your graveyard" (a graveyard ability): the card pays itself.
        if (DiscardSelfInCost().Match(remaining) is { Success: true } discardSelf && IsSourceSacrificeSubject(source, discardSelf.Groups["who"].Value.Trim()))
        {
            costs.Add(new DiscardSelfCost());
            remaining = DiscardSelfInCost().Replace(remaining, " ");
        }
        else if (ExileSelfFromGraveyardInCost().Match(remaining) is { Success: true } exileSelf
                 && IsSourceSacrificeSubject(source, exileSelf.Groups["who"].Value.Trim()))
        {
            costs.Add(new ExileSelfFromGraveyardCost());
            remaining = ExileSelfFromGraveyardInCost().Replace(remaining, " ");
        }

        // "Tap an untapped creature you control" / "Exile two cards from your graveyard": selected cards pay (SelectedCardsCost).
        if (SelectedTapInCost().Match(remaining) is { Success: true } tapped
            && (tapped.Groups["n"].Value == "another" ? 1 : CountWord(tapped.Groups["n"].Value)) is { } tapCount
            && SelectedPermanentFilter(tapped.Groups["kind"].Value) is { } tapFilter)
        {
            // With {T} in the same cost the source is tapped by that symbol and cannot also be one of the selected creatures
            // (CR 601.2h, 602.2b: Skirsdag High Priest's "{T}, Tap two untapped creatures you control").
            costs.Add(new SelectedCardsCost(true, tapFilter, tapCount)
            {
                Another = tapped.Groups["n"].Value == "another" || Regex.IsMatch(text, @"\{(?:T|tap)\}", RegexOptions.IgnoreCase),
            });
            remaining = SelectedTapInCost().Replace(remaining, " ");
        }
        else if (SelectedGraveyardExileInCost().Match(remaining) is { Success: true } exiled && CountWord(exiled.Groups["n"].Value) is { } exileCount
                 && SelectedFilter(exiled.Groups["kind"].Value) is { } exileFilter)
        {
            costs.Add(new SelectedCardsCost(false, exileFilter, exileCount));
            remaining = SelectedGraveyardExileInCost().Replace(remaining, " ");
        }

        // "Remove a +1/+1 counter from ~": paid from the source (RemovePlusOneCounterCost).
        // A following combined cost ("... from ~ and sacrifice it") leaves a trailing " and" on the who-group.
        static string CostWho(string who) => who.Trim().EndsWith(" and", StringComparison.Ordinal) ? who.Trim()[..^4].Trim() : who.Trim();
        if (RemoveOwnCounterInCost().Match(remaining) is { Success: true } removal && IsSourceSacrificeSubject(source, CostWho(removal.Groups["who"].Value)))
        {
            costs.Add(new RemovePlusOneCounterCost());
            remaining = RemoveOwnCounterInCost().Replace(remaining, " ");
        }
        // "Remove two charge counters from ~": that many counters of that kind from the source (RemoveCountersCost).
        else if (RemoveOwnCountersInCost().Match(remaining) is { Success: true } counters
                 && IsSourceSacrificeSubject(source, CostWho(counters.Groups["who"].Value))
                 && CountWord(counters.Groups["n"].Value) is { } removed)
        {
            costs.Add(new RemoveCountersCost(counters.Groups["kind"].Value, removed));
            remaining = RemoveOwnCountersInCost().Replace(remaining, " ");
        }

        // "Unattach Sunforger": the Equipment must be attached; paying detaches it.
        if (UnattachInCost().Match(remaining) is { Success: true } unattach
            && IsSourceSacrificeSubject(source, CostWho(unattach.Groups["who"].Value)))
        {
            costs.Add(new UnattachSourceCost());
            remaining = UnattachInCost().Replace(remaining, " ");
        }

        // "Put a -0/-1 counter on Wall of Roots": that counter goes on the source as the cost.
        if (PutSelfCounterInCost().Match(remaining) is { Success: true } putCounter
            && IsSourceSacrificeSubject(source, CostWho(putCounter.Groups["who"].Value)))
        {
            costs.Add(new PutSelfCounterCost(putCounter.Groups["stats"].Value));
            remaining = PutSelfCounterInCost().Replace(remaining, " ");
        }

        // "Discard a card at random": the engine picks the card as the cost is paid (RandomDiscardCost).
        if (remaining.Contains("Discard a card at random", StringComparison.Ordinal))
        {
            costs.Add(new RandomDiscardCost());
            remaining = remaining.Replace("Discard a card at random", " ", StringComparison.Ordinal);
        }
        // "Discard your hand": the whole hand, with no card selection (Slate of Ancestry).
        if (DiscardHandInCost().Matches(remaining) is { Count: > 0 } discardHandMatches)
        {
            if (discardHandMatches.Count > 1 || costs.Any(cost => cost is DiscardCost or DiscardSelfCost or RandomDiscardCost or SelectedCardsCost))
                return null;
            costs.Add(new DiscardHandCost());
            remaining = DiscardHandInCost().Replace(remaining, " ");
        }
        // "Discard a card" is one card the player selects from their hand; larger counts stay unread.
        if (DiscardOneInCost().Matches(remaining) is { Count: > 0 } discards)
        {
            // Self-paid costs (sacrificing or draining the source) select nothing, so the one chosen card stays the discard.
            if (discards.Count > 1 || costs.Any(cost => cost is not (MagicManaCost or ResourceCost or TapCost or LifeCost or SacrificeCost
                    or RemovePlusOneCounterCost or RemoveCountersCost or EnergyCost or CommanderColorLifeCost)))
                return null;
            costs.Add(new DiscardCost(1));
            remaining = DiscardOneInCost().Replace(remaining, " ");
        }

        // "Mill a card": the top cards of the payer's library go to their graveyard as the cost (MillCost).
        var millMatches = MillInCost().Matches(remaining);
        if (millMatches.Count == 0) millMatches = PutTopInCost().Matches(remaining);
        if (millMatches.Count > 0)
        {
            if (millMatches.Count > 1) return null;
            var millCount = millMatches[0].Groups["n"].Value.Length == 0 ? 1
                : CountWord(millMatches[0].Groups["n"].Value)
                ?? (int.TryParse(millMatches[0].Groups["n"].Value, NumberStyles.None, CultureInfo.InvariantCulture, out var parsed) ? parsed : null);
            if (millCount is not > 0) return null;
            costs.Add(new MillCost(millCount.Value));
            remaining = MillInCost().Replace(remaining, " ");
            remaining = PutTopInCost().Replace(remaining, " ");
        }

        // "Pay {E}{E}" / "Pay six {E}": energy counters (CR 107.14), paid by the activating player (EnergyCost).
        if (PayEnergyInCost().Match(remaining) is { Success: true } energy && Energy.Count(energy.Groups["e"].Value) is { } paidEnergy)
        {
            costs.Add(new EnergyCost(paidEnergy));
            remaining = PayEnergyInCost().Replace(remaining, " ");
        }

        // A recognized prefix must not waive an unread cost elsewhere in the same block.
        if (remaining.Any(c => !char.IsWhiteSpace(c) && c != ',')) return null;

        if (costs.Count == 0)
            return null;

        // "Whenever you cast a spell..." and "Enchant land" are not costs. Refusing them here is what
        // keeps a trigger from being read as an activation cost.
        foreach (var word in new[] { "Whenever", "At the beginning", "Enchant ", " protection", "Whenever" })
        {
            if (text.Contains(word, StringComparison.OrdinalIgnoreCase))
                return null;
        }

        return costs;
    }

    /// <summary>The "{1}" or "{2}{U}" in front of a cost block.</summary>
    [GeneratedRegex(@"^\s*(?<amount>(?:\{(?:[0-9]+|[WUBRGC]|snow|S|[WUBRG]/?[WUBRG]|2/?[WUBRG])\})+)\s*(?:,|$)", RegexOptions.IgnoreCase)]
    private static partial Regex ManaBeforeCostBlock();

    [GeneratedRegex(@"\{(?:T|tap)\}", RegexOptions.IgnoreCase)]
    private static partial Regex TapInCost();

    [GeneratedRegex(@"\{(?:Q|untap)\}", RegexOptions.CultureInvariant)]
    private static partial Regex UntapInCost();

    /// <summary>"Pay 1 life" inside a cost block.</summary>
    [GeneratedRegex(@"Pay (?<count>\d+) life", RegexOptions.IgnoreCase)]
    private static partial Regex PayLifeInCost();

    /// <summary>"Pay life equal to the number of colors in your commanders' color identity" (War Room).</summary>
    [GeneratedRegex(@"Pay life equal to the number of colors in your commanders' color identity", RegexOptions.IgnoreCase)]
    private static partial Regex CommanderColorLifeInCost();

    private static bool IsSourceSacrificeSubject(XmageCard source, string subject)
    {
        if (string.Equals(subject, source.Name, StringComparison.OrdinalIgnoreCase) || subject == "this card") return true;
        // "Remove three quest counters from ~ and sacrifice it": in an activation cost "it" is the source itself.
        if (string.Equals(subject, "it", StringComparison.OrdinalIgnoreCase)) return true;
        // A legendary card names itself by the part before the comma ("Sacrifice Tatsumasa").
        if (source.Name.Contains(',') && string.Equals(subject, source.Name[..source.Name.IndexOf(',')], StringComparison.OrdinalIgnoreCase)) return true;
        var type = subject.ToLowerInvariant() switch
        {
            "this artifact" => MagicCardTypes.Artifact,
            "this creature" => MagicCardTypes.Creature,
            "this enchantment" => MagicCardTypes.Enchantment,
            "this land" => MagicCardTypes.Land,
            _ => null,
        };
        return type is not null && source.Types.Contains(type, StringComparer.OrdinalIgnoreCase);
    }

    [GeneratedRegex(@"\bDiscard a card\b(?! at random)", RegexOptions.CultureInvariant)]
    private static partial Regex DiscardOneInCost();

    [GeneratedRegex(@"\bDiscard your hand\s*(?=,|$)", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex DiscardHandInCost();

    // "Mill a card" / "Mill two cards" inside a cost block (Deranged Assistant, Millikin).
    [GeneratedRegex(@"\bMill (?<n>a|an|one|two|three|four|five|six|seven|eight|nine|ten|\d+) cards?\s*(?=,|$)", RegexOptions.CultureInvariant)]
    private static partial Regex MillInCost();

    // The pre-milling wording of the same cost: "Put the top card of your library into your graveyard" (Millikin).
    [GeneratedRegex(@"\bPut the top (?:(?<n>a|an|one|two|three|four|five|six|seven|eight|nine|ten|\d+) )?cards? of your library into your graveyard\s*(?=,|$)", RegexOptions.CultureInvariant)]
    private static partial Regex PutTopInCost();

    [GeneratedRegex(@"\bPay (?<e>(?:\{E\})+|(?:one|two|three|four|five|six|seven|eight|nine|ten) \{E\})\s*(?=,|$)", RegexOptions.CultureInvariant)]
    private static partial Regex PayEnergyInCost();

    [GeneratedRegex(@"\bRemove a \+1/\+1 counter from (?<who>[A-Za-z',\- ]+?)\s*(?=,|$)", RegexOptions.CultureInvariant)]
    private static partial Regex RemoveOwnCounterInCost();

    [GeneratedRegex(@"\bDiscard (?<who>(?!a |an |two |three |X |your |that )[A-Za-z',\- ]+?)\s*(?=,|$)", RegexOptions.CultureInvariant)]
    private static partial Regex DiscardSelfInCost();

    [GeneratedRegex(@"\bExile (?<who>[A-Za-z',\- ]+?) from your graveyard\s*(?=,|$)", RegexOptions.CultureInvariant)]
    private static partial Regex ExileSelfFromGraveyardInCost();

    [GeneratedRegex(@"\bRemove (?<n>a|an|one|two|three|four|five|six|seven|eight|nine|ten) (?<kind>[a-z]+|\+1/\+1|-1/-1) counters? from (?<who>[A-Za-z',\- ]+?)\s*(?=,|$)", RegexOptions.CultureInvariant)]
    private static partial Regex RemoveOwnCountersInCost();

    [GeneratedRegex(@"\bUnattach (?<who>[A-Za-z',\- ]+?)\s*(?=,|$)", RegexOptions.CultureInvariant)]
    private static partial Regex UnattachInCost();

    [GeneratedRegex(@"\bPut a (?<stats>[+-]\d+/[+-]\d+) counter on (?<who>[A-Za-z',\- ]+?)\s*(?=,|$)", RegexOptions.CultureInvariant)]
    private static partial Regex PutSelfCounterInCost();

    private static int? CountWord(string word) => word switch
    {
        "a" or "an" or "one" => 1, "two" => 2, "three" => 3, "four" => 4, "five" => 5, "six" => 6, "seven" => 7, "eight" => 8,
        "nine" => 9, "ten" => 10, _ => null,
    };

    private static readonly HashSet<string> ArtifactSubtypes = new(StringComparer.Ordinal)
    {
        "Treasure", "Clue", "Food", "Equipment", "Forest", "Island", "Swamp", "Mountain", "Plains",
    };

    [GeneratedRegex(@"\bDiscard (?<n>a|an|one|two|three) (?<kind>[a-z]+ )?cards?\s*(?=,|$)", RegexOptions.CultureInvariant)]
    private static partial Regex SelectedDiscardInCost();

    [GeneratedRegex(@"\bReturn (?<n>a|an|one|two) (?<kind>[A-Za-z ]+?)s? you control to (?:its|their) owner's hands?\s*(?=,|$)", RegexOptions.CultureInvariant)]
    private static partial Regex SelectedReturnInCost();

    [GeneratedRegex(@"\bSacrifice (?<n>a|an|another|two|three|four|five) (?<other>other )?(?<kind>[A-Za-z ]+?(?:s and/or [A-Za-z]+?)?)s?\s*(?=,|$)", RegexOptions.CultureInvariant)]
    private static partial Regex SelectedSacrificeInCost();

    [GeneratedRegex(@"(?:\A|(?<=,)\s*)Exile (?<who>[A-Za-z',\- ]+?)\s*(?=,|$)(?<! from your graveyard)(?<! from your hand)", RegexOptions.CultureInvariant)]
    private static partial Regex ExileSelfInCost();

    [GeneratedRegex(@"(?:\A|(?<=,)\s*)Exert (?<who>[A-Za-z',\- ]+?)\s*(?=,|$)", RegexOptions.CultureInvariant)]
    private static partial Regex ExertSelfInCost();

    // "creature or artifact", "artifact or creature", "land", "Island": each alternative a known filter.
    private static string? AlternativeFilter(string kind)
    {
        var parts = kind.Trim().Split(" or ", StringSplitOptions.TrimEntries)
            .Select(part => part.StartsWith("a ", StringComparison.Ordinal) ? part[2..] : part.StartsWith("an ", StringComparison.Ordinal) ? part[3..] : part).ToArray();
        var read = parts.Select(part => SelectedFilter(part) ?? (part is "permanent" or "nonland permanent" ? part.Replace("nonland permanent", "nonland") : null)).ToArray();
        return read.All(part => part is not null) ? string.Join(" or ", read) : null;
    }

    [GeneratedRegex(@"\bTap (?<n>an|a|one|two|three|four|five|six|seven|eight|nine|ten|another) untapped (?<kind>[A-Za-z /]+?) you control\s*(?=,|$)", RegexOptions.CultureInvariant)]
    private static partial Regex SelectedTapInCost();

    [GeneratedRegex(@"\bExile (?<n>a|an|one|two|three|four|five) (?<kind>[A-Za-z ]*?)cards? from your graveyard\s*(?=,|$)", RegexOptions.CultureInvariant)]
    private static partial Regex SelectedGraveyardExileInCost();

    [GeneratedRegex(@"\A(?:(?<discard>Discard (?<n>a|an|one|two|three) (?<kind>[a-z]+ )?cards?)|(?<return>Return (?<n>a|an|one|two|another) (?<untapped>untapped )?(?<kind>[A-Za-z ]+?)s? you control to (?:its|their) owner's hands?)|(?<sacrifice>Sacrifice (?<n>a|an|another|two|three|four|five) (?<kind>[A-Za-z ]+?)s?)|(?<tap>Tap (?<n>an|a|one|two|three) untapped (?<kind>[A-Za-z ]+?)s? you control))\.?\z", RegexOptions.CultureInvariant)]
    private static partial Regex UnlessCardCost();

    [GeneratedRegex(@"\ASearch your library for [^.$]+?(?:\. (?:Then |If you do, )shuffle(?: your library)?)?\.?(?:\s*\([^)]*\))?\s*\z", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex SearchIsWholeBody();

    [GeneratedRegex(@"\Ayou may ", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex MayPrefix();

    [GeneratedRegex(@"\A(?:When|Whenever) (?<who>.+?) enters(?: the battlefield)?(?: under your control)?,?\s*\z", RegexOptions.CultureInvariant)]
    private static partial Regex OwnEntryHead();

    private static bool IsOwnEntryHead(string sentence, string body, string name)
    {
        if (!sentence.EndsWith(body, StringComparison.Ordinal)) return false;
        if (OwnEntryHead().Match(AbilityWords.Strip(sentence[..^body.Length].Trim())) is not { Success: true } head) return false;
        var who = head.Groups["who"].Value;
        return who == name || who == "~" || name.Contains(',') && who == name[..name.IndexOf(',')]
            || who is "this creature" or "this artifact" or "this enchantment" or "this land" or "this permanent" or "this Equipment" or "this Aura" or "this Vehicle" or "this planeswalker";
    }

    [GeneratedRegex(@"\bunless [^.$]*?\bpays\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex UnreadPrice();

    /// <summary>One non-mana cost paid with chosen cards, as the "unless you ..." of a sacrifice drawback.</summary>
    internal static SelectedCardsCost? ReadUnlessCardCost(string text)
    {
        if (UnlessCardCost().Match(text.Trim()) is not { Success: true } match) return null;
        var word = match.Groups["n"].Value;
        if ((word is "a" or "an" or "another" ? 1 : CountWord(word)) is not { } count) return null;
        var another = word == "another";
        if (match.Groups["discard"].Success)
            return (match.Groups["kind"].Success ? SelectedFilter(match.Groups["kind"].Value.Trim()) : "card") is { } discardFilter
                ? new SelectedCardsCost(false, discardFilter, count) { Mode = SelectedCardsMode.Discard } : null;
        if (AlternativeFilter(match.Groups["kind"].Value) is not { } filter) return null;
        if (match.Groups["return"].Success)
            return new SelectedCardsCost(false, filter, count) { Mode = SelectedCardsMode.Return, Another = another, Untapped = match.Groups["untapped"].Success };
        if (match.Groups["sacrifice"].Success)
            return new SelectedCardsCost(false, filter, count) { Mode = SelectedCardsMode.Sacrifice, Another = another };
        return another ? null : new SelectedCardsCost(true, filter, count);
    }

    /// <summary>
    /// The filter of a battlefield selection ("Tap two untapped Elves you control"): a fixed kind, or any subject PermanentSubject
    /// reads, singular or plural ("legendary creature", "white creatures", "artifacts and/or creatures").
    /// </summary>
    private static string? SelectedPermanentFilter(string kind)
    {
        kind = kind.Trim();
        if (kind.EndsWith('s') && SelectedFilter(kind) is { } fixedKind) return fixedKind;
        if (!kind.EndsWith('s') && SelectedFilter(kind) is { } single) return single;
        var words = kind.Split(' ');
        foreach (var last in new[] { words[^1], words[^1].EndsWith("ves", StringComparison.Ordinal) ? words[^1][..^3] + "f" : words[^1],
                     words[^1].EndsWith('s') ? words[^1][..^1] : words[^1], words[^1].EndsWith("es", StringComparison.Ordinal) ? words[^1][..^2] : words[^1] }.Distinct())
        {
            var subject = string.Join(' ', words[..^1].Append(last)).Replace("s and/or ", " or ", StringComparison.Ordinal);
            if (PermanentSubject.Read(subject) is not null) return SelectedCardsCost.SubjectPrefix + subject;
        }
        return null;
    }

    private static string? SelectedFilter(string kind)
    {
        kind = kind.Trim();
        if (kind.Length == 0) return "card";
        if (kind.EndsWith('s') && kind is not ("Mountains" or "Plains")) kind = kind[..^1];
        return kind switch
        {
            "creature" or "artifact" or "land" or "enchantment" or "instant or sorcery" => kind,
            _ when char.IsUpper(kind[0]) && (ArtifactSubtypes.Contains(kind) || CreatureTypes.Canonical.ContainsKey(CreatureTypes.Normalize(kind))) => kind,
            _ => null,
        };
    }

    /// <summary>"Sacrifice a token" / "Sacrifice another nontoken creature" / "Sacrifice a creature with defender": one permanent of a
    /// subject PermanentSubject reads, selected while activating.</summary>
    private static SelectedCardsCost? SacrificeSubjectCost(string subject)
    {
        var parts = subject.Split(' ', 2);
        if (parts is not [("a" or "an" or "another") and var article, var kind] || SelectedPermanentFilter(kind) is not { } filter) return null;
        return new SelectedCardsCost(false, filter, 1) { Mode = SelectedCardsMode.Sacrifice, Another = article == "another" };
    }

    private static string? SacrificedSubtype(string subject)
    {
        var parts = subject.Split(' ', 2);
        if (parts is not [("a" or "an"), var subtype] || subtype.Length == 0 || !char.IsUpper(subtype[0])) return null;
        return ArtifactSubtypes.Contains(subtype) || CreatureTypes.Canonical.ContainsKey(CreatureTypes.Normalize(subtype)) ? subtype : null;
    }

    /// <summary>Capture the exact sacrifice subject; unsupported selection costs must not pay the source.</summary>
    [GeneratedRegex(@"Sacrifice\s+(?<subject>[A-Za-z'\- ]+)", RegexOptions.IgnoreCase)]
    private static partial Regex SacrificeInCost();

    /// <summary>"{T}: Untap ... . Prevent ... this turn." — a land that is not a mana source.</summary>
    private static bool TryReadLandUtilityAbility(
        XmageCard card,
        string text,
        [NotNullWhen(true)] out ICardAbility? ability)
    {
        ability = null;

        // Elixir of Immortality is an artifact, not a land, and prints "{2}, {T}: You gain 5 life.
        // Shuffle ... and your graveyard into ... library." The land guard below would refuse it, so
        // it is read first.
        if (TryReadGraveyardShuffleAbility(card, text, out ability))
            return true;

        if (!LandUtilityAbility().IsMatch(text))
            return false;

        if (MazeCombatPreventionAbility().IsMatch(text))
        {
            ability = new ActivatedAbility(
                $"{card.Id}:land_ability", "Land ability", new ICost[] { new TapCost() },
                new ITargetSpec[] { new TargetSpec("target attacking creature", (state, id) =>
                    state.Cards.TryGet(id) is { IsAttacking: true } && MagicTargets.Creature.IsLegalTarget(state, id)) },
                new IEffect[] { new CompositeEffect(new UntapTargetEffect(), new PreventCombatDamageToAndByTargetEffect()) }, text);
            return true;
        }

        // Spires of Orazca. Every other utility line belongs to the general activation readers: a reader of loose beginnings
        // ("Untap target attacking creature ...") dropped the rest of the sentence and let the ability target anything.
        if (UntapAndRemoveAttackerAbility().IsMatch(text))
        {
            ability = new ActivatedAbility(
                $"{card.Id}:land_ability", "Land ability", [new TapCost()],
                [new TargetSpec("target attacking creature an opponent controls", (state, chooser, id) =>
                    state.Cards.TryGet(id) is { IsAttacking: true } attacker && attacker.Controller != chooser
                    && MagicTargets.Creature.IsLegalTarget(state, id))],
                [new UntapTargetEffect(), new RemoveTargetFromCombatEffect()], text);
            return true;
        }

        return false;
    }

    /// <summary>
    /// "{N}, {T}: You gain N life. Shuffle &lt;this&gt; and your graveyard into your library."
    /// </summary>
    /// <remarks>
    /// <para>
    /// Elixir of Immortality is in 21 of the 82 real Commander decks. Read with string operations
    /// rather than one generated pattern because the sentence carries a cost, a number and a zone
    /// list, and each of those is a separate question - a single pattern over all of it would have
    /// three capture groups and a failure that says nothing about which part went wrong.
    /// </para>
    /// <para>
    /// The cost is two mana AND a tap, not two mana with a tap as an alternative. The comma is what
    /// says so, and a version that charged the tap instead of the mana would make the card free.
    /// </para>
    /// </remarks>
    private static bool TryReadGraveyardShuffleAbility(
        XmageCard card,
        string text,
        [NotNullWhen(true)] out ICardAbility? ability)
    {
        ability = null;

        var shuffled = text.IndexOf("Shuffle ", StringComparison.OrdinalIgnoreCase);

        if (shuffled < 0
            || !text.Contains("your graveyard into", StringComparison.OrdinalIgnoreCase))
            return false;

        var head = text[..shuffled].Trim();
        var colon = head.IndexOf(':');

        if (colon < 0)
            return false;

        // The gain sentence sits between the cost and the shuffle - the colon is the boundary on
        // both sides. Reading it from the whole text instead would start at the cost's colon and
        // never see "You gain" at all, which is what this did the first time.
        var gainEnd = shuffled;
        var gain = text[(colon + 1)..gainEnd].Trim();

        if (!gain.StartsWith("You gain", StringComparison.OrdinalIgnoreCase))
            return false;

        var rest = gain["You gain".Length..].Trim();
        var number = new string(rest.TakeWhile(char.IsLetterOrDigit).ToArray());

        if (SpellInterpreter.Number(number) == 0)
            return false;

        var costs = new List<ICost>();
        var taps = false;

        foreach (var part in head[..colon].Split(',', StringSplitOptions.RemoveEmptyEntries))
        {
            var piece = part.Trim();

            if (piece.Contains("{T", StringComparison.OrdinalIgnoreCase)
                || piece.Contains("{tap", StringComparison.OrdinalIgnoreCase))
            {
                taps = true;
                continue;
            }

            var mana = XmageCardText.ManaValueOf(piece);

            if (mana > 0)
                costs.Add(new ResourceCost("mana", mana));
        }

        // No tap means it is not the "{N}, {T}:" shape, and an ability whose cost cannot be read is
        // refused rather than activated for free.
        if (!taps || costs.Count == 0)
            return false;

        costs.Add(new TapCost());

        ability = new ActivatedAbility(
            $"{card.Id}:activate",
            "Activate",
            costs.ToArray(),
            Array.Empty<ITargetSpec>(),
            new IEffect[] { new GainLifeAndShuffleGraveyardEffect(SpellInterpreter.Number(number)) },
            text);

        return true;
    }

    /// <summary>
    /// Reads a mana ability, whoever printed it.
    /// </summary>
    /// <remarks>
    /// The same three sentences cover a land and a creature that taps for mana, and the card is not
    /// what tells them apart - the text is. "Llanowar Elves" and "Tropical Island" both say
    /// "{T}: Add {G}." in the same shape, and reading only the land case would leave every mana
    /// creature in the game inert.
    /// </remarks>
    [GeneratedRegex(@"\A(?<head>[^$]+?\.)\s+Spend this mana only (?<only>[^.]+)\.(?<tail> Activate (?:this ability )?only [^$]+)?\z", RegexOptions.CultureInvariant)]
    private static partial Regex SpendOnly();

    [GeneratedRegex(@"\A\{T\}: Add one mana of any color\. Spend this mana only to cast a creature spell of the chosen type(?<uncounterable>, and that spell can't be countered)?\.\z", RegexOptions.CultureInvariant)]
    private static partial Regex ChosenTypeMana();

    [GeneratedRegex(@"\A\{T\}, Pay (?<life>\d+) life: Add \{C\}\. If that mana is spent on an instant or sorcery spell, that spell can't be countered\.\z", RegexOptions.CultureInvariant)]
    private static partial Regex BoseijuMana();

    [GeneratedRegex(@"\A\{T\}, Pay (?<life>\d+) life: Add \{C\}\. If that mana is spent on a creature spell, it gains haste\.\z", RegexOptions.CultureInvariant)]
    private static partial Regex HallMana();

    [GeneratedRegex(@"\A\{(?:T|tap)\}, Pay (?<life>\d+) life: (?<body>Add [^.]+)\.?\z", RegexOptions.CultureInvariant | RegexOptions.IgnoreCase)]
    private static partial Regex PayLifeMana();

    [GeneratedRegex(@"\A\{(?:T|tap)\}, (?:Mill (?<n>a|an|one|two|three|four|five|six|seven|eight|nine|ten) cards?|Put the top (?:(?<m>a|an|one|two|three|four|five|six|seven|eight|nine|ten) )?cards? of your library into your graveyard): (?<body>Add [^.]+)\.?\z", RegexOptions.CultureInvariant | RegexOptions.IgnoreCase)]
    private static partial Regex MillMana();

    [GeneratedRegex(@"\A(?<cost>[^:]+): Add an amount of \{(?<color>[WUBRG])\} equal to the sacrificed (?:creature|artifact|permanent)'s (?<stat>power|toughness|mana value|converted mana cost)\.(?: Spend this mana only (?<only>[^.]+)\.)?\z", RegexOptions.CultureInvariant)]
    private static partial Regex SacrificeMana();

    [GeneratedRegex(@"\A\{T\}: Add one mana of any color\. Spend this mana only to cast a creature spell of the chosen type or activate an ability of a (?:creature or creature card|creature source) of the chosen type\.\z", RegexOptions.CultureInvariant)]
    private static partial Regex ChosenTypeManaAbilities();

    private static bool TryReadManaAbility(XmageCard card, string text, [NotNullWhen(true)] out ICardAbility? ability)
    {
        ability = null;

        if (text.Length == 0)
            return false;

        if (M2ScaledMana.TryReadMana(card, text, cost => ReadCostBlock(cost, card)) is { } m2ScaledMana)
        {
            ability = m2ScaledMana;
            return true;
        }

        if (DiscardManaAbility.Read(card, text) is { } discardMana)
        {
            ability = discardMana;
            return true;
        }

        if (CounterMana.Read(card, text, costText => ReadCostBlock(costText, card)) is { } counterMana)
        {
            ability = counterMana;
            return true;
        }

        if (SacrificeSubtypeMana.Read(card, text, costText => ReadCostBlock(costText, card)) is { } subtypeMana)
        {
            ability = subtypeMana;
            return true;
        }

        // "{T}: Add {B} or {R}. Activate only if this land entered this turn or if you control a basic land.": a state condition on
        // the mana ability (ActivateOnlyIfCondition), checked as it is activated.
        if (ActivateOnlyIfCondition.Split(text.Trim(), card.Name) is { } onlyIf
            && TryReadManaAbility(card, onlyIf.Body.Trim(), out var conditionedHead) && conditionedHead is ActivatedAbility { IsManaAbility: true } conditioned)
        {
            ability = new ActivatedAbility(conditioned.Id, conditioned.Name, conditioned.Costs, conditioned.Targets, conditioned.Effects, text,
                conditioned.CanActivateOnSelf, [.. conditioned.Activation, onlyIf.Condition], isManaAbility: true);
            return true;
        }

        // "{T}: Add {C}{C}. Spend this mana only to cast creature spells." (CR 106.6): the mana ability, its mana restricted.
        if (SpendOnly().Match(text.Trim()) is { Success: true } only && ManaRestriction.IsKnown(only.Groups["only"].Value)
            && TryReadManaAbility(card, only.Groups["head"].Value + only.Groups["tail"].Value, out var onlyHead) && onlyHead is ActivatedAbility { IsManaAbility: true } restrictedHead
            && restrictedHead.Effects.All(effect => effect is not RestrictedManaEffect))
        {
            ability = new ActivatedAbility(restrictedHead.Id, restrictedHead.Name, restrictedHead.Costs, restrictedHead.Targets,
                [new RestrictedManaEffect(only.Groups["only"].Value, restrictedHead.Effects)], text, restrictedHead.CanActivateOnSelf,
                restrictedHead.Activation, isManaAbility: true);
            return true;
        }

        // "{T}: Add one mana of any color. Spend this mana only to cast a creature spell of the chosen type."
        // (Unclaimed Territory; Secluded Courtyard adds abilities of the chosen type): the restriction is
        // built from the type chosen as this permanent entered (AddChosenTypeManaEffect).
        if (AsEntersCreatureTypeChoice.Of(card.Name, card.Types, card.OracleText)
            && (ChosenTypeManaAbilities().IsMatch(text.Trim()) || ChosenTypeMana().IsMatch(text.Trim())))
        {
            var uncounterable = ChosenTypeMana().Match(text.Trim()) is { Success: true } chosenType
                && chosenType.Groups["uncounterable"].Success;
            ability = new ActivatedAbility($"{card.Id}:tap_chosen_type_mana", "Tap for mana",
                new ICost[] { new TapCost() }, Array.Empty<ITargetSpec>(),
                new IEffect[] { new AddChosenTypeManaEffect(ChosenTypeManaAbilities().IsMatch(text.Trim()), uncounterable) },
                text, isManaAbility: true);
            return true;
        }

        // "{T}, Pay 2 life: Add {C}. If that mana is spent on an instant or sorcery spell, that spell
        // can't be countered." (Boseiju, Who Shelters All) and the Hall of the Bandit Lord haste form:
        // the mana is unrestricted, the rider lands on the spell it pays for (SpendManaRider).
        if (BoseijuMana().Match(text.Trim()) is { Success: true } boseiju
            && int.TryParse(boseiju.Groups["life"].Value, out var boseijuLife))
        {
            ability = new ActivatedAbility($"{card.Id}:tap_boseiju_mana", "Tap for mana",
                [new TapCost(), new LifeCost(boseijuLife)], Array.Empty<ITargetSpec>(),
                [new RestrictedManaEffect(SpendManaRider.Boseiju, [new AddManaEffect(MagicColors.Colorless)])],
                text, isManaAbility: true);
            return true;
        }
        if (HallMana().Match(text.Trim()) is { Success: true } hall
            && int.TryParse(hall.Groups["life"].Value, out var hallLife))
        {
            ability = new ActivatedAbility($"{card.Id}:tap_hall_mana", "Tap for mana",
                [new TapCost(), new LifeCost(hallLife)], Array.Empty<ITargetSpec>(),
                [new RestrictedManaEffect(SpendManaRider.Hall, [new AddManaEffect(MagicColors.Colorless)])],
                text, isManaAbility: true);
            return true;
        }

        // "{T}, Pay 1 life: Add {G}." (CR 605.1a): the tap-for-mana head with a life payment in front of
        // it; the production itself is read by the ordinary branches below on the synthetic tap text, and
        // a "Spend this mana only ..." tail has already been peeled off by the SpendOnly recursion above.
        if (!card.Types.Contains(MagicCardTypes.Land, StringComparer.OrdinalIgnoreCase)
            && PayLifeMana().Match(text.Trim()) is { Success: true } payLife
            && int.TryParse(payLife.Groups["life"].Value, out var lifePaid) && lifePaid > 0
            && TryReadManaAbility(card, "{T}: " + payLife.Groups["body"].Value + ".", out var payHead)
            && payHead is ActivatedAbility { IsManaAbility: true } payHeadAbility)
        {
            ability = new ActivatedAbility(payHeadAbility.Id, payHeadAbility.Name,
                [new TapCost(), new LifeCost(lifePaid)], payHeadAbility.Targets, payHeadAbility.Effects,
                text, payHeadAbility.CanActivateOnSelf, payHeadAbility.Activation, isManaAbility: true);
            return true;
        }

        // "{T}, Mill a card: Add {C}." (Deranged Assistant; Millikin prints the pre-milling
        // wording "Put the top card of your library into your graveyard"): the mill is paid as
        // the cost, and the production itself is read by the ordinary branches below on the
        // synthetic tap text, like the pay-life form above.
        var millMana = MillMana().Match(text.Trim());
        var millWord = millMana.Success
            ? millMana.Groups["n"].Value.Length > 0 ? millMana.Groups["n"].Value : millMana.Groups["m"].Value
            : "";
        var millCount = millMana.Success ? millWord.Length == 0 ? 1 : CountWord(millWord) ?? 0 : 0;
        if (millMana.Success && millCount > 0
            && TryReadManaAbility(card, "{T}: " + millMana.Groups["body"].Value + ".", out var millHead)
            && millHead is ActivatedAbility { IsManaAbility: true } millHeadAbility)
        {
            ability = new ActivatedAbility(millHeadAbility.Id, millHeadAbility.Name,
                [new TapCost(), new MillCost(millCount)], millHeadAbility.Targets, millHeadAbility.Effects,
                text, millHeadAbility.CanActivateOnSelf, millHeadAbility.Activation, isManaAbility: true);
            return true;
        }

        // "{T}, Sacrifice an artifact: Add an amount of {B} equal to the sacrificed artifact's converted
        // mana cost." (Priest of Yawgmoth): the sacrifice is an ordinary selected activation cost, and
        // the amount is the captured value of the sacrificed permanent (SacrificedValue).
        if (SacrificeMana().Match(text.Trim()) is { Success: true } sacrificeMana
            && ReadCostBlock(sacrificeMana.Groups["cost"].Value, card) is { } sacrificeCosts
            && sacrificeCosts.Any(cost => cost is SacrificeCost or SacrificeCreatureActivationCost
                or SacrificeArtifactActivationCost or SacrificeLandActivationCost or SacrificeSubtypeActivationCost
                or SelectedCardsCost { Mode: SelectedCardsMode.Sacrifice })
            && ColourOf(sacrificeMana.Groups["color"].Value) is { } manaColor)
        {
            IEffect amount = new ScaledManaEffect(manaColor,
                new SacrificedAmount(SacrificedValue.Stat(sacrificeMana.Groups["stat"].Value)));
            if (sacrificeMana.Groups["only"].Success)
            {
                var spendOnly = sacrificeMana.Groups["only"].Value.Trim();
                if (!ManaRestriction.IsKnown(spendOnly)) return false;
                amount = new RestrictedManaEffect(spendOnly, [amount]);
            }
            ability = new ActivatedAbility($"{card.Id}:ability", "Tap for mana",
                sacrificeCosts, Array.Empty<ITargetSpec>(), [amount], text, isManaAbility: true);
            return true;
        }

        // "{T}: Add {G} for each creature you control." / "{2}, {tap}: Add {B} for each black creature
        // card in your graveyard." (CR 605.1a): counted mana, read with the costs before the colon by
        // the same scaled reader the generic activation path uses.
        if (text.IndexOf(':') is var colon && colon > 0 && text[..colon].Contains('{')
            && ReadCostBlock(text[..colon], card) is { } countedCosts
            && ScaledManaActivation.Read(card, text, text[(colon + 1)..].TrimStart(), countedCosts) is { } countedMana)
        {
            ability = countedMana;
            return true;
        }

        // "{1}: Add {W}. If this ability has been activated four or more times this turn, sacrifice ~ at the beginning
        // of the next end step." (Farrelite Priest): the mana ability plus the activation-count sacrifice rider.
        if (ManaWithCountSacrifice().Match(text.Trim()) is { Success: true } countSacrifice
            && countSacrifice.Groups["sac"].Value == card.Name
            && (countSacrifice.Groups["n"].Value switch
            {
                "one" => 1, "two" => 2, "three" => 3, "four" => 4, "five" => 5,
                "six" => 6, "seven" => 7, "eight" => 8, "nine" => 9, "ten" => 10,
                var digits => int.TryParse(digits, NumberStyles.None, CultureInfo.InvariantCulture, out var parsed) ? parsed : -1,
            }) is var countThreshold and > 0
            && ReadCostBlock(countSacrifice.Groups["cost"].Value, card) is { } countCosts
            && Regex.Matches(countSacrifice.Groups["colors"].Value, @"\{([WUBRGC])\}")
                .Select(symbol => ColourOf(symbol.Groups[1].Value)).ToArray() is { Length: > 0 } countColors
            && countColors.All(color => color is not null))
        {
            IEffect[] countEffects = [.. countColors.GroupBy(color => color!.Value)
                .Select(group => (IEffect)new AddManaEffect(group.Key, group.Count())),
                new ActivationCountSacrificeEffect(countThreshold)];
            ability = new ActivatedAbility($"{card.Id}:ability", "Add mana", countCosts, Array.Empty<ITargetSpec>(),
                countEffects, text, isManaAbility: true);
            return true;
        }

        // "{T}: Add {C}. You gain 1 life." / "..., Sacrifice ~: Add one mana of any color. Draw a card." (CR 605.1a): still a mana
        // ability; the following plain instructions run as part of it, right after the mana is added.
        if (ManaWithRider().Match(text.Trim()) is { Success: true } rider
            && TryReadManaAbility(card, rider.Groups["head"].Value, out var riderHead) && riderHead is ActivatedAbility { IsManaAbility: true } manaHead
            && ExactTriggerBody.Read(AsTriggerBody(rider.Groups["rest"].Value, card.Name), card.Name) is { Count: > 0 } riderEffects
            && riderEffects.All(effect => effect is DrawCardsEffect or ChangeLifeEffect or DamagePlayerEffect or MillSelfEffect))
        {
            ability = new ActivatedAbility(manaHead.Id, manaHead.Name, manaHead.Costs, manaHead.Targets, [.. manaHead.Effects, .. riderEffects],
                text, manaHead.CanActivateOnSelf, manaHead.Activation, isManaAbility: true);
            return true;
        }

        // "{T}: Add {W} or one mana of the chosen color." on a permanent that chooses a color as it enters.
        if (text.StartsWith("{T}: ", StringComparison.Ordinal)
            && AddChosenColorManaEffect.Read(card.Name, card.Types, card.OracleText, text[5..]) is { } chosenColor
            && ReadCostBlock("{T}", card) is { Count: 1 } tap)
        {
            ability = new ActivatedAbility($"{card.Id}:ability", chosenColor.Describe(), tap, Array.Empty<ITargetSpec>(),
                [chosenColor], text, isManaAbility: true);
            return true;
        }

        // "Activate this ability only if you control five or more lands" is printed as a second
        // sentence of the same field, so the condition and the ability arrive together. Taken off
        // first, and handed to every branch below: it is a limit on activating, and reading the
        // ability while dropping the limit would give a player a land that promises mana the sheet
        // says it cannot produce yet.
        var conditions = ReadActivationConditions(text);
        var text_ = conditions.Taken is null ? text : conditions.Taken;

        var simple = SimpleManaAbility().Match(text_);

        if (simple.Success)
        {
            var symbols = SimpleManaAbilitySymbols(simple.Groups["colors"].Value);

            if (symbols.Count == 0)
                return false;

            var colours = new List<MagicColors>();

            foreach (var symbol in symbols)
            {
                var colour = ColourOf(symbol);

                if (colour is null)
                    return false;

                colours.Add(colour.Value);
            }

            // One tap, several symbols: a fixed production of more than one symbol. "{T}: Add
            // {G}{W}" is not two abilities - tapping once produces both, and splitting it would let
            // a player tap the same card twice for four. Repeated colours are the same mana twice:
            // "{C}{C}" is two colorless mana, not a choice of colors (CR 107.4c).
            ability = colours.Count == 1
                ? TapForMana(card, colours[0], text, LeadingManaCost(text_), conditions.Conditions)
                : new ActivatedAbility(
                    $"{card.Id}:tap_mana",
                    "Tap for mana",
                    LeadingManaCost(text_).Append(new TapCost()).ToArray(),
                    Array.Empty<ITargetSpec>(),
                    new IEffect[] { new CompositeEffect(
                        colours
                            .GroupBy(c => c)
                            .Select(g => (IEffect)new AddManaEffect(g.Key, g.Count()))
                            .ToArray()) },
                    text,
                    activation: conditions.Conditions,
                    isManaAbility: true);
            return true;
        }

        // Tried after the fixed-production and two-colour patterns, not before: a dual land prints
        // "{T}: Add {U} or {B}." and has its own effect class, written for exactly that, so reaching
        // for the general choice first would quietly replace a card the engine had right.
        //
        // What this catches is the form neither of those can: a list of three or more joined by
        // commas and "or" - Crumbling Necropolis, in 9 decks. Read as a fixed production it would be
        // a land that makes three mana for one tap, which is a different land and a better one.
        var choice = ChoiceManaAbility().Match(text_);

        if (choice.Success)
        {
            var options = SimpleManaAbilitySymbols(choice.Groups["colors"].Value)
                .Select(s => ColourOf(s))
                .Where(c => c is not null)
                .Select(c => c!.Value)
                .ToList();

            if (options.Count < 2)
                return false;

            ability = new ActivatedAbility(
                $"{card.Id}:tap_mana_choice",
                "Tap for mana of a chosen colour",
                LeadingManaCost(text_).Append(new TapCost()).ToArray(),
                Array.Empty<ITargetSpec>(),
                new IEffect[] { new AddAnyManaEffect(options) },
                text,
                activation: conditions.Conditions,
                isManaAbility: true);
            return true;
        }

        var dual = TwoColorAbility().Match(text_);

        if (dual.Success)
        {
            var a = ColourOf(dual.Groups["a"].Value);
            var b = ColourOf(dual.Groups["b"].Value);

            if (a is null || b is null)
                return false;

            // A dual land is one ability that can produce either colour, not two abilities: a player
            // taps it once and chooses. Expressed as one effect with a choice so tapping it twice is
            // not the only way to get two mana out of it.
            ability = new ActivatedAbility(
                $"{card.Id}:tap_mana",
                "Tap for mana",
                new ICost[] { new TapCost() },
                Array.Empty<ITargetSpec>(),
                new IEffect[] { new AddManaOfEitherEffect(a.Value, b.Value) },
                text,
                isManaAbility: true);
            return true;
        }

        // Path of Ancestry: tap identity mana plus the spent-mana rider sentence in one field.
        var pathHeadText = PathRiderSplit().Match(text.Trim()) is { Success: true } pathRider
            ? pathRider.Groups["head"].Value
            : null;
        if (pathHeadText is not null && pathHeadText.StartsWith("T:", StringComparison.Ordinal))
            pathHeadText = "{T}:" + pathHeadText[2..];
        if (pathHeadText is not null && pathHeadText.StartsWith("tap:", StringComparison.Ordinal))
            pathHeadText = "{T}:" + pathHeadText[4..];
        if (pathHeadText is not null
            && TryReadManaAbility(card, pathHeadText, out var pathHead) && pathHead is ActivatedAbility { IsManaAbility: true } pathManaHead)
        {
            ability = new ActivatedAbility(pathManaHead.Id, pathManaHead.Name, pathManaHead.Costs, pathManaHead.Targets,
                pathManaHead.Effects, text, pathManaHead.CanActivateOnSelf, pathManaHead.Activation, isManaAbility: true);
            return true;
        }

        if (CommanderIdentityManaAbility().IsMatch(text_))
        {
            ability = new ActivatedAbility($"{card.Id}:tap_commander_mana", "Tap for commander identity mana",
                new ICost[] { new TapCost() }, Array.Empty<ITargetSpec>(), new IEffect[] { new AddCommanderIdentityManaEffect() },
                text, activation: conditions.Conditions, isManaAbility: true);
            return true;
        }

        if (OpalManaAbility().Match(text_.Trim()) is { Success: true } opalMana
            && int.TryParse(opalMana.Groups["cost"].Value, System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out var opalCost))
        {
            ability = new ActivatedAbility($"{card.Id}:tap_commander_mana_opal", "Tap for commander identity mana",
                new ICost[] { new MagicManaCost(new MagicMana.ManaCost(opalCost, [])), new TapCost() }, Array.Empty<ITargetSpec>(),
                new IEffect[] { new AddCommanderIdentityManaEffect() },
                text, activation: conditions.Conditions, isManaAbility: true);
            return true;
        }

        if (AnyColorAbility().IsMatch(text_))
        {
            ability = AnyColourMana(card, text, leadingCosts: LeadingManaCost(text_), activation: conditions.Conditions);
            return true;
        }

        // "{T}, Sacrifice this artifact: Add N mana of any one color." — Treasure mana, recorded as such.
        if (SacrificeAnyManaAbility().Match(text_.Trim()) is { Success: true } treasureManaMatch
            && treasureManaMatch.Groups["cost"].Value.Contains("Sacrifice this artifact", StringComparison.Ordinal)
            && ReadCostBlock(treasureManaMatch.Groups["cost"].Value, card) is { Count: > 0 } treasureCosts)
        {
            var amount = treasureManaMatch.Groups["n"].Value.ToLowerInvariant() switch { "two" => 2, "three" => 3, _ => 4 };
            ability = new ActivatedAbility($"{card.Id}:tap_mana_{amount}", "Sacrifice for mana",
                treasureCosts.ToArray(), Array.Empty<ITargetSpec>(),
                new IEffect[] { new TreasureManaEffect(amount) }, text, activation: conditions.Conditions, isManaAbility: true);
            return true;
        }

        if (ManyManaOneColorAbility().Match(text_.Trim()) is { Success: true } many)
        {
            var amount = many.Groups["n"].Value.ToLowerInvariant() switch { "two" => 2, "four" => 4, "five" => 5, _ => 6 };
            ability = new ActivatedAbility($"{card.Id}:tap_mana_{amount}", "Tap for mana of any colour",
                LeadingManaCost(text_).Append(new TapCost()).ToArray(), Array.Empty<ITargetSpec>(),
                new IEffect[] { new AddAnyManaEffect(amount) }, text, activation: conditions.Conditions, isManaAbility: true);
            return true;
        }

        // Match the complete field, not text_ with an activation condition removed.
        if (ThreeManaOneColorAbility().IsMatch(text.Trim()))
        {
            ability = new ActivatedAbility($"{card.Id}:tap_mana_three", "Tap for mana of any colour",
                new ICost[] { new TapCost() }, Array.Empty<ITargetSpec>(),
                new IEffect[] { new AddAnyManaEffect(3) }, text, isManaAbility: true);
            return true;
        }

        return false;
    }

    /// <summary>
    /// The symbols inside a mana ability's symbol list: "{G}{W}" gives ["G", "W"].
    /// </summary>
    private static IReadOnlyList<string> SimpleManaAbilitySymbols(string group) =>
        ManaSymbol().Matches(group)
            .Select(m => m.Groups["symbol"].Value)
            .ToList();


    /// <summary>
    /// A tap for mana of any colour, as many times as the text asks for.
    /// </summary>
    /// <param name="count">
    /// How many mana of any color the single tap produces, chosen separately.
    /// </param>
    private static ActivatedAbility AnyColourMana(
        XmageCard card,
        string text,
        int count = 1,
        IReadOnlyList<ICost>? leadingCosts = null,
        IReadOnlyList<ICondition>? activation = null) =>
        new(
            $"{card.Id}:tap_mana{(leadingCosts is { Count: > 0 } ? "_filter" : "")}",
            "Tap for mana of any colour",
            (leadingCosts ?? Array.Empty<ICost>()).Append(new TapCost()).ToArray(),
            Array.Empty<ITargetSpec>(),
            new IEffect[] { AnyManaEffect(count) },
            text,
            activation: activation,
            isManaAbility: true);

    /// <summary>
    /// <paramref name="count"/> separate "one mana of any colour" effects.
    /// </summary>
    /// <remarks>
    /// Keep separately chosen colors separate; this helper does not interpret {C} symbols.
    /// </remarks>
    private static IEffect AnyManaEffect(int count) => count == 1
        ? new AddAnyManaEffect()
        : new CompositeEffect(Enumerable.Repeat<IEffect>(new AddAnyManaEffect(), count).ToArray());

    private static ActivatedAbility TapForMana(
        XmageCard card,
        MagicColors colour,
        string text = "",
        IReadOnlyList<ICost>? leadingCosts = null,
        IReadOnlyList<ICondition>? activation = null) =>
        new(
            $"{card.Id}:tap_mana",
            "Tap for mana",
            (leadingCosts ?? Array.Empty<ICost>()).Append(new TapCost()).ToArray(),
            Array.Empty<ITargetSpec>(),
            new IEffect[] { new AddManaEffect(colour) },
            text.Length > 0 ? text : $"{{T}}: Add {{{colour.Letter()}}}.",
            activation: activation,
            isManaAbility: true);

    /// <summary>
    /// The "activate this ability only if" sentences on a card, and the text with them taken off.
    /// </summary>
    /// <remarks>
    /// <para>
    /// The limit is printed as its own sentence on the same field as the ability it limits, so the
    /// two arrive together and have to be separated before the ability can be read. Temple of the
    /// False God, in 8 of the 82 decks, prints exactly this: "{tap}: Add {C}{C}. Activate this
    /// ability only if you control five or more lands."
    /// </para>
    /// <para>
    /// <paramref name="Taken"/> is null when there was no limit, so a caller can tell "the text said
    /// no such thing" from "the limit was there and there was no ability under it" - the second is a
    /// card that cannot be honoured and the first is an ordinary card.
    /// </para>
    /// </remarks>
    private static (IReadOnlyList<ICondition> Conditions, string? Taken) ReadActivationConditions(string text)
    {
        var conditions = new List<ICondition>();

        foreach (Match match in ActivationLimit().Matches(text))
        {
            var lands = LandsIn(match.Groups["lands"].Value);

            if (lands > 0)
                conditions.Add(new LandCountActivation(lands));
        }

        if (CreatedTokenActivationLimit().IsMatch(text))
            conditions.Add(new CreatedTokenThisTurnCondition());

        if (conditions.Count == 0)
            return (Array.Empty<ICondition>(), null);

        // What is left is "{C}{C}.  ." - the full stop that ended the first sentence, the space where
        // the second began, and the full stop that ended that one. Collapsing the run of stops and
        // spaces is the whole job: trimming the ends is not enough, because the reader that comes
        // after wants one sentence and this is two stops with a gap between them.
        //
        // Replaced in one pass rather than cut out match by match, because taking the first match out
        // shifts the index the next one was found at. A card with two limits is rare, and cutting the
        // second one out of the wrong span would be silent.
        var taken = ActivationLimit().Replace(text, " ");
        taken = CreatedTokenActivationLimit().Replace(taken, " ");

        while (taken.Contains("  ") || taken.Contains(". "))
            taken = taken.Replace("  ", " ").Replace(". ", " ");

        return (conditions, taken.Trim().Trim(' ', '.', ','));
    }

    /// <summary>
    /// The number a printed "five or more" says, as a digit.
    /// </summary>
    /// <remarks>
    /// Zero for anything this reader does not know, which is the safe direction: an unknown count
    /// means no condition is attached, so the ability is read as it was printed and the audit still
    /// shows the sentence as unread. Attaching a guess instead would make a card quietly activatable
    /// under a limit nobody chose.
    /// </remarks>
    private static int LandsIn(string words) => words.ToLowerInvariant() switch
    {
        "one" or "a" => 1,
        "two" or "a pair of" => 2,
        "three" => 3,
        "four" => 4,
        "five" => 5,
        "six" or "seven" or "eight" or "nine" or "ten" => words.ToLowerInvariant() switch
        {
            "six" => 6,
            "seven" => 7,
            "eight" => 8,
            "nine" => 9,
            _ => 10,
        },
        _ => int.TryParse(words, out var n) ? n : 0,
    };

    /// <summary>
    /// Maps a printed colour symbol to the engine's colour.
    /// </summary>
    /// <remarks>
    /// By letter, not by name: the file prints "{W}" and the enum spells it "White", so
    /// <c>Enum.TryParse("W")</c> fails on every coloured symbol in the game and a dual land would
    /// import with no ability at all. Going through the enum's own Letter() mapping keeps one
    /// definition of what "W" means.
    /// </remarks>
    private static MagicColors? ColourOf(string letter)
    {
        if (letter.Length != 1)
            return null;

        var c = char.ToUpperInvariant(letter[0]);

        foreach (var colour in Enum.GetValues<MagicColors>())
        {
            if (char.ToUpperInvariant(colour.Letter()) == c)
                return colour;
        }

        return null;
    }
}
