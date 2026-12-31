// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>
/// The starter card set for the first playable slice. These are real cards with their real
/// Oracle text, chosen so that a match exercises lands, mana, creatures, combat, instants,
/// sorceries, removal, counters, and tokens, without pulling in any copyrighted card art.
///
/// Card data is a pure data concern: replacing this with a Scryfall/MTGJSON provider must not
/// change a single line of the rules module.
/// </summary>
public static class StarterCards
{
    public const string Forest = "forest";
    public const string Island = "island";
    public const string Mountain = "mountain";
    public const string Plains = "plains";
    public const string Swamp = "swamp";

    public const string LlanowarElf = "llanowar-elf";
    public const string GrizzlyBears = "grizzly-bears";
    public const string SerraAngel = "serra-angel";
    public const string GrayOgre = "gray-ogre";
    public const string DwarvenTrader = "dwarven-trader";
    public const string EagerCadet = "eager-cadet";
    public const string CheekyMouse = "cheeky-house-mouse";
    public const string FugitiveWizard = "fugitive-wizard";
    public const string AirElemental = "air-elemental";

    public const string LightningBolt = "lightning-bolt";
    public const string Shock = "shock";
    public const string GiantGrowth = "giant-growth";
    public const string RaiseDead = "raise-dead";
    public const string HealingSalve = "healing-salve";
    public const string Naturalize = "naturalize";
    public const string RampantGrowth = "rampant-growth";

    public const string ElvishMystic = "elvish-mystic";
    public const string SerraAvatar = "serra-avatar";
    public const string SakuraTribeScout = "sakura-tribe-scout";
    public const string BloodOath = "blood-oath";
    public const string MemoryJar = "memory-jar";
    public const string BogWitch = "bog-witch";
    public const string RuneclawBear = "runeclaw-bear";
    public const string CentaurCourser = "centaur-courser";

    /// <summary>
    /// The printed mana ability of a basic land: "({T}: Add {G}.)".
    /// </summary>
    /// <remarks>
    /// Built rather than interpolated because every brace here is a brace a card prints. In an
    /// interpolated string a literal brace has to be doubled, so "{T}" becomes "{{T}}" and the
    /// printed text stops matching the text the interpreter reads - which is a land that produces no
    /// mana, on every one of the five basic lands, and no error to say so.
    /// </remarks>
    private static string BasicLandText(MagicColors colour) =>
        string.Concat("({", "T", "}: Add {", colour.Letter().ToString(), "}.)");

    /// <summary>Register the module's fixed Magic 2012 Azure Mage recipe before admission.</summary>
    public static CardDefinition RegisterAzureMage(MagicCardPool pool)
    {
        const string row = "Azure Mage|Magic 2012|45|U|{1}{U}|Creature - Human Wizard|2|1|{3}{U}: Draw a card.|";
        var printing = XmageCardText.Parse(row).Single();
        var definition = XmageCardText.ToDefinition(printing, "xmage");
        pool.RequireUnoccupiedRecipeId(definition.Id);
        // The two cost objects jointly represent the complete printed {3}{U} cost.
        var ability = new ActivatedAbility($"{definition.Id}:ability", "Draw",
            new ICost[] { new ResourceCost("mana", 1), new MagicManaCost(new(2, new[] { MagicColors.Blue })) },
            Array.Empty<ITargetSpec>(), new IEffect[] { new DrawCardsEffect(1) }, "{3}{U}: Draw a card.");
        pool.Register(definition, CardTiming.MainPhase).WithAbilities(definition.Id, ability);
        pool.MarkModuleRecipes(new[] { definition.Id });
        return definition;
    }

