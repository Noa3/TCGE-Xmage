// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using System.Globalization;
using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>Whole creatures with a single mandatory battlefield target on entry.</summary>
internal static class EntryCreatureAdjustmentRecipe
{
    private const string CounterSuffix = ":entry_target_counter", StatsSuffix = ":entry_target_stats";
    private const string PreventBlockSuffix = ":entry_target_prevent_block", PreventBlockText = "can't block this turn";
    private const string FreezeSuffix = ":entry_target_freeze", StunSuffix = ":entry_target_stun";
    private const string DamageSuffix = ":entry_target_creature_damage";
    private const string UntapSuffix = ":entry_target_untap";
    private const string OpponentTap = ", tap target creature an opponent controls";
    private const string UntilEndOfTurn = "until end of turn";
    private static readonly EntryPermanentTargetSpec AnyCreature = new("creature"), OwnCreature = new("creature you control"),
        OpposingCreature = new("creature an opponent controls"), OwnArtifactOrCreature = new("artifact or creature you control");

    private enum Wording { Legacy, Short, ThisCreature, TPol }
    private enum FreezeWording { ThatCreature, DoubleSpaceThatCreature, DoubleSpaceIt }
    private enum Domain { Any, Own, Opposing, OwnOtherCreature, OwnArtifactOrCreature }
    private enum TapFollowUp { None, SkipNextUntap, OneStun, TwoStun }
    private sealed record Printing(string Set, string Number, Wording Entry = Wording.Legacy,
        FreezeWording Freeze = FreezeWording.ThatCreature, bool FlashReminder = false, string? Subtype = null);
    private sealed record StatDelta(int Power, int Toughness)
    {
        private static string Signed(int amount) => amount.ToString("+0;-0;+0", CultureInfo.InvariantCulture);
        internal string Text => $"gets {Signed(Power)}/{Signed(Toughness)} {UntilEndOfTurn}";
    }

