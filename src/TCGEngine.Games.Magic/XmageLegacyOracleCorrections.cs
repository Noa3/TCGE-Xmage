// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>Verified whole-row text corrections for legacy catalogue exports.</summary>
internal static class XmageLegacyOracleCorrections
{
    private const string Boots = "Equipped creature has hexproof and haste.$Equip {1}";
    private const string BootsTypo = "Equipped creatures has hexproof and haste.$Equip {1}";
    private const string BootsWithReminders = "Equipped creature has hexproof and haste. (It can't be the target of spells or abilities your opponents control, and it can attack and {tap} as soon as it comes under your control.)"
        + "$Equip {1} ({1}: Attach to target creature you control. Equip only as a sorcery.)";
    private const string BruteTypo = "Target creature gets +3/+1 and gain trample until end of turn.";
    private const string Brute = "Target creature gets +3/+1 and gains trample until end of turn.";
    private const string ActDiscount = "Blasphemous Act costs {1} less to cast for each creature on the battlefield.$";
    private const string ActTypo = ActDiscount + "Blasphemous Act deals 13 damamge to each creature.";
    private const string ForgeLegacy = "Artifacts you control are indestructible. (\"Destroy\" effects and lethal damage don't destroy them.)";
    private const string IngotMana = "${tap}: Add one mana of any color.";
    private const string IngotLegacy = "Darksteel Ingot is indestructible. (Effects that say \"destroy\" don't destroy it.)" + IngotMana;
    private const string PathTypo = "Exile target creature. Its control may search their library for a basic land card, put that card onto the battlefield tapped, then shuffle their library.";
    private const string LandReturn = ", return a land you control to its owner's hand.";
    private const string AzoriusEntryTypo = "Azorius Chancery enters the battlefield tapped.$When Azorius Chancert enters the battlefield" + LandReturn + "${T}: Add {W}{U}.";
    private const string DimirEntryTypo = "Dimir Aqueduct enters the battlefield tapped.$When Dimir Aqueduct enter the battlefield" + LandReturn + "${T}: Add {U}{B}.";
    private const string RakdosEntry = "Rakdos Carnarium enters the battlefield tapped.$When Rakdos Carnarium enters the battlefield" + LandReturn;
    private const string PromenadeEntryTypo = "Transguild Promenade enters the battlefield tapped.$When Transguild Promendade enters the battlefield, sacrifice it unless you pay {1}.${T}: Add one mana of any color.";
    private const string SandsEntryTypo = "Blossoming Sands enters the battlefield tapped.$When Blossoming Snads enters the battlefield, you gain 1 life.${T}: Add {G} or {W}.";
    private const string SunpetalEntryTypo = "Sunpetal Grove enters the battlefield tapped unless you control and Forest or a Plains.${T}: Add {G} or {W}.";
    private const string ArmillarySearch = ": Search your library for up to two basic land cards, reveal them, and put them into your hand. Then shuffle your library.";
    private const string TerramorphicSearch = ": Search your library for a basic land card and put it onto the battlefield tapped. Then shuffle your library.";
    private const string BaubleSearch = ": Search your library for a basic land card and put that card onto the battlefield tapped. Then shuffle your library.";
    private const string RuinActivation = "{T}: Add {C}.${2}, {T}, Sacirice Buried Ruin: Return target artifact card from your graveyard to your hand.";
    private const string WastesActivation = "{T}: Add {C}.${4}, {T}: Sacrifice Encroaching Wastes: Destroy target nonbasic land.";
    private const string HookmasterEntryTypo = "When Kor Hookmaster enters the battkefield, tap target creature an opponent controls. That creature doesn't untap during its controller's next untap step.";
    private const string OnduEntryTypo = "When Ondu Giant enters the battlefield, you may search you library for a basic land card, put it onto the battlefield tapped, then shuffle your library.";
    private const string PrisonTax = "Creatures can't attack you unless their controller pays {2} for each creature they control that's ";
    private const string PrisonText = PrisonTax + "attacking you.";
    private const string SphereMana = "{T}: Add one mana of any color in your commander's color identity.$";
    private const string AuramancerEntry = "When Auramancer enters the battlefield, you may return target enchantment card from your graveyard to your hand.";
    private const string CarrionFeederTypo = "Carrion Feeder can't block.$acrifice a creature: Put a +1/+1 counter on Carrion Feeder.";
    private const string HeathTypo = "{T}, Pay 1 life, Sacrifice Windswept Heath: Search your library for a Forest oe Plains card and put it onto the battlefield. Then shuffle your library.";
    private const string FirebrandText = "Haste${T}, Sacrifice Fanatical Firebrand: It deals 1 damage to any target.";