    public static MagicCardPool Build()
    {
        var pool = new MagicCardPool();

        // ---------------------------------------------------------- lands
        foreach (var (id, name) in new[]
                 {
                     (Forest, "Forest"), (Island, "Island"), (Mountain, "Mountain"),
                     (Plains, "Plains"), (Swamp, "Swamp"),
                 })
        {
            var manaType = id switch
            {
                Forest => MagicColors.Green,
                Island => MagicColors.Blue,
                Mountain => MagicColors.Red,
                Plains => MagicColors.White,
                Swamp => MagicColors.Black,
                _ => MagicColors.Colorless,
            };

            pool.Register(
                new CardDefinition
                {
                    Id = id,
                    Name = name,
                    // The printed text is per land. One hard-coded line for all five said a Swamp
                    // produced green mana: the ability below was right and the text a card reader
                    // shows was wrong, which is the kind of lie that is invisible until someone
                    // reads the card.
                    OracleText = BasicLandText(manaType),

                    // CR 305.8 classifies basics by their supertype; the subtype alone is not enough.
                    Types = new[] { "Basic", MagicCardTypes.Land, name },
                    Keywords = new[] { MagicKeywords.Tap },
                    Tags = new[] { "land", "basic" },
                    RulesVersion = "2024.1",

                    // Lands have no mana cost (CR 107.1). The colour they produce is expressed by
                    // the ability below, not by the cost fields, which describe what must be paid.
                    ManaValue = 0,
                },
                CardTiming.MainPhase)
                .WithAbilities(id, new ActivatedAbility(
                    $"{id}:tap_mana",
                    "Tap for mana",
                    new ICost[] { new TapCost() },
                    Array.Empty<ITargetSpec>(),
                    new IEffect[] { new AddManaEffect(manaType) },
                    "({T}: Add {{{Letter(manaType)}}}.)",
                    isManaAbility: true));
        }

        // ---------------------------------------------------------- vanilla creatures
        RegisterCreature(pool, LlanowarElf, "Llanowar Elves", 1, MagicColors.Green, 1, 1, "Elf Druid");
        RegisterCreature(pool, GrizzlyBears, "Grizzly Bears", 2, MagicColors.Green, 2, 2, "Bear");
        // Printed M10 rows: Runeclaw Bear #203 ({1}{G}, 2/2) and Centaur Courser #172 ({2}{G}, 3/3).
        RegisterCreature(pool, RuneclawBear, "Runeclaw Bear", 2, MagicColors.Green, 2, 2, "Bear");
        RegisterCreature(pool, CentaurCourser, "Centaur Courser", 3, MagicColors.Green, 3, 3, "Centaur Warrior");
        RegisterCreature(pool, ElvishMystic, "Elvish Mystic", 1, MagicColors.Green, 1, 1, "Elf Druid");
        RegisterCreature(pool, SakuraTribeScout, "Sakura-Tribe Scout", 1, MagicColors.Green, 1, 1, "Snake Shaman Scout");
        pool.WithAbilities(SakuraTribeScout, OptionalLandAbility.Create(SakuraTribeScout, OptionalLandAbility.OracleText));
        RegisterCreature(pool, GrayOgre, "Gray Ogre", 3, MagicColors.Red, 2, 2, "Ogre");

        // A one-mana creature in each of the three colours that had none. Red had a single 3-mana
        // creature, blue a single 5-mana one, white nothing below 5 - so a deck called "mono-red"
        // could not put a body on the battlefield in the first six turns, and the match ran to its
        // action limit with nothing cast. These are real cards with their printed stats and no
        // text, so nothing is claimed that the engine does not do.
        RegisterCreature(pool, DwarvenTrader, "Dwarven Trader", 1, MagicColors.Red, 1, 1, "Dwarf");
        RegisterCreature(pool, EagerCadet, "Eager Cadet", 1, MagicColors.White, 1, 1, "Human Soldier");
        RegisterCreature(pool, CheekyMouse, "Cheeky House-Mouse", 1, MagicColors.White, 2, 1, "Mouse");
        RegisterCreature(pool, FugitiveWizard, "Fugitive Wizard", 1, MagicColors.Blue, 1, 1, "Human Wizard");

        RegisterCreature(pool, AirElemental, "Air Elemental", 5, MagicColors.Blue, 4, 4, "Elemental", MagicKeywords.Flying);

        RegisterCreature(pool, SerraAngel, "Serra Angel", 5, MagicColors.White, 4, 4, "Angel", MagicKeywords.Flying, MagicKeywords.Vigilance);
        RegisterCreature(pool, SerraAvatar, "Serra Avatar", 7, MagicColors.White, 3, 3, "Avatar");
        RegisterCreature(pool, BogWitch, "Bog Witch", 3, MagicColors.Black, 1, 1, "Human Spellshaper");
        pool.WithAbilities(BogWitch, DiscardManaAbility.Create(BogWitch, DiscardManaAbility.OracleText));

        // ---------------------------------------------------------- vanilla spells
        pool.Register(
            new CardDefinition
            {
                Id = LightningBolt,
                Name = "Lightning Bolt",
                OracleText = "Lightning Bolt deals 3 damage to any target.",
                Types = new[] { MagicCardTypes.Instant },
                ManaValue = 0,
                ManaColors = new[] { MagicColors.Red.ToString() },
                Tags = new[] { "burn", "removal" },
            },
            CardTiming.Instant)
            .WithTargets(LightningBolt, MagicTargets.DamageTarget)
            .RegisterSpell(LightningBolt, Spell(
                LightningBolt, "Cast Cast Lightning Bolt", ManaCost(0, MagicColors.Red),
                new[] { MagicTargets.DamageTarget },
                new IEffect[] { new DamageTargetEffect(3) }));

        pool.Register(
            new CardDefinition
            {
                Id = Shock,
                Name = "Shock",
                OracleText = "Shock deals 2 damage to any target.",
                Types = new[] { MagicCardTypes.Instant },
                ManaValue = 0,
                ManaColors = new[] { MagicColors.Red.ToString() },
                Tags = new[] { "burn", "removal" },
            },
            CardTiming.Instant)
            .WithTargets(Shock, MagicTargets.DamageTarget)
            .RegisterSpell(Shock, Spell(
                Shock, "Cast Cast Shock", ManaCost(0, MagicColors.Red),
                new[] { MagicTargets.DamageTarget },
                new IEffect[] { new DamageTargetEffect(2) }));

        pool.Register(
            new CardDefinition
            {
                Id = GiantGrowth,
                Name = "Giant Growth",
                OracleText = "Target creature gets +3/+3 until end of turn.",
                Types = new[] { MagicCardTypes.Instant },
                ManaValue = 0,
                ManaColors = new[] { MagicColors.Green.ToString() },
                Tags = new[] { "buff" },
            },
            CardTiming.Instant)
            .WithTargets(GiantGrowth, MagicTargets.Creature)
            .RegisterSpell(GiantGrowth, Spell(
                GiantGrowth, "Cast Cast Giant Growth", ManaCost(0, MagicColors.Green),
                new[] { MagicTargets.Creature },
                new IEffect[] { new ModifyStatsEffect(3, 3, "until end of turn") }));

        pool.Register(
            new CardDefinition
            {
                Id = Naturalize,
                Name = "Naturalize",
                OracleText = "Destroy target artifact or enchantment.",
                Types = new[] { MagicCardTypes.Instant },
                ManaValue = 1,
                ManaColors = new[] { MagicColors.Green.ToString() },
                Tags = new[] { "removal" },
            },
            CardTiming.Instant)
            .WithTargets(Naturalize, MagicTargets.ArtifactOrEnchantment)
            .RegisterSpell(Naturalize, Spell(
                Naturalize, "Cast Cast Naturalize", ManaCost(1, MagicColors.Green),
                new[] { MagicTargets.ArtifactOrEnchantment },
                new IEffect[] { new DestroyEffect() }));

        pool.Register(
            new CardDefinition
            {
                Id = HealingSalve,
                Name = "Healing Salve",
                OracleText = "Choose one —\n• You gain 3 life.\n• Prevent the next 3 damage that would be dealt to you this turn.",
                Types = new[] { MagicCardTypes.Instant },
                ManaValue = 0,
                ManaColors = new[] { MagicColors.White.ToString() },
                Tags = new[] { "lifegain" },
            },
            CardTiming.Instant)
            .RegisterSpell(HealingSalve, Spell(
                HealingSalve, "Cast Cast Healing Salve", ManaCost(0, MagicColors.White),
                Array.Empty<ITargetSpec>(),
                new IEffect[]
                {
                    // "Choose one" - die Karte druckt zwei Dinge und tat vorher nur das erste. Bei 18
                    // Leben war die zweite Haelfte unerreichbar, ohne dass irgendetwas sagte, dass es
                    // sie gibt. Die Wahl gehoert dem Spieler, und CR 608.2c laesst die Karte erst
                    // loesen, wenn er sie getroffen hat.
                    new ChooseOneEffect(
                        "Choose one.",
                        new[]
                        {
                            new ChooseOneEffect.Mode(
                                "gain-life", "You gain 3 life.", new EffectComponent[] { new ChangeLifeEffect(3) }),
                            new ChooseOneEffect.Mode(
                                "prevent-damage",
                                "Prevent the next 3 damage that would be dealt to you this turn.",
                                new EffectComponent[] { new PreventDamageUntilEndOfTurnEffect(3) }),
                        }),
                }));

        pool.Register(
            new CardDefinition
            {
                Id = RaiseDead,
                Name = "Raise Dead",
                OracleText = "Return target creature card from your graveyard to your hand.",
                Types = new[] { MagicCardTypes.Sorcery },
                PrintedManaCost = "{B}",
                ManaValue = 0,
                ManaColors = new[] { MagicColors.Black.ToString() },
                Tags = new[] { "recursion" },
            },
            CardTiming.MainPhase)
            .WithTargets(RaiseDead, MagicTargets.CreatureInGraveyard)
            .RegisterSpell(RaiseDead, Spell(
                RaiseDead, "Cast Raise Dead", ManaCost(0, MagicColors.Black),
                new[] { MagicTargets.CreatureInGraveyard },
                new IEffect[] { new ReturnToHandEffect() }));

        pool.Register(
            new CardDefinition
            {
                Id = RampantGrowth,
                Name = "Rampant Growth",
                PrintedManaCost = "{1}{G}",
                OracleText = "Search your library for a basic land card, put that card onto the battlefield tapped, then shuffle.",
                Types = new[] { MagicCardTypes.Sorcery },
                ManaValue = 1,
                ManaColors = new[] { MagicColors.Green.ToString() },
                Tags = new[] { "ramp" },
            },
            CardTiming.MainPhase)
            .RegisterSpell(RampantGrowth, LandSearchSpellRecipe.ReadSpell(pool.Find(RampantGrowth)!, null)
                ?? throw new InvalidOperationException("The builtin Rampant Growth template must match its complete spell program."));

        // ---------------------------------------------------------- small decks
        // The starter decks are 60 cards rather than the 24 the first version used, because a
        // 24-card deck runs out after roughly 20 turns. In Commander that ended every game on
        // deck-out before anybody could be knocked out, which made the format untestable: the life
        // rule is the point of Commander, and a deck-out never reaches it.
        //
        // 16 lands is a deliberate choice over the usual 8-plus-more: the engine implements a
        // single land drop per turn (CR 123.4), so a player needs the mana to pay for the cards
        // below, and a deck that cannot cast its own creatures is not a fair test of anything.
        // Das Lehrdeck der ersten Lektion, nicht "mono-green" und nicht irgendein Deck, das
        // zufaellig passt.
        //
        // <b>Warum es ein eigenes gibt.</b> Gemessen: mit mono-green bleibt die dritte
        // Lektionsstufe ("lege eine Kreatur auf das Feld") auf der Haelfte der Bretter
        // unerreichbar. Die Eröffnungshand haelt dann Forest, Forest, Serra Avatar (6),
        // Serra Angel (4), Giant Growth (0), Naturalize (1), Air Elemental (4) - jede Kreatur
        // kostet vier oder mehr, ein Land liegt angetippt da, und es gibt nichts zu spielen.
        // Das Deck hat zwölf guenstige gruene Kreaturen; diese Hand hat keine davon.
        //
        // <b>Was es aendert und was nicht.</b> Zwoelf Ein-Mana-Kreaturen und Lwoelf Laender in
        // einem Vierzehn-Karten-Deck heisst: in jeder Hand liegt mit hoher Wahrscheinlichkeit
        // eine guenstige Kreatur. Das Deck ist damit zu klein fuer eine echte Partie - 14
        // Karten unter dem Constructed-Minimum - was genau richtig ist: eine Lehrpartie soll
        // kurz sein und in drei Zuegen etwas zeigen, nicht zwanzig Runden laufen.
        //
        // <b>Die Alternative, die verworfen wurde.</b> Die dritte Stufe koennte mit dem beginnen,
        // was tatsaechlich auf der Hand liegt. Das taeuscht: der Spieler lernt dann nicht
        // "eine Kreatur spielen", sondern "die eine Kreatur finden, die gerade passt" - und
        // auf Brettern, auf denen nichts passt, faellt die Stufe trotzdem aus. Eine Lektion, die
        // nicht abschliessbar ist, ist schlimmer als eine, die ein bisschen fuehrt.
        pool.RegisterTeachingDeck(
            "lehr-gruen",
            Forest, Forest, Forest, Forest, Forest, Forest,
            LlanowarElf, LlanowarElf, LlanowarElf, LlanowarElf,
            ElvishMystic, ElvishMystic, ElvishMystic, ElvishMystic,
            SakuraTribeScout, SakuraTribeScout, SakuraTribeScout, SakuraTribeScout,
            GiantGrowth, GiantGrowth, Naturalize, Naturalize);

        pool.RegisterTeachingDeck(
            "lehr-rot",
            Mountain, Mountain, Mountain, Mountain, Mountain, Mountain,
            DwarvenTrader, DwarvenTrader, DwarvenTrader, DwarvenTrader,
            GrayOgre, GrayOgre, GrayOgre, GrayOgre,
            BogWitch, BogWitch, BogWitch, BogWitch,
            GiantGrowth, GiantGrowth, Naturalize, Naturalize);

        pool.RegisterDeck(
            "mono-green",
            Forest, Forest, Forest, Forest, Forest, Forest, Forest, Forest,
            Forest, Forest, Forest, Forest, Forest, Forest, Forest, Forest,
            LlanowarElf, LlanowarElf, LlanowarElf, LlanowarElf,
            ElvishMystic, ElvishMystic, ElvishMystic, ElvishMystic,
            SakuraTribeScout, SakuraTribeScout, SakuraTribeScout, SakuraTribeScout,
            GrizzlyBears, GrizzlyBears, GrizzlyBears, GrizzlyBears,
            SerraAvatar, SerraAvatar, SerraAvatar, SerraAvatar,
            SerraAngel, SerraAngel, SerraAngel, SerraAngel,
            GiantGrowth, GiantGrowth, GiantGrowth, GiantGrowth,
            Naturalize, Naturalize, Naturalize, Naturalize,
            BogWitch, BogWitch, BogWitch, BogWitch,
            HealingSalve, HealingSalve, HealingSalve, HealingSalve,
            AirElemental, AirElemental, AirElemental, AirElemental);

        pool.RegisterDeck(
            "mono-red",
            Mountain, Mountain, Mountain, Mountain, Mountain, Mountain, Mountain, Mountain,
            Mountain, Mountain, Mountain, Mountain, Mountain, Mountain, Mountain, Mountain,
            GrayOgre, GrayOgre, GrayOgre, GrayOgre,
            LightningBolt, LightningBolt, LightningBolt, LightningBolt,
            Shock, Shock, Shock, Shock,
            GiantGrowth, GiantGrowth, GiantGrowth, GiantGrowth,
            RampantGrowth, RampantGrowth, RampantGrowth, RampantGrowth,
            RaiseDead, RaiseDead, RaiseDead, RaiseDead,
            HealingSalve, HealingSalve, HealingSalve, HealingSalve,
            BogWitch, BogWitch, BogWitch, BogWitch,
            SerraAngel, SerraAngel, SerraAngel, SerraAngel,
            SerraAvatar, SerraAvatar, SerraAvatar, SerraAvatar,
            DwarvenTrader, DwarvenTrader, DwarvenTrader, DwarvenTrader);

        pool.RegisterDeck(
            "mono-white",
            Plains, Plains, Plains, Plains, Plains, Plains, Plains, Plains,
            Plains, Plains, Plains, Plains, Plains, Plains, Plains, Plains,
            SerraAvatar, SerraAvatar, SerraAvatar, SerraAvatar,
            SerraAngel, SerraAngel, SerraAngel, SerraAngel,
            Naturalize, Naturalize, Naturalize, Naturalize,
            RaiseDead, RaiseDead, RaiseDead, RaiseDead,
            HealingSalve, HealingSalve, HealingSalve, HealingSalve,
            BogWitch, BogWitch, BogWitch, BogWitch,
            GiantGrowth, GiantGrowth, GiantGrowth, GiantGrowth,
            EagerCadet, EagerCadet, EagerCadet, EagerCadet,
            CheekyMouse, CheekyMouse, CheekyMouse, CheekyMouse,
            LlanowarElf, LlanowarElf, LlanowarElf, LlanowarElf,
            SakuraTribeScout, SakuraTribeScout, SakuraTribeScout, SakuraTribeScout);

        // Blue is thin on real cards but needed for a fourth seat, and Air Elemental is the only
        // blue creature the starter set has. A deck is only playable if it can win on its own, so
        // this one leans on bounce and burn rather on expecting a board.
        pool.RegisterDeck(
            "mono-blue",
            Island, Island, Island, Island, Island, Island, Island, Island,
            Island, Island, Island, Island, Island, Island, Island, Island,
            AirElemental, AirElemental, AirElemental, AirElemental,
            BogWitch, BogWitch, BogWitch, BogWitch,
            RaiseDead, RaiseDead, RaiseDead, RaiseDead,
            HealingSalve, HealingSalve, HealingSalve, HealingSalve,
            Naturalize, Naturalize, Naturalize, Naturalize,
            GiantGrowth, GiantGrowth, GiantGrowth, GiantGrowth,
            SerraAvatar, SerraAvatar, SerraAvatar, SerraAvatar,
            SerraAngel, SerraAngel, SerraAngel, SerraAngel,
            FugitiveWizard, FugitiveWizard, FugitiveWizard, FugitiveWizard,
            LlanowarElf, LlanowarElf, LlanowarElf, LlanowarElf,
            SakuraTribeScout, SakuraTribeScout, SakuraTribeScout, SakuraTribeScout);

        // Every definition above is this module's own recipe: the program, the cost and the printed
        // text were written here, not read out of a catalogue row. Admission records that once, for
        // the finite table Build() just registered, so it can tell these apart from a program a host
        // registered into a pool of its own.
        pool.MarkModuleRecipes(pool.Definitions.Select(definition => definition.Id));

        return pool;
    }