    private sealed record Program(string Subtype, int Power, int Toughness, int Generic, MagicColors Color,
        Printing[] Printings, Domain TargetDomain = Domain.Any, StatDelta? Delta = null, bool PreventBlock = false,
        int Colored = 1, bool Artifact = false, bool Legendary = false, TapFollowUp Tap = TapFollowUp.None, int Damage = 0,
        bool Untap = false, bool Flash = false, string? Keyword = null, string? TargetSubtype = null, bool WithoutFlying = false,
        string CounterKind = MagicCounters.PlusOnePlusOne, int CounterCount = 1)
    {
        internal string Cost => (Generic == 0 ? "" : "{" + Generic.ToString(CultureInfo.InvariantCulture) + "}")
            + (Colored == 0 ? "" : string.Concat(Enumerable.Repeat(Color switch
            {
                MagicColors.White => "{W}", MagicColors.Blue => "{U}", MagicColors.Black => "{B}",
                MagicColors.Red => "{R}", MagicColors.Green => "{G}",
                _ => throw new InvalidOperationException("Unexpected mana color in the entry creature recipe."),
            }, Colored)));
        internal EntryPermanentTargetSpec Target { get; } = (TargetSubtype, WithoutFlying) switch
        {
            ({ } subtype, false) => new(subtype + " you control", controlledSubtype: subtype),
            (null, true) => new("creature you control without flying", withoutFlying: true),
            _ => TargetDomain switch
            {
                Domain.Own or Domain.OwnOtherCreature => OwnCreature,
                Domain.OwnArtifactOrCreature => OwnArtifactOrCreature,
                Domain.Opposing => OpposingCreature,
                _ => AnyCreature,
            },
        };
        internal bool Another => TargetDomain == Domain.OwnOtherCreature;
        internal IReadOnlyList<string> Keywords { get; } = Flash ? [MagicKeywords.Flash] : Keyword is { } keyword ? [keyword] : [];
        // Preserve the registered identities used by the existing trigger snapshots.
        internal string Suffix => Tap switch
        {
            TapFollowUp.SkipNextUntap => FreezeSuffix,
            TapFollowUp.OneStun or TapFollowUp.TwoStun => StunSuffix,
            _ when Untap => UntapSuffix,
            _ when Damage > 0 => DamageSuffix,
            _ => PreventBlock ? PreventBlockSuffix : Delta is null ? CounterSuffix : StatsSuffix,
        };

        private int StunCount => Tap == TapFollowUp.TwoStun ? 2 : 1;

        internal IEffect[] BuildEffects() => Tap switch
        {
            TapFollowUp.SkipNextUntap => [new TapTargetEffect(), new SkipTargetsNextUntapEffect()],
            TapFollowUp.OneStun or TapFollowUp.TwoStun => [new TapTargetEffect(), new AddCounterEffect(MagicRules.StunCounter, StunCount)],
            _ when Untap => [new UntapTargetEffect(Another)],
            _ when Damage > 0 => [new DamageTargetEffect(Damage)],
            _ when PreventBlock => [new CannotBlockUntilEndOfTurnEffect()],
            _ when Delta is { } delta => [new ModifyStatsEffect(delta.Power, delta.Toughness, UntilEndOfTurn)],
            _ when CounterCount > 1 => [new EntryCounterBatchEffect(CounterKind, CounterCount)],
            _ => [new AddCounterEffect(CounterKind)],
        };

        internal bool MatchesEffects(IReadOnlyList<IEffect> effects) => Tap switch
        {
            TapFollowUp.SkipNextUntap => effects is [TapTargetEffect, SkipTargetsNextUntapEffect],
            TapFollowUp.OneStun or TapFollowUp.TwoStun =>
                effects is [TapTargetEffect, AddCounterEffect { CounterType: MagicRules.StunCounter, Count: var count }] && count == StunCount,
            _ when Untap => effects is [UntapTargetEffect untap] && untap.Another == Another,
            _ when Damage > 0 => effects is [DamageTargetEffect { Amount: StaticValue { Value: var amount },
                Preventable: true, SourceName: "{this}", UnpreventableAtX: null, BoundSourceColors: null }] && amount == Damage,
            _ when PreventBlock => effects is [CannotBlockUntilEndOfTurnEffect],
            _ when Delta is { } delta => effects is [ModifyStatsEffect { DurationText: UntilEndOfTurn } stats]
                && stats.Power == delta.Power && stats.Toughness == delta.Toughness,
            _ when CounterCount > 1 => effects is [EntryCounterBatchEffect batch] && batch.Kind == CounterKind && batch.Count == CounterCount,
            _ => effects is [AddCounterEffect { Count: 1 } counter] && counter.CounterType == CounterKind,
        };

        private string Text(string name, Printing printing) => (Flash ? printing.FlashReminder
            ? "Flash (You may cast this spell any time you could cast an instant.)$" : "Flash$"
            : Keyword is { } keyword ? char.ToUpperInvariant(keyword[0]) + keyword[1..] + "$" : "") + (printing.Entry switch
        {
            Wording.ThisCreature => "When this creature enters",
            Wording.Short => $"When {name} enters",
            Wording.TPol => "When T'Pol enters",
            _ => $"When {name} enters the battlefield",
        }) + (Tap switch
        {
            TapFollowUp.SkipNextUntap => OpponentTap + (printing.Freeze switch
            {
                FreezeWording.DoubleSpaceIt => ". It",          // the row's two spaces are folded by XmageCardText.Clean
                FreezeWording.DoubleSpaceThatCreature => ". That creature",
                _ => ". That creature",
            }) + " doesn't untap during its controller's next untap step.",
            TapFollowUp.OneStun => OpponentTap + " and put a stun counter on it.",
            TapFollowUp.TwoStun => OpponentTap + " and put two stun counters on it.",
            _ when Untap => $", untap {(Another ? "another " : "")}target {Target.Subject}.",
            _ when Damage > 0 => $", it deals {Damage.ToString(CultureInfo.InvariantCulture)} damage to target {Target.Subject}.",
            _ when PreventBlock => $", target {Target.Subject} {PreventBlockText}.",
            _ when Delta is { } delta => $", target {Target.Subject} {delta.Text}.",
            _ => $", put {(CounterCount == 1 ? "a" : "three")} {CounterKind} counter{(CounterCount == 1 ? "" : "s")}"
                + $" on {(Another ? "another " : "")}target {Target.Subject}.",
        });

        private bool MatchesTypes(IReadOnlyList<string> types, string subtype) =>
            Artifact ? types is [MagicCardTypes.Artifact, MagicCardTypes.Creature, var artifactSubtype] && artifactSubtype == subtype
            : Legendary ? types is ["Legendary", MagicCardTypes.Creature, var legendarySubtype] && legendarySubtype == subtype
            : types is [MagicCardTypes.Creature, var creatureSubtype] && creatureSubtype == subtype;

        internal bool Matches(string name, string set, string number, string? cost, IReadOnlyList<string> types, string text) =>
            cost == Cost && Printings.Any(printing => printing.Set == set && printing.Number == number
                && MatchesTypes(types, printing.Subtype ?? Subtype) && text == Text(name, printing));

        internal bool MatchesTriggerText(string name, string text) => Printings.Any(printing => text == Text(name, printing));

        internal bool MatchesCost(MagicMana.ManaCost cost, int generic) =>
            cost.Value == generic && cost.Colors.Count == Colored && cost.Colors.All(color => color == Color);
    }