    internal static bool IsActivationOnlyFirebrand(CardDefinition definition) => definition is
    {
        Id: "fanatical-firebrand|rivals-of-ixalan", SetCode: "Rivals of Ixalan", CollectorNumber: "101", Rarity: "C",
        PrintedManaCost: "{R}", Types: [MagicCardTypes.Creature, "Goblin Pirate"], Stats: { Power: 1, Toughness: 1 }, OracleText: FirebrandText,
    };

    internal static IReadOnlyList<string> ReadTypes(XmageCard card, IReadOnlyList<string> types)
    {
        if (card is not { Variant: "", Loyalty: null }) return types;

        return card switch
        {
            { Name: "Ghostly Prison", SetName: "Planechase Anthology", CollectorNumber: "7", Rarity: "U",
                ManaCost: "{2}{W}", Types: ["Enchantmen"], Power: "", Toughness: "", OracleText: PrisonText }
                => [MagicCardTypes.Enchantment],
            { Name: "Eternal Witness", SetName: "Friday Night Magic", CollectorNumber: "94", Rarity: "U",
                ManaCost: "{1}{G}{G}", Types: [MagicCardTypes.Creature, "Human", "Shaman"], Power: "2", Toughness: "1",
                OracleText: "When Eternal Witness enters the battlefield, you may return target card from your graveyard to your hand." }
                => [MagicCardTypes.Creature, "Human Shaman"],
            { Name: "Wood Elves", SetName: "WPN Gateway", CollectorNumber: "1", Rarity: "Special",
                ManaCost: "{2}{G}", Types: [MagicCardTypes.Creature, "\uFFFD", "Elf", "Scout"], Power: "1", Toughness: "1",
                OracleText: "When Wood Elves enters the battlefield, search your library for a Forest card and put that card onto the battlefield. Then shuffle your library." }
                => [MagicCardTypes.Creature, "Elf Scout"],
            { Name: "Gravedigger", SetName: "WPN Gateway", CollectorNumber: "16", Rarity: "Special",
                ManaCost: "{3}{B}", Types: [MagicCardTypes.Creature, "\uFFFD", "Zombie"], Power: "2", Toughness: "2",
                OracleText: "When Gravedigger enters the battlefield, you may return target creature card from your graveyard to your hand." }
                => [MagicCardTypes.Creature, "Zombie"],
            { Name: "Skinrender", SetName: "WPN Gateway", CollectorNumber: "63", Rarity: "Special",
                ManaCost: "{2}{B}{B}", Types: [MagicCardTypes.Creature, "\uFFFD", "Zombie"], Power: "3", Toughness: "3",
                OracleText: "When Skinrender enters the battlefield, put three -1/-1 counters on target creature." }
                => [MagicCardTypes.Creature, "Phyrexian Zombie"],
            { Name: "Auramancer", SetName: "WPN Gateway", CollectorNumber: "77", Rarity: "Special",
                ManaCost: "{2}{W}", Types: [MagicCardTypes.Creature, "\uFFFD", "Human", "Wizard"], Power: "2", Toughness: "2",
                OracleText: AuramancerEntry }
            or { Name: "Auramancer", SetName: "Planechase Anthology", CollectorNumber: "2", Rarity: "C",
                ManaCost: "{2}{W}", Types: ["Creautre", "Human Wizard"], Power: "2", Toughness: "2", OracleText: AuramancerEntry }
                => [MagicCardTypes.Creature, "Human Wizard"],
            { Name: "Withered Wretch", SetName: "Friday Night Magic", CollectorNumber: "43", Rarity: "U",
                ManaCost: "{B}{B}", Types: [MagicCardTypes.Creature, "Zombie", "Cleric"], Power: "2", Toughness: "2",
                OracleText: "{1}: Exile target card from a graveyard." }
                => [MagicCardTypes.Creature, "Zombie Cleric"],
            _ => types,
        };
    }