    /// <summary>
    /// Registers a creature with its real printed cost: a generic value plus the coloured symbols
    /// it demands. The colour is what makes mana payment interesting, so it is modelled properly
    /// rather than approximated by a total.
    /// </summary>
    private static void RegisterCreature(
        MagicCardPool pool,
        string id,
        string name,
        int manaValue,
        MagicColors color,
        int power,
        int toughness,
        string creatureType = "",
        params string[] keywords)
    {
        // The creature type is part of the type line, and leaving it off makes every rule that
        // matches on a creature type invisible against the starter set: Herald's Horn's "of the
        // chosen type", Coat of Arms's "shares at least one creature type", and anything a bot
        // decides with. The starter cards are the fixture the bot plays with, so a gap here is a gap
        // in every test that uses them.
        var types = creatureType.Length == 0
            ? new[] { MagicCardTypes.Creature }
            : new[] { MagicCardTypes.Creature, creatureType };
        var coloredSymbols = id switch
        {
            AirElemental or SerraAngel => 2,
            SerraAvatar => 3,
            _ => color == MagicColors.Colorless ? 0 : 1,
        };
        var generic = Math.Max(0, manaValue - coloredSymbols);
        // These authored mono-color costs are known at registration. Retain their literal
        // spelling for strict identity checks as well as the existing payment model.
        var printed = (generic > 0 || coloredSymbols == 0
            ? "{" + generic.ToString(System.Globalization.CultureInfo.InvariantCulture) + "}" : string.Empty)
            + string.Concat(Enumerable.Repeat(Letter(color), coloredSymbols));

        pool.Register(
            new CardDefinition
            {
                Id = id,
                Name = name,
                OracleText = id is LlanowarElf or ElvishMystic ? "{T}: Add {G}."
                    : id == AirElemental ? "Flying"
                    : id == SerraAngel ? "Flying\nVigilance"
                    : id == BogWitch ? DiscardManaAbility.OracleText
                    : id == SakuraTribeScout ? OptionalLandAbility.OracleText : string.Empty,
                PrintedManaCost = printed,
                Types = types,
                Keywords = keywords.ToList(),
                Stats = new CardStats(power, toughness),
                // The printed total, and ManaValue is the generic part, so the colour is taken back
                // out. Llanowar Elves costs {G}: a total of one, a generic part of zero. Storing
                // the total here made every starter creature cost one mana more than it says, and
                // the cheapest thing in the game was unaffordable.
                ManaValue = generic,
                ManaColors = color == MagicColors.Colorless
                    ? Array.Empty<string>()
                    : Enumerable.Repeat(color.ToString(), coloredSymbols).ToArray(),
            },
            CardTiming.MainPhase);

        if (id is LlanowarElf or ElvishMystic)
            pool.WithAbilities(id, new ActivatedAbility(
                $"{id}:tap_mana", "Tap for mana", new ICost[] { new TapCost() },
                Array.Empty<ITargetSpec>(), new IEffect[] { new AddManaEffect(MagicColors.Green) },
                "{T}: Add {G}.", isManaAbility: true));
    }