    private static readonly IReadOnlyDictionary<string, Program> Programs = new Dictionary<string, Program>(StringComparer.Ordinal)
    {
        ["Backup Agent"] = new("Human Citizen", 1, 1, 1, MagicColors.White, [new("Streets of New Capenna", "2")]),
        ["Bond Beetle"] = new("Insect", 0, 1, 0, MagicColors.Green, [new("Magic 2013", "161")]),
        ["Dauntless Survivor"] = new("Human Warrior", 1, 1, 1, MagicColors.Green, [new("Zendikar Rising", "184")]),
        ["Ironpaw Aspirant"] = new("Cat Warrior", 1, 2, 1, MagicColors.White, [new("The Lost Caverns of Ixalan", "18")]),
        ["Ironshell Beetle"] = new("Insect", 1, 1, 1, MagicColors.Green,
            [new("Judgment", "121"), new("Guilds of Ravnica", "134"), new("Jumpstart", "405"), new("Jumpstart 2022", "679")]),
        ["Jeong Jeong's Deserters"] = new("Human Rebel Ally", 1, 2, 1, MagicColors.White,
            [new("Avatar: The Last Airbender", "25", Wording.ThisCreature)]),
        ["Kujar Seedsculptor"] = new("Elf Druid", 1, 2, 1, MagicColors.Green,
            [new("Kaladesh", "159"), new("Jumpstart 2022", "685"), new("Foundations Jumpstart", "682", Wording.Short)], TargetDomain: Domain.Own),
        ["Satyr Grovedancer"] = new("Satyr Shaman", 1, 1, 1, MagicColors.Green, [new("Journey into Nyx", "139")]),
        ["Teyo's Lightshield"] = new("Illusion", 0, 3, 2, MagicColors.White, [new("War of the Spark", "33")], TargetDomain: Domain.Own),
        ["Timberland Guide"] = new("Human Scout", 1, 1, 1, MagicColors.Green,
            [new("Avacyn Restored", "197"), new("Innistrad: Midnight Hunt", "202")]),
        ["Aeronaut Cavalry"] = new("Human Soldier", 3, 4, 4, MagicColors.White, [new("The Brothers' War", "1")],
            Domain.OwnOtherCreature, Keyword: MagicKeywords.Flying, TargetSubtype: "Soldier"),
        ["Baleful Ammit"] = new("Crocodile Demon", 4, 3, 2, MagicColors.Black, [new("Amonkhet", "79")],
            Domain.Own, Keyword: MagicKeywords.Lifelink, CounterKind: MagicCounters.MinusOneMinusOne),
        ["Crocodile of the Crossing"] = new("Crocodile", 5, 4, 3, MagicColors.Green, [new("Amonkhet", "162")],
            Domain.Own, Keyword: MagicKeywords.Haste, CounterKind: MagicCounters.MinusOneMinusOne),
        ["Guardian Gladewalker"] = new("Shapeshifter", 1, 1, 1, MagicColors.Green, [new("Kaldheim", "174")], Keyword: MagicKeywords.Changeling),
        ["Iron Bully"] = new("Golem", 1, 1, 3, MagicColors.Colorless,
            [new("War of the Spark", "240"), new("Double Masters", "262"), new("Jumpstart 2022", "778")],
            Colored: 0, Artifact: true, Keyword: MagicKeywords.Menace),
        ["Jade Bearer"] = new("Merfolk Shaman", 1, 1, 0, MagicColors.Green, [new("Rivals of Ixalan", "134")],
            Domain.OwnOtherCreature, TargetSubtype: "Merfolk"),
        ["Jade Guardian"] = new("Merfolk Shaman", 2, 2, 3, MagicColors.Green, [new("Ixalan", "194")],
            Domain.Own, Keyword: MagicKeywords.Hexproof, TargetSubtype: "Merfolk"),
        ["Keen-Eyed Raven"] = new("Bird", 2, 2, 2, MagicColors.White, [new("Assassin's Creed", "279")],
            Domain.OwnOtherCreature, Keyword: MagicKeywords.Flying),
        ["Ornery Kudu"] = new("Antelope", 3, 4, 2, MagicColors.Green, [new("Amonkhet", "178")], Domain.Own,
            CounterKind: MagicCounters.MinusOneMinusOne),
        ["Pileated Provisioner"] = new("Bird Scout", 3, 4, 4, MagicColors.White, [new("Bloomburrow", "25", Wording.Short)],
            Domain.Own, Keyword: MagicKeywords.Flying, WithoutFlying: true),
        ["Sanguine Glorifier"] = new("Vampire Cleric", 3, 3, 3, MagicColors.White, [new("Rivals of Ixalan", "20")],
            Domain.OwnOtherCreature, TargetSubtype: "Vampire"),
        ["Skinrender"] = new("Zombie", 3, 3, 2, MagicColors.Black,
            [new("Scars of Mirrodin", "78"), new("WPN Gateway", "63", Subtype: "Phyrexian Zombie"),
                new("Lorwyn Eclipsed Commander", "86", Wording.ThisCreature, Subtype: "Phyrexian Zombie")],
            Colored: 2, CounterKind: MagicCounters.MinusOneMinusOne, CounterCount: 3),
        ["Sterling Supplier"] = new("Bird Soldier", 3, 4, 4, MagicColors.White, [new("Outlaws of Thunder Junction", "33")],
            Domain.OwnOtherCreature, Keyword: MagicKeywords.Flying),
        ["Stromkirk Mentor"] = new("Vampire Soldier", 4, 2, 3, MagicColors.Black, [new("Shadows over Innistrad", "137")],
            Domain.OwnOtherCreature, TargetSubtype: "Vampire"),
        ["Supply-Line Cranes"] = new("Bird", 2, 4, 3, MagicColors.White, [new("Journey into Nyx", "28")],
            Colored: 2, Keyword: MagicKeywords.Flying),
        ["Virtuous Variant"] = new("Spider Human Hero", 1, 2, 2, MagicColors.White,
            [new("Marvel Super Heroes Commander", "758", Wording.ThisCreature)], Domain.Own, Keyword: MagicKeywords.Flying),

        ["Blister Beetle"] = new("Insect", 1, 1, 1, MagicColors.Black, [new("Shards of Alara", "66")], Delta: new(-1, -1)),
        ["Daybreak Charger"] = new("Unicorn", 3, 1, 1, MagicColors.White,
            [new("Core Set 2021", "14"), new("Jumpstart 2022", "172")], Delta: new(2, 0)),
        ["Farbog Boneflinger"] = new("Zombie", 2, 2, 4, MagicColors.Black,
            [new("Dark Ascension", "61"), new("Conspiracy: Take the Crown", "134")], Delta: new(-2, -2)),
        ["Guardian of Pilgrims"] = new("Spirit Cleric", 2, 2, 1, MagicColors.White, [new("Eldritch Moon", "30")], Delta: new(1, 1)),
        ["Haazda Officer"] = new("Human Soldier", 3, 2, 2, MagicColors.White,
            [new("Ravnica Allegiance", "10"), new("Core Set 2020", "305")], TargetDomain: Domain.Own, Delta: new(1, 1)),
        ["Jadecraft Artisan"] = new("Merfolk Shaman", 3, 3, 3, MagicColors.Green, [new("Rivals of Ixalan", "135")], Delta: new(2, 2)),
        ["Kinsbaile Skirmisher"] = new("Kithkin Soldier", 2, 2, 1, MagicColors.White,
            [new("Lorwyn", "24"), new("Duel Decks: Elspeth vs. Kiora", "15"), new("Magic 2015", "16")], Delta: new(1, 1)),
        ["Rubblebelt Boar"] = new("Boar", 3, 3, 3, MagicColors.Red, [new("Guilds of Ravnica", "114")], Delta: new(2, 0)),
        ["Tenth District Guard"] = new("Human Soldier", 2, 2, 1, MagicColors.White, [new("Guilds of Ravnica", "29")], Delta: new(0, 1)),
        ["Vulshok Heartstoker"] = new("Human Shaman", 2, 2, 2, MagicColors.Red, [new("Scars of Mirrodin", "107")], Delta: new(2, 0)),
        ["Yeva's Forcemage"] = new("Elf Shaman", 2, 2, 2, MagicColors.Green,
            [new("Magic 2013", "198"), new("Magic Origins", "208")], Delta: new(2, 2)),
        ["Eyeblight Assassin"] = new("Elf Assassin", 2, 2, 2, MagicColors.Black,
            [new("Magic Origins", "95"), new("Battlebond", "143"), new("Commander Legends", "123"), new("Jumpstart: Historic Horizons", "325")],
            TargetDomain: Domain.Opposing, Delta: new(-1, -1)),

        ["Crossway Vampire"] = new("Vampire", 3, 2, 1, MagicColors.Red,
            [new("Innistrad", "135")], PreventBlock: true, Colored: 2),
        ["Goblin Shortcutter"] = new("Goblin Scout", 2, 1, 1, MagicColors.Red,
            [new("Zendikar", "128"), new("Magic 2014", "142"), new("Jumpstart", "330")], PreventBlock: true),
        ["Unstoppable Ogre"] = new("Ogre Warrior", 4, 1, 2, MagicColors.Red,
            [new("Kamigawa: Neon Dynasty", "169"), new("Foundations Jumpstart", "609", Wording.Short)], PreventBlock: true, Artifact: true),

        ["Frost Lynx"] = new("Elemental Cat", 2, 2, 2, MagicColors.Blue,
            [new("Magic 2015", "55", Freeze: FreezeWording.DoubleSpaceIt), new("Battlebond", "118"),
                new("Core Set 2020", "62"), new("Ikoria: Lair of Behemoths", "51")],
            TargetDomain: Domain.Opposing, Tap: TapFollowUp.SkipNextUntap),
        ["Kor Hookmaster"] = new("Kor Soldier", 2, 2, 2, MagicColors.White,
            [new("Zendikar", "20"), new("Duel Decks: Elspeth vs. Tezzeret", "12"), new("Duel Decks: Speed vs. Cunning", "52"),
                new("Eternal Masters", "18"), new("Modern Masters 2017", "10")], TargetDomain: Domain.Opposing, Tap: TapFollowUp.SkipNextUntap),
        ["Watertrap Weaver"] = new("Merfolk Wizard", 2, 2, 2, MagicColors.Blue,
            [new("Ixalan", "87", Freeze: FreezeWording.DoubleSpaceThatCreature), new("Jumpstart 2022", "370")],
            TargetDomain: Domain.Opposing, Tap: TapFollowUp.SkipNextUntap),
        ["Alchemax Slayer-Bots"] = new("Robot Villain", 2, 2, 2, MagicColors.Blue,
            [new("Marvel's Spider-Man Eternal", "5", Wording.ThisCreature)], TargetDomain: Domain.Opposing,
            Artifact: true, Tap: TapFollowUp.OneStun),
        ["Rowdy Snowballers"] = new("Human Peasant Ally", 2, 2, 2, MagicColors.Blue,
            [new("Avatar: The Last Airbender", "68", Wording.ThisCreature)], TargetDomain: Domain.Opposing, Tap: TapFollowUp.OneStun),
        ["Shipwreck Patrol"] = new("Merfolk Warrior", 3, 3, 3, MagicColors.Blue,
            [new("Marvel Super Heroes Commander", "638", Wording.ThisCreature)], TargetDomain: Domain.Opposing, Tap: TapFollowUp.OneStun),
        ["T'Pol, Vulcan Representative"] = new("Vulcan Scientist", 4, 3, 4, MagicColors.Blue,
            [new("Star Trek Commander", "151", Wording.TPol)], TargetDomain: Domain.Opposing, Legendary: true, Tap: TapFollowUp.TwoStun),

        ["Corrupt Eunuchs"] = new("Human Advisor", 2, 2, 3, MagicColors.Red,
            [new("Masters Edition III", "92"), new("Portal Three Kingdoms", "106")], Damage: 2),
        ["Fire Imp"] = new("Imp", 2, 1, 2, MagicColors.Red,
            [new("Masters Edition IV", "113"), new("Portal", "131")], Damage: 2),
        ["Flametongue Kavu"] = new("Kavu", 4, 2, 3, MagicColors.Red,
            [new("Planeshift", "60"), new("Duel Decks: Jace vs. Chandra", "42"), new("Planechase", "54"),
                new("Commander 2011", "123"), new("Commander 2014", "176"), new("Duel Decks Anthology: Jace vs. Chandra", "42"),
                new("Vintage Masters", "160"), new("Archenemy: Nicol Bolas", "48"), new("Jumpstart", "319"),
                new("Game Night: Free-for-All", "78"), new("Friday Night Magic", "58")], Damage: 4),
        ["Goblin Commando"] = new("Goblin", 2, 2, 4, MagicColors.Red,
            [new("Starter 1999", "100"), new("Vintage Masters", "164"), new("Jumpstart", "325")], Damage: 2),
        ["Whiptail Moloch"] = new("Lizard", 6, 3, 4, MagicColors.Red,
            [new("Dissension", "79")], TargetDomain: Domain.Own, Damage: 3),

        ["Breaching Hippocamp"] = new("Horse Fish", 3, 2, 3, MagicColors.Blue,
            [new("Theros", "43", FlashReminder: true), new("Jumpstart: Historic Horizons", "170"),
                new("Foundations Jumpstart", "290", Wording.Short)], TargetDomain: Domain.OwnOtherCreature, Untap: true, Flash: true),
        ["Sparring Mummy"] = new("Zombie", 3, 3, 3, MagicColors.White,
            [new("Amonkhet", "29"), new("Archenemy: Nicol Bolas", "107"), new("Battlebond", "108")], Untap: true),
        ["Hyrax Tower Scout"] = new("Human Scout", 3, 3, 2, MagicColors.Green, [new("Theros Beyond Death", "173")], Untap: true),
        ["Corridor Monitor"] = new("Construct", 1, 4, 1, MagicColors.Blue,
            [new("Throne of Eldraine", "41"), new("Double Masters", "46")], TargetDomain: Domain.OwnArtifactOrCreature,
            Artifact: true, Untap: true),
    };