    internal static string? For(XmageCard card)
    {
        if (card is not { Variant: "", Loyalty: null }) return null;

        var row = (card.SetName, card.CollectorNumber, card.OracleText);
        if (card is not { Power: "", Toughness: "" })
            return card switch
            {
                { Name: "Carrion Feeder", Rarity: "U", ManaCost: "{B}", Types: [MagicCardTypes.Creature, "Zombie"], Power: "1", Toughness: "1" }
                    when row is ("Friday Night Magic", "49", CarrionFeederTypo)
                    => CarrionFeederTypo.Replace("$acrifice", "$Sacrifice", StringComparison.Ordinal),
                { Name: "Vengeful Ancestor", Rarity: "R", ManaCost: "{2}{R}{R}", Types: [MagicCardTypes.Creature, "Spirit Dragon"], Power: "3", Toughness: "4" }
                    when row is ("Forgotten Realms Commander", "35", "Flyingh$When Vengeful Ancestor enters the battlefield or attacks, goad target creature.$Whenever a goaded creature attacks, it deals 1 damage to its controller.")
                    => "Flying$Whenever Vengeful Ancestor enters the battlefield or attacks, goad target creature.$Whenever a goaded creature attacks, it deals 1 damage to its controller.",
                { Name: "Fanatical Firebrand", Rarity: "C", ManaCost: "{R}", Types: [MagicCardTypes.Creature, "Goblin Pirate"], Power: "1", Toughness: "1" }
                    when row is ("Rivals of Ixalan", "101", "Haste${t}, Sacrifice Fanatical Firebrand: It deals one damage to any target.")
                    => FirebrandText,
                { Name: "Kor Hookmaster", Rarity: "C", ManaCost: "{2}{W}", Types: [MagicCardTypes.Creature, "Kor Soldier"], Power: "2", Toughness: "2" }
                    when row is ("Modern Masters 2017", "10", HookmasterEntryTypo)
                    => HookmasterEntryTypo.Replace("battkefield", "battlefield", StringComparison.Ordinal),
                { Name: "Ondu Giant", Rarity: "C", ManaCost: "{3}{G}", Types: [MagicCardTypes.Creature, "Giant Druid"], Power: "2", Toughness: "4" }
                    when row is ("Planechase Anthology", "71", OnduEntryTypo)
                    => OnduEntryTypo.Replace("search you library", "search your library", StringComparison.Ordinal),
                { Name: "Purple-Crystal Crab" } => FixedSelfDeathDrawRecipe.CorrectText(card),
                { Name: "Shore Keeper", Rarity: "C", ManaCost: "{U}", Types: [MagicCardTypes.Creature, "Trilobite"], Power: "0", Toughness: "3" }
                    when row is ("Ixalan", "77", "{7u}, {t}, Sacrifice Shore Keeper: Draw three cards.")
                    => "{7}{U}, {T}, Sacrifice Shore Keeper: Draw three cards.",
                { Name: "Skittering Surveyor", Rarity: "C", ManaCost: "{3}", Types: [MagicCardTypes.Artifact, MagicCardTypes.Creature, "Construct"], Power: "1", Toughness: "2" }
                    when row is ("Dominaria", "230", "When Skittering Surveyor enters the battlefield, you may search your library for a basic land, reveal it, put it into your hand, then shuffle your library.")
                    => "When Skittering Surveyor enters the battlefield, you may search your library for a basic land card, reveal it, put it into your hand, then shuffle your library.",
                { Name: "Thrashing Brontodon", Rarity: "U", ManaCost: "{1}{G}{G}", Types: [MagicCardTypes.Creature, "Dinosaur"], Power: "3", Toughness: "4" }
                    when row is ("Rivals of Ixalan", "148", "{1}, Sacrificing Thrashing Brontodon: Destroy target artifact or enchantment.")
                    => "{1}, Sacrifice Thrashing Brontodon: Destroy target artifact or enchantment.",
                _ => null,
            };

        if (card is { Name: "Swiftfoot Boots", Rarity: "U", ManaCost: "{2}", Types: [MagicCardTypes.Artifact, "Equipment"] })
            return row is ("Magic 2012", "219", BootsWithReminders)
                or ("Commander 2016", "276", BootsTypo)
                or ("Commander Anthology", "233", BootsTypo) ? Boots : null;

        if (card is { Name: "Brute Strength", Rarity: "C", ManaCost: "{1}{R}", Types: [MagicCardTypes.Instant] })
            return row is ("Oath of the Gatewatch", "103", BruteTypo)
                or ("Amonkhet", "122", BruteTypo)
                or ("Archenemy: Nicol Bolas", "111", BruteTypo) ? Brute : null;

        return card switch
        {
            { Name: "Altar's Reap", Rarity: "C", ManaCost: "{1}{B}", Types: [MagicCardTypes.Instant] }
                when row is ("Conspiracy: Take the Crown", "127", "As an addtional cost to cast Altar's Reap, sacrifice a creature.$Draw two cards.")
                => "As an additional cost to cast Altar's Reap, sacrifice a creature.$Draw two cards.",
            { Name: "Armillary Sphere", Rarity: "C", ManaCost: "{2}", Types: [MagicCardTypes.Artifact] }
                when row is ("Planechase Anthology", "108", "{2}, {T}, Sacrifce Armillary Sphere" + ArmillarySearch)
                    or ("Commander 2017", "203", "{2}, Sacrifice Armillary Sphere" + ArmillarySearch)
                => "{2}, {T}, Sacrifice Armillary Sphere" + ArmillarySearch,
            { Name: "Azorius Chancery", Rarity: "U", ManaCost: "", Types: [MagicCardTypes.Land] }
                when row is ("Commander 2016", "282", AzoriusEntryTypo)
                => AzoriusEntryTypo.Replace("Chancert", "Chancery", StringComparison.Ordinal),
            { Name: "Azorius Chancery", Rarity: "C", ManaCost: "", Types: [MagicCardTypes.Land] }
                when row is ("Commander Anthology", "239", AzoriusEntryTypo)
                => AzoriusEntryTypo.Replace("Chancert", "Chancery", StringComparison.Ordinal),
            { Name: "Beast Within", Rarity: "U", ManaCost: "{2}{G}", Types: [MagicCardTypes.Instant] }
                when row is ("Commander 2016", "141", "Destroy target permanent. Its controlller creatures a 3/3 green Beast creature token.")
                => "Destroy target permanent. Its controller creates a 3/3 green Beast creature token.",
            { Name: "Blasphemous Act", Rarity: "R", ManaCost: "{8}{R}", Types: [MagicCardTypes.Sorcery] }
                when row is ("Commander 2016", "120", ActTypo) => ActDiscount + "Blasphemous Act deals 13 damage to each creature.",
            { Name: "Blossoming Defense", Rarity: "U", ManaCost: "{G}", Types: [MagicCardTypes.Instant] }
                when row is ("Kaladesh", "146", "Target creature you control gets +2/+2 and hexproof until end of turn.")
                => "Target creature you control gets +2/+2 and gains hexproof until end of turn.",
            { Name: "Blossoming Sands", Rarity: "C", ManaCost: "", Types: [MagicCardTypes.Land] }
                when row is ("Commander 2017", "237", SandsEntryTypo)
                => SandsEntryTypo.Replace("Blossoming Snads", "Blossoming Sands", StringComparison.Ordinal),
            { Name: "Buried Ruin", Rarity: "U", ManaCost: "", Types: [MagicCardTypes.Land] }
                when row is ("Commander 2016", "284", RuinActivation)
                => RuinActivation.Replace("Sacirice", "Sacrifice", StringComparison.Ordinal),
            { Name: "Commander's Sphere", Rarity: "C", ManaCost: "{3}", Types: [MagicCardTypes.Artifact] }
                when row is ("Commander 2017", "206", SphereMana + "Sacirifice Commander's Sphere: Draw a card.")
                => SphereMana + "Sacrifice Commander's Sphere: Draw a card.",
            { Name: "Cower in Fear", Rarity: "C", ManaCost: "{1}{B}{B}", Types: [MagicCardTypes.Instant] }
                when row is ("Modern Masters 2017", "62", "Creature your opponents control get -1/-1 until end of turn.")
                => "Creatures your opponents control get -1/-1 until end of turn.",
            { Name: "Darksteel Forge", Rarity: "R", ManaCost: "{9}", Types: [MagicCardTypes.Artifact] }
                when row is ("Darksteel", "110", ForgeLegacy) or ("Planechase", "111", ForgeLegacy)
                => DarksteelForgeRecipe.Text,
            { Name: "Darksteel Ingot", Rarity: "C", ManaCost: "{3}", Types: [MagicCardTypes.Artifact] }
                when row is ("Darksteel", "112", IngotLegacy) or ("Commander 2011", "245", IngotLegacy)
                => "Indestructible" + IngotMana,
            { Name: "Dimir Aqueduct", Rarity: "U", ManaCost: "", Types: [MagicCardTypes.Land] }
                when row is ("Commander 2016", "290", DimirEntryTypo)
                => DimirEntryTypo.Replace("Aqueduct enter the battlefield", "Aqueduct enters the battlefield", StringComparison.Ordinal),
            { Name: "Dive Down", Rarity: "C", ManaCost: "{U}", Types: [MagicCardTypes.Instant] }
                when row is ("Ixalan", "53", "Target creature you control gets +0/+3 until end of turn. ")
                => "Target creature you control gets +0/+3 and gains hexproof until end of turn.",
            { Name: "Encroaching Wastes", Rarity: "U", ManaCost: "", Types: [MagicCardTypes.Land] }
                when row is ("Magic 2014", "227", WastesActivation)
                => WastesActivation.Replace("{T}: Sacrifice", "{T}, Sacrifice", StringComparison.Ordinal),
            { Name: "Exotic Orchard", Rarity: "R", ManaCost: "", Types: [MagicCardTypes.Land] }
                when row is ("Conspiracy: Take the Crown", "219", "{T}: Add one mana of any color that a land an opponent control could produce.")
                    or ("Planechase Anthology", "117", "{T}: Add one mana of any color that a land an opponent controls could product.")
                => OpponentLandManaSources.Modern,
            { Name: "Ghostly Prison", Rarity: "U", ManaCost: "{2}{W}", Types: [MagicCardTypes.Enchantment] }
                when row is ("Conspiracy: Take the Crown", "86", PrisonTax + "attack you.")
                => PrisonText,
            { Name: "Go for the Throat", Rarity: "U", ManaCost: "{1}{B}", Types: [MagicCardTypes.Instant] }
                when row is ("Commander 2017", "114", "Destroy target nonartifact creatures.")
                => "Destroy target nonartifact creature.",
            { Name: "Kill Shot", Rarity: "C", ManaCost: "{2}{W}", Types: [MagicCardTypes.Instant] }
                when row is ("Conspiracy: Take the Crown", "94", "Destroy target attacking creatures.")
                => "Destroy target attacking creature.",
            { Name: "Kindled Fury", Rarity: "C", ManaCost: "{R}", Types: [MagicCardTypes.Instant] }
                when row is ("Hour of Devastation", "101", "Target creature gets +1/+0 and gains first strile until end of turn.")
                => "Target creature gets +1/+0 and gains first strike until end of turn.",
            { Name: "Mighty Leap", Rarity: "C", ManaCost: "{1}{W}", Types: [MagicCardTypes.Instant] }
                when row is ("Oath of the Gatewatch", "28", "Target creature gets +2/+2 and gain flying until end of turn.")
                => "Target creature gets +2/+2 and gains flying until end of turn.",
            { Name: "Opulent Palace", Rarity: "U", ManaCost: "", Types: [MagicCardTypes.Land] }
                when row is ("Commander 2017", "267", "Opulant Palace enters the battlefield tapped.${T}: Add {B}, {G}, or {U}.")
                => "Opulent Palace enters the battlefield tapped.${T}: Add {B}, {G}, or {U}.",
            { Name: "Overrun", Rarity: "U", ManaCost: "{2}{G}{G}{G}", Types: [MagicCardTypes.Sorcery] }
                when row is ("Conspiracy: Take the Crown", "189", "Creatures you control gets +3/+3 and gain trample until end of turn.")
                => "Creatures you control get +3/+3 and gain trample until end of turn.",
            { Name: "Path to Exile", Rarity: "U", ManaCost: "{W}", Types: [MagicCardTypes.Instant] }
                when row is ("Modern Masters 2017", "17", PathTypo) or ("Commander Anthology", "19", PathTypo)
                => PathToExileRecipe.LongText,
            { Name: "Rakdos Carnarium", Rarity: "C", ManaCost: "", Types: [MagicCardTypes.Land] }
                when row is ("Commander 2017", "270", RakdosEntry + "${T: Add {B}{R}.")
                => RakdosEntry + "${T}: Add {B}{R}.",
            { Name: "Bloodthirsty Blade", Rarity: "U", ManaCost: "{2}", Types: [MagicCardTypes.Artifact, "Equipment"] }
                when row is ("Commander 2019", "53", "Equipped creature gets +2/+0 and is goaded.${1}: Attach Bloodthirsty Blade to target creature an opponent controls. Active this ability only any time you could cast a sorcery.")
                => "Equipped creature gets +2/+0 and is goaded.${1}: Attach Bloodthirsty Blade to target creature an opponent controls. Activate this ability only any time you could cast a sorcery.",
            { Name: "Read the Bones", Rarity: "C", ManaCost: "{2}{B}", Types: [MagicCardTypes.Sorcery] }
                when row is ("Commander 2017", "122", "Srcy 2, then draw two cards. You lose 2 life.")
                => "Scry 2, then draw two cards. You lose 2 life.",
            { Name: "Shimmering Grotto", Rarity: "C", ManaCost: "", Types: [MagicCardTypes.Land] }
                when row is ("Conspiracy: Take the Crown", "221", "{T} Add {C}.${1}, {T}: Add one mana of any color.")
                => "{T}: Add {C}.${1}, {T}: Add one mana of any color.",
            { Name: "Sunpetal Grove", Rarity: "R", ManaCost: "", Types: [MagicCardTypes.Land] }
                when row is ("Commander 2016", "329", SunpetalEntryTypo)
                => SunpetalEntryTypo.Replace("control and Forest", "control a Forest", StringComparison.Ordinal),
            { Name: "Shock", Rarity: "C", ManaCost: "{R}", Types: [MagicCardTypes.Instant] }
                when row is ("Aether Revolt", "98", "Deal 2 damage to any target.")
                => "Shock deals 2 damage to any target.",
            { Name: "Make a Stand", Rarity: "U", ManaCost: "{2}{W}", Types: [MagicCardTypes.Instant] }
                when row is ("Oath of the Gatewatch", "26", "Creature you control get +1/+0 and gain indestructible until end of turn. (Damage and effects that say \"destroy\" don't destroy them.)")
                => "Creatures you control get +1/+0 and gain indestructible until end of turn.",
            { Name: "Open Fire", Rarity: "C", ManaCost: "{2}{R}", Types: [MagicCardTypes.Instant] }
                when row is ("Hour of Devastation", "105", "Open Fire does 3 damage to any target.")
                => "Open Fire deals 3 damage to any target.",
            { Name: "Ranger's Guile", Rarity: "C", ManaCost: "{G}", Types: [MagicCardTypes.Instant] }
                when row is ("Magic 2014", "191", "Target creature gets +1/+1 and gains hexproof until end of turn.")
                => "Target creature you control gets +1/+1 and gains hexproof until end of turn.",
            { Name: "Spatial Contortion", Rarity: "U", ManaCost: "{1}{C}", Types: [MagicCardTypes.Instant] }
                when row is ("Commander Masters", "809", "({C} represents colorless mana.)$Target creature gets +3/-3 until end of turn.")
                => "Target creature gets +3/-3 until end of turn.",
            { Name: "Terramorphic Expanse", Rarity: "C", ManaCost: "", Types: [MagicCardTypes.Land] }
                when row is ("Planechase Anthology", "129", "{T}, Sacrifice Terramophic Expanse" + TerramorphicSearch)
                => "{T}, Sacrifice Terramorphic Expanse" + TerramorphicSearch,
            { Name: "Transguild Promenade", Rarity: "C", ManaCost: "", Types: [MagicCardTypes.Land] }
                when row is ("Commander 2016", "334", PromenadeEntryTypo) or ("Commander Anthology", "280", PromenadeEntryTypo)
                => PromenadeEntryTypo.Replace("Promendade", "Promenade", StringComparison.Ordinal),
            { Name: "Unknown Shores", Rarity: "C", ManaCost: "", Types: [MagicCardTypes.Land] }
                when row is ("Oath of the Gatewatch", "181", "{T}: Add {C}. ({C} represents colorless mana.)${1}, {T}: Add one mana of any color.")
                => "{T}: Add {C}.${1}, {T}: Add one mana of any color.",
            { Name: "Wayfarer's Bauble", Rarity: "C", ManaCost: "{1}", Types: [MagicCardTypes.Artifact] }
                when row is ("Commander 2017", "230", "{2}, Sacrifice Wayfarer's Bauble" + BaubleSearch)
                => "{2}, {T}, Sacrifice Wayfarer's Bauble" + BaubleSearch,
            { Name: "Windswept Heath", Rarity: "R", ManaCost: "", Types: [MagicCardTypes.Land] }
                when row is ("Judge Promo", "46", HeathTypo)
                => HeathTypo.Replace("Forest oe Plains", "Forest or Plains", StringComparison.Ordinal),
            _ => null,
        };
    }
}