    /// <summary>Builds a mana cost: <paramref name="generic"/> plus one coloured symbol.</summary>
    private static MagicMana.ManaCost ManaCost(int generic, MagicColors color) =>
        new(generic, color == MagicColors.Colorless ? Array.Empty<MagicColors>() : new[] { color });

    private static string Letter(MagicColors color) =>
        new[] { "{", color.Letter().ToString(), "}" }.Aggregate((a, b) => a + b);

    private static ICardAbility Spell(
        string id,
        string name,
        MagicMana.ManaCost cost,
        IReadOnlyList<ITargetSpec> targets,
        IReadOnlyList<IEffect> effects) =>
        new ActivatedAbility(
            $"{id}:spell",
            name,
            new ICost[] { new MagicManaCost(cost) },
            targets,
            effects);

}

/// <summary>Reusable target specs. Each returns only permanents the rules actually allow.</summary>
public static class MagicTargets
{
    public static DamageTargetSpec DamageTarget { get; } = new();

    private static bool IsPermanent(MatchState state, CardInstance c) => c.Zone.Kind == ZoneKind.Battlefield;

    private static bool IsCreature(MatchState state, CardInstance c) =>
        IsPermanent(state, c) && MagicRules.HasCurrentType(state, c.Id, MagicCardTypes.Creature);

