// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

internal static class AlphaRegenerationRecipe
{
    private const string Edition = "Limited Edition Alpha";
    private const string Defender = "Defender (This creature can't attack.)";
    private const string Flying = "Flying (This creature can't be blocked except by creatures with flying or reach.)";
    private const string Reminder = " (The next time this creature would be destroyed this turn, it isn't. Instead tap it, remove all damage from it, and remove it from combat.)";

    private sealed record Printing(string Name, string Id, string Collector, int Generic, int Power, int Toughness,
        string Subtype, (string Keyword, string Text)? Trait = null, MagicColors? CastColor = MagicColors.Black,
        bool Artifact = false, bool IncludesReminder = true, MagicColors? ActivationColor = null, string? StaticText = null,
        string? Rarity = null)
    {
        internal string Price => Mana.Describe();
        internal MagicColors? RegenerationColor => ActivationColor ?? CastColor;
        internal string ActivationText => (RegenerationColor is { } symbol ? $"{{{symbol.Letter()}}}" : "{1}")
            + $": Regenerate {Name}." + (IncludesReminder ? Reminder : string.Empty);
        internal string Oracle => string.Concat(Trait is { } trait ? trait.Text + "$" : null,
            StaticText is not null ? StaticText + "$" : null, ActivationText);
        internal IReadOnlyList<string> Keywords => Trait is { } trait ? [trait.Keyword] : [];
        internal MagicMana.ManaCost Mana => new(Generic, CastColor is { } symbol ? [symbol] : []);
        internal IReadOnlyList<string> Types => Artifact ? [MagicCardTypes.Artifact, MagicCardTypes.Creature, Subtype]
            : [MagicCardTypes.Creature, Subtype];
    }

    // Use the bundled catalogue's original collector slots, not modern set numbering.
    private static Printing? Find(string name, string? edition) => edition == Edition ? name switch
    {
        "Drudge Skeletons" => Drudge,
        "Wall of Bone" => Wall,
        "Will-o'-the-Wisp" => Wisp,
        "Wall of Brambles" => Brambles,
        "Uthden Troll" => Troll,
        "Sedge Troll" => SedgeTroll,
        "Living Wall" => LivingWall,
        _ => null,
    } : edition is not null && Reprints.TryGetValue((name, edition), out var printing) ? printing : null;

    private static readonly Printing Drudge = new("Drudge Skeletons", "drudge-skeletons|limited-edition-alpha", "15", 1, 1, 1, "Skeleton");
    private static readonly Printing Wall = new("Wall of Bone", "wall-of-bone|limited-edition-alpha", "41", 2, 1, 4,
        "Skeleton Wall", (MagicKeywords.Defender, Defender));
    private static readonly Printing Wisp = new("Will-o'-the-Wisp", "will-o-the-wisp|limited-edition-alpha", "44", 0, 0, 1,
        "Spirit", (MagicKeywords.Flying, Flying));
    private static readonly Printing Brambles = new("Wall of Brambles", "wall-of-brambles|limited-edition-alpha", "132", 2, 2, 3,
        "Plant Wall", (MagicKeywords.Defender, Defender), MagicColors.Green, IncludesReminder: false);
    private static readonly Printing Troll = new("Uthden Troll", "uthden-troll|limited-edition-alpha", "181", 2, 2, 2,
        "Troll", CastColor: MagicColors.Red, IncludesReminder: false);
    // Physical LEA #172 is stored at legacy collector 173.
    private static readonly Printing SedgeTroll = new("Sedge Troll", "sedge-troll|limited-edition-alpha", "173", 2, 2, 2,
        "Troll", CastColor: MagicColors.Red, IncludesReminder: false, ActivationColor: MagicColors.Black,
        StaticText: "Sedge Troll gets +1/+1 as long as you control a Swamp.");
    private static readonly Printing LivingWall = new("Living Wall", "living-wall|limited-edition-alpha", "258", 4, 0, 6,
        "Wall", (MagicKeywords.Defender, Defender), CastColor: null, Artifact: true, IncludesReminder: false);

    private static readonly IReadOnlyDictionary<(string Name, string Edition), Printing> Reprints = BuildReprints();