    internal static bool Knows(string name) => Programs.ContainsKey(name);

    internal static bool HasDamage(string name) => Programs.TryGetValue(name, out var program) && program.Damage > 0;

    internal static string? DamageSource(ICardAbility? ability) => ability is not null && HasDamage(ability.Name) ? Source(ability) : null;
    internal static bool IsUntap(ICardAbility ability) => ability.Effects is [UntapTargetEffect] && Source(ability) is not null;
    internal static bool ExcludesSource(ICardAbility ability) => Programs.TryGetValue(ability.Name, out var program)
        && program.Another && Source(ability) is not null;

    private static Program? Match(CardDefinition card) => Programs.TryGetValue(card.Name, out var program)
        && card.RulesText == card.OracleText
        && card.Keywords.SequenceEqual(program.Keywords)
        && card.Stats is { Power: var power, Toughness: var toughness, Extra.Count: 0 }
        && power == program.Power && toughness == program.Toughness
        && program.Matches(card.Name, card.SetCode, card.CollectorNumber, card.PrintedManaCost, card.Types, card.OracleText) ? program : null;

    internal static OracleInterpreter.Result Read(XmageCard card, string text)
    {
        if (!Programs.TryGetValue(card.Name, out var program) || card.Loyalty is not null
            || card.Power != program.Power.ToString(CultureInfo.InvariantCulture)
            || card.Toughness != program.Toughness.ToString(CultureInfo.InvariantCulture)
            || !program.Matches(card.Name, card.SetName, card.CollectorNumber, card.ManaCost,
                XmageLegacyOracleCorrections.ReadTypes(card, card.Types), text))
            return new([], [card.OracleText], []);
        return new([new TriggeredAbility(card.Id + program.Suffix, card.Name, TriggerType.OnEnterBattlefield, [],
            [program.Target], program.BuildEffects(), text)], [], program.Keywords);
    }