    public static TargetSpec AnyTarget { get; } = new(
        "any target",
        (state, id) => IsPermanent(state, state.Cards.Get(id)));

    /// <summary>The physical-permanent part of CR 115.4; player targets need their own channel.</summary>
    public static TargetSpec DamageablePermanent { get; } = new(
        "any target",
        (state, id) =>
        {
            var card = state.Cards.TryGet(id);
            if (card is null || card.Zone.Kind != ZoneKind.Battlefield) return false;
            // A modeled face-down permanent is a creature; never consult its hidden printed types.
            if (card.IsFaceDown) return true;
            var definition = state.Cards.GetDefinition(id);
            return MagicRules.HasCurrentType(state, id, MagicCardTypes.Creature) || definition.HasType(MagicCardTypes.Planeswalker)
                || definition.HasType(MagicCardTypes.Battle);
        });

    public static TargetSpec Creature { get; } = new(
        "target creature",
        (state, id) => IsCreature(state, state.Cards.Get(id)));

    /// <summary>"Enchant creature you control": a creature the chooser controls.</summary>
    public static TargetSpec CreatureYouControl { get; } = new(
        "target creature you control",
        (state, chooser, id) => state.Cards.TryGet(id) is { } card && IsCreature(state, card) && card.Controller == chooser);