    private static Dictionary<(string Name, string Edition), Printing> BuildReprints()
    {
        var result = new Dictionary<(string, string), Printing>();
        void Add(Printing template, string rarity, params (string Edition, string Slot)[] slots)
        {
            foreach (var (edition, slot) in slots)
                result.Add((template.Name, edition), template with
                {
                    Id = XmageCard.Slug(template.Name) + "|" + XmageCard.Slug(edition), Collector = slot, Rarity = rarity,
                });
        }

        Add(Drudge, "C", ("Limited Edition Beta", "15"), ("Unlimited Edition", "15"), ("Revised Edition", "15"),
            ("Fourth Edition", "17"), ("Fifth Edition", "19"), ("Classic Sixth Edition", "123"), ("Seventh Edition", "130"),
            ("Eighth Edition", "129"), ("Magic 2010", "95"), ("Duel Decks: Garruk vs. Liliana", "36"),
            ("Duel Decks Anthology: Garruk vs. Liliana", "36"), ("Starter 2000", "22"));
        Add(Drudge, "U", ("Ninth Edition", "126"), ("Tenth Edition", "139"));
        Add(Wall, "U", ("Limited Edition Beta", "41"), ("Unlimited Edition", "41"), ("Revised Edition", "42"),
            ("Fourth Edition", "52"), ("Fifth Edition", "65"), ("Seventh Edition", "169"), ("Magic 2010", "119"),
            ("Duel Decks: Garruk vs. Liliana", "41"), ("Duel Decks Anthology: Garruk vs. Liliana", "41"));
        Add(Wisp, "R", ("Limited Edition Beta", "44"), ("Unlimited Edition", "44"), ("Revised Edition", "45"),
            ("Fourth Edition", "55"), ("Ninth Edition", "169"));
        Add(Brambles, "U", ("Limited Edition Beta", "132"), ("Unlimited Edition", "132"), ("Revised Edition", "131"),
            ("Fourth Edition", "166"), ("Fifth Edition", "200"));
        Add(Troll, "U", ("Limited Edition Beta", "182"), ("Unlimited Edition", "181"), ("Revised Edition", "181"),
            ("Fourth Edition", "246"), ("Battle Royale Box Set", "92"));
        Add(Troll, "Special", ("Time Spiral Timeshifted", "71"));
        Add(SedgeTroll, "R", ("Limited Edition Beta", "174"), ("Unlimited Edition", "173"), ("Revised Edition", "173"),
            ("Masters Edition IV", "135"));
        Add(LivingWall, "U", ("Limited Edition Beta", "260"), ("Unlimited Edition", "259"), ("Revised Edition", "262"),
            ("Masters Edition IV", "212"));
        return result;
    }

    internal static bool IsCandidate(string name, string? edition) => Find(name, edition) is not null;

    private static bool Matches(Printing printing, string id, string? collector, string? rarity, string? mana, IReadOnlyList<string> types, string text) =>
        id == printing.Id && collector == printing.Collector && mana == printing.Price && text == printing.Oracle
        && (printing.Rarity is null || printing.Rarity == rarity)
        && types.SequenceEqual(printing.Types, StringComparer.Ordinal);

    private static Printing? Verified(CardDefinition card) => Find(card.Name, card.SetCode) is { } printing
        && Matches(printing, card.Id, card.CollectorNumber, card.Rarity, card.PrintedManaCost, card.Types, card.OracleText)
        && card.RulesText == printing.Oracle && card.ManaValue == printing.Generic
        && (printing.CastColor is { } symbol ? card.ManaColors is [var color] && color == symbol.ToString() : card.ManaColors.Count == 0)
        && card.Stats is { Extra.Count: 0 } && card.Stats.Power == printing.Power && card.Stats.Toughness == printing.Toughness
        && card.Keywords.SequenceEqual(printing.Keywords, StringComparer.Ordinal)
        ? printing : null;

    internal static OracleInterpreter.Result Read(XmageCard card) => Find(card.Name, card.SetName) is { } printing
        && Matches(printing, card.Id, card.CollectorNumber, card.Rarity, card.ManaCost, card.Types, card.OracleText)
        && card.Power == printing.Power.ToString(System.Globalization.CultureInfo.InvariantCulture)
        && card.Toughness == printing.Toughness.ToString(System.Globalization.CultureInfo.InvariantCulture)
        && card.Loyalty is null
        ? new([VariableEntryCreatureActivations.ReadAlphaRegeneration(printing.Id, printing.ActivationText, printing.RegenerationColor)], [],
            printing.Keywords)
        : new([], [card.OracleText], []);

    internal static ActivatedAbility? ReadSpell(CardDefinition card) => Verified(card) is { } printing
        ? new(printing.Id + ":spell", "Cast " + printing.Name, [new MagicManaCost(printing.Mana)], [], [], printing.Oracle)
        : null;

    internal static bool Accept(MagicCardPool pool, CardDefinition card) => Verified(card) is { } printing
        && pool.GetAbilities(card) is [ActivatedAbility activation]
        && VariableEntryCreatureActivations.MatchesAlphaRegeneration(activation, printing.RegenerationColor)
        && VariableEntryCreatureActivations.DefinitionId(activation) == printing.Id && activation.Text == printing.ActivationText
        && pool.GetTargetSpecs(card).Count == 0 && pool.TargetsEntryOf(card.Id).Count == 0
        && MagicCardPool.StaticEffectsOf(card).Count == 0 && IsPrice(pool.GetManaCost(card), printing)
        && pool.SpellEntryOf(card.Id) is ActivatedAbility
        {
            IsManaAbility: false, CanActivateOnSelf: true, Activation.Count: 0, Targets.Count: 0, Effects.Count: 0,
            Costs: [MagicManaCost { Cost: var cost }],
        } spell && spell.Id == printing.Id + ":spell" && spell.Text == printing.Oracle && IsPrice(cost, printing);

    private static bool IsPrice(MagicMana.ManaCost cost, Printing printing) =>
        cost.Value == printing.Generic && (printing.CastColor is { } symbol ? cost.Colors is [var paid] && paid == symbol : cost.Colors.Count == 0);

    // Sedge Troll's "+1/+1 as long as you control a Swamp" is read by the generic self-conditional static
    // (StaticCreatureGrants.ReadSelf) and applied with every other board-wide bonus; a second bonus here counted it twice.
}