    internal static string? Source(ICardAbility? ability) => ability is TriggeredAbility
        { Trigger: TriggerType.OnEnterBattlefield, NeedsOnBattlefield: true, Step: "", Costs.Count: 0, Conditions.Count: 0,
            Targets: [var target] }
        && Programs.TryGetValue(ability.Name, out var program) && ability.Id.EndsWith(program.Suffix, StringComparison.Ordinal)
        && ReferenceEquals(target, program.Target) && program.MatchesEffects(ability.Effects)
        && program.MatchesTriggerText(ability.Name, ability.Text) ? ability.Id[..^program.Suffix.Length] : null;

    internal static bool Supports(CardDefinition card, TriggeredAbility ability) => Source(ability) == card.Id
        && Match(card) is not null && ability.Name == card.Name && ability.Text == card.OracleText;

    internal static bool Accept(MagicCardPool pool, CardDefinition card) => Match(card) is { } program
        && program.MatchesCost(pool.GetManaCost(card), program.Generic)
        && pool.GetTargetSpecs(card).Count == 0 && pool.TargetsEntryOf(card.Id).Count == 0
        && pool.CostsEntryOf(card.Id) is [MagicManaCost { Cost: var legacyCost }]
        && program.MatchesCost(legacyCost, Math.Max(0, program.Generic - program.Colored))
        && MagicCardPool.StaticEffectsOf(card).Count == 0 && pool.SpellEntryOf(card.Id) is null
        && pool.GetAbilities(card) is [TriggeredAbility entry] && Supports(card, entry);
}

// A printed multi-counter instruction places its entire amount on the one target at once.
internal sealed class EntryCounterBatchEffect(string kind, int count) : EffectComponent
{
    internal string Kind { get; } = kind;
    internal int Count { get; } = count;
    public override string Id => $"entry_counter_batch:{Kind}:{Count}";
    public override string Describe() => $"put {Count} {Kind} counters on the target";

    public override void Resolve(EffectContext context)
    {
        if (context.TargetOrNull(0) is not { } target) return;
        context.Runtime.AddCounter(target.Id, Kind, Count);
        context.Log($"Put {Count} {Kind} counters on {MagicCardNames.Name(context, target)}.");
    }
}