    public static TargetSpec ArtifactOrEnchantment { get; } = new(
        "target artifact or enchantment",
        (state, id) =>
        {
            if (!IsPermanent(state, state.Cards.Get(id)) || state.Cards.Get(id).IsFaceDown)
                return false;
            var def = state.Cards.GetDefinition(id);
            return def.HasType(MagicCardTypes.Artifact) || def.HasType(MagicCardTypes.Enchantment);
        });

    // Chooser-aware selectors keep single-card graveyard targets bound to their original objects.
    internal static TargetSpec CardInAnyGraveyard { get; } = new("target card from a graveyard",
        (state, _, id) => IsGraveyardCard(state, id));

    internal static TargetSpec CreatureCardInAnyGraveyard { get; } = new("target creature card from a graveyard",
        (state, _, id) => IsGraveyardCard(state, id) && state.Cards.GetDefinition(id).HasType(MagicCardTypes.Creature));

    private static bool IsGraveyardCard(MatchState state, CardInstanceId id) =>
        state.Cards.TryGet(id) is { Zone.Kind: ZoneKind.Graveyard, IsToken: false };

    public static TargetSpec CreatureInGraveyard { get; } = new(
        "target creature card in your graveyard",
        (state, chooser, id) =>
        {
            var card = state.Cards.TryGet(id);
            return card is not null && card.Zone == ZoneId.Of(ZoneKind.Graveyard, chooser)
                && state.Cards.GetDefinition(id).HasType(MagicCardTypes.Creature);
        });

    /// <summary>
    /// "Target card from your graveyard" - any card, in the chooser's own graveyard.
    /// </summary>
    /// <remarks>
    /// Eternal Witness (9 of the 82 decks) and a long tail print this: "you may return target card
    /// from your graveyard to your hand". Two things have to be true, and neither is true of a
    /// battlefield target: the card is not on the battlefield, and it belongs to the player choosing.
    /// A target spec that looked only at battlefield permanents would find nothing and the card
    /// would be a creature that enters and does nothing - the most ordinary and least visible way a
    /// card can be broken.
    /// </remarks>
    public static TargetSpec CardInOwnGraveyard { get; } = new(
        "target card in your graveyard",
        (state, chooser, id) =>
        {
            var card = state.Cards.TryGet(id);
            return card is not null && card.Zone == ZoneId.Of(ZoneKind.Graveyard, chooser);
        });
}
