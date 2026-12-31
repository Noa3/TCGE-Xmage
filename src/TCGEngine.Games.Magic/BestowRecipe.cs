// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using System.Text.RegularExpressions;
using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

// Whole-printing bestow programs (CR 702.103). Sightless Brawler keeps its pinned program. Every other "Enchantment Creature"
// whose fields are exactly "Bestow {cost}" (with or without its reminder), "Enchanted creature gets +P/+T[ and has <keywords>]."
// and plain keyword lines of the creature itself ("Flying", "Flash") carries a program read from that text. Admission and cast
// validation both use the program; the bestowed Aura's bonus and keywords reach the host through AttachedAuraBonus and
// AuraAttachment.GrantsKeyword.
internal static partial class BestowRecipe
{
    internal const string Choice = "bestow";
    internal const string AbilitySuffix = ":bestow";
    internal static readonly IReadOnlyList<string> AuraTypes = Array.AsReadOnly(new[] { MagicCardTypes.Enchantment, "Aura" });
    private const string Reminder = " (If you cast this card for its bestow cost, it's an Aura spell with enchant creature. It becomes a creature again if it's not attached to a creature.)";

    internal sealed record Program(string Name, string Set, string Number, string TypeLine, int Power, int Toughness,
        string PrintedCost, MagicMana.ManaCost NormalCost, MagicMana.ManaCost AlternateCost, string[] Riders,
        AuraStatBonus AttachedStats, bool HostCannotAttackAlone)
    {
        /// <summary>The printed fields in order for a program read from text; null for the pinned program.</summary>
        internal string[]? Fields { get; init; }

        /// <summary>Keywords the bestowed Aura gives its host ("Enchanted creature gets +1/+1 and has lifelink.").</summary>
        internal IReadOnlyList<string> HostKeywords { get; init; } = [];

        /// <summary>The creature's own keyword lines ("Flying", "Double strike", "Flash").</summary>
        internal IReadOnlyList<string> OwnKeywords { get; init; } = [];

        /// <summary>The type list as printed (a lost subtype dash leaves several subtype words).</summary>
        internal IReadOnlyList<string>? Types { get; init; }
    }

    private static readonly Program[] Programs = [new("Sightless Brawler", "Journey into Nyx", "24",
        "Enchantment Creature - Human Warrior", 3, 2, "{1}{W}", new(1, [MagicColors.White]), new(4, [MagicColors.White]),
        ["Sightless Brawler can't attack alone.", "Enchanted creature gets +3/+2 and can't attack alone."], new(3, 2), true)];

    [GeneratedRegex(@"\ABestow (?<cost>(?:\{[0-9WUBRG]\})+)(?: \(If you cast this card for its bestow cost, it's an Aura spell with enchant creature\. It becomes a creature again if it's not attached to a creature\.\)| <i>\(If you cast this card for its bestow cost, it's an Aura spell with enchant creature\. It becomes a creature again if it's not attached to a creature\.\)</i>)?\z", RegexOptions.CultureInvariant)]
    private static partial Regex BestowField();

    [GeneratedRegex(@"\AEnchanted creature gets (?<p>\+\d{1,2})/(?<t>\+\d{1,2})(?: and has (?<kw>[a-z ,]+))?\.\z", RegexOptions.CultureInvariant)]
    private static partial Regex BonusField();

    // Keyword lines of the creature itself that need nothing from the bestow program (the loader reads them as keywords).
    private static readonly HashSet<string> OwnKeywordNames = new(StringComparer.Ordinal)
    {
        MagicKeywords.Flash, MagicKeywords.Flying, MagicKeywords.Reach, MagicKeywords.Vigilance, MagicKeywords.Haste,
        MagicKeywords.Trample, MagicKeywords.Deathtouch, MagicKeywords.Lifelink, MagicKeywords.FirstStrike,
        MagicKeywords.DoubleStrike, MagicKeywords.Menace, MagicKeywords.Hexproof,
    };

    private static readonly System.Collections.Concurrent.ConcurrentDictionary<string, Program?> Derived = new(StringComparer.Ordinal);

    private static Program? Lookup(string name, string set, string number) =>
        Programs.FirstOrDefault(p => (p.Name, p.Set, p.Number) == (name, set, number));

    private static MagicMana.ManaCost? Cost(string symbols)
    {
        if (string.Concat(Regex.Matches(symbols, @"\{[0-9WUBRG]\}").Select(m => m.Value)) != symbols || symbols.Length == 0) return null;
        var generic = 0;
        var colors = new List<MagicColors>();
        foreach (Match symbol in Regex.Matches(symbols, @"\{([0-9WUBRG])\}"))
        {
            var text = symbol.Groups[1].Value;
            if (char.IsDigit(text[0])) generic += text[0] - '0';
            else colors.Add(text[0] switch
            {
                'W' => MagicColors.White, 'U' => MagicColors.Blue, 'B' => MagicColors.Black, 'R' => MagicColors.Red, _ => MagicColors.Green,
            });
        }
        return new MagicMana.ManaCost(generic, colors);
    }

    /// <summary>The program a text-shaped bestow printing carries, or null.</summary>
    private static Program? Derive(string name, string set, string number, IReadOnlyList<string> types, string power, string toughness,
        string printedCost, string text) => Derived.GetOrAdd(string.Join('\u0001', name, set, number, string.Join('|', types), power,
        toughness, printedCost, text), _ =>
    {
        if (types is not [MagicCardTypes.Enchantment, MagicCardTypes.Creature, _, ..]) return null;
        var subtype = string.Join(' ', types.Skip(2));
        if (!int.TryParse(power, System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out var p)
            || !int.TryParse(toughness, System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out var t)) return null;
        if (Cost(printedCost) is not { } normal) return null;
        var fields = text.Split('$', StringSplitOptions.TrimEntries);
        MagicMana.ManaCost? alternate = null;
        AuraStatBonus? stats = null;
        IReadOnlyList<string> hostKeywords = [];
        var own = new List<string>();
        foreach (var field in fields)
        {
            if (BestowField().Match(field) is { Success: true } bestow)
            {
                if (alternate is not null || Cost(bestow.Groups["cost"].Value) is not { } cost) return null;
                alternate = cost;
            }
            else if (BonusField().Match(field) is { Success: true } bonus)
            {
                if (stats is not null) return null;
                stats = new AuraStatBonus(int.Parse(bonus.Groups["p"].Value, System.Globalization.CultureInfo.InvariantCulture),
                    int.Parse(bonus.Groups["t"].Value, System.Globalization.CultureInfo.InvariantCulture));
                if (bonus.Groups["kw"].Success)
                {
                    if (KeywordGrants.Parse(bonus.Groups["kw"].Value) is not { Count: > 0 } granted) return null;
                    hostKeywords = granted;
                }
            }
            else if (Regex.Replace(field, @"\s*(?:<i>)?\([^()]*\)(?:</i>)?\z", "").Split(", ").Select(part => part.Trim().ToLowerInvariant()).ToArray()
                     is { Length: > 0 } words
                     && words.All(OwnKeywordNames.Contains))
                own.AddRange(words);
            else return null;
        }
        if (alternate is null || stats is null || own.Distinct().Count() != own.Count) return null;
        return new Program(name, set, number, MagicCardTypes.Enchantment + " " + MagicCardTypes.Creature + " - " + subtype, p, t,
            printedCost, normal, alternate.Value, fields.Where(field => !field.StartsWith("Bestow ", StringComparison.Ordinal)).ToArray(), stats, false)
        { Fields = fields, HostKeywords = hostKeywords, OwnKeywords = own, Types = types.ToArray() };
    });

    private static Program? Lookup(XmageCard card) => Lookup(card.Name, card.SetName, card.CollectorNumber)
        ?? Derive(card.Name, card.SetName, card.CollectorNumber, card.Types, card.Power ?? "", card.Toughness ?? "", card.ManaCost ?? "",
            card.OracleText);

    private static Program? Lookup(CardDefinition card) => Lookup(card.Name, card.SetCode, card.CollectorNumber)
        ?? (card.RulesText == card.OracleText
            ? Derive(card.Name, card.SetCode ?? "", card.CollectorNumber ?? "", card.Types,
                card.Stats.Power.ToString(System.Globalization.CultureInfo.InvariantCulture),
                card.Stats.Toughness.ToString(System.Globalization.CultureInfo.InvariantCulture), card.PrintedManaCost ?? "", card.OracleText)
            : null);

    internal static bool Knows(string name, string set, string number) => Lookup(name, set, number) is not null;
    internal static bool Knows(CardDefinition card) => Lookup(card) is not null;
    internal static bool Knows(XmageCard card) => Lookup(card) is not null;

    private static bool MatchesText(Program p, string text) => text.Split('$', StringSplitOptions.TrimEntries)
        .SequenceEqual(p.Fields ?? new[] { "Bestow " + p.AlternateCost.Describe() + Reminder }.Concat(p.Riders).ToArray());

    internal static OracleInterpreter.Result Read(XmageCard card) =>
        Lookup(card) is { } p
        && card.ManaCost == p.PrintedCost && MatchesText(p, card.OracleText)
        && card.Power == p.Power.ToString(System.Globalization.CultureInfo.InvariantCulture)
        && card.Toughness == p.Toughness.ToString(System.Globalization.CultureInfo.InvariantCulture)
        && card.Loyalty is null && card.Types.SequenceEqual(p.Types ?? XmageCardText.SplitTypes(p.TypeLine))
        ? new([], [], p.OwnKeywords) : new([], [card.OracleText], []);

    internal static Program? Read(CardDefinition card) =>
        Lookup(card) is { } p
        && card.PrintedManaCost == p.PrintedCost && card.RulesText == card.OracleText && MatchesText(p, card.OracleText)
        && card.Stats.Power == p.Power && card.Stats.Toughness == p.Toughness && card.Stats.Extra.Count == 0
        && card.Types.SequenceEqual(p.Types ?? XmageCardText.SplitTypes(p.TypeLine))
        && card.Keywords.Count == p.OwnKeywords.Count && p.OwnKeywords.All(keyword => card.Keywords.Contains(keyword, StringComparer.OrdinalIgnoreCase))
        ? p : null;

    internal static ICardAbility? ReadSpell(CardDefinition card, MagicMana.ManaCost? cost) => Read(card) is { } p
        ? new ActivatedAbility(card.Id + ":spell", "Cast " + card.Name, [new MagicManaCost(cost ?? p.NormalCost)], [], [], card.OracleText)
        : null;

    internal static bool Accept(MagicCardPool pool, CardDefinition card) => Read(card) is { } p
        && card.ManaValue == p.NormalCost.Value && card.Abilities.Count == 0 && pool.GetAbilities(card).Count == 0
        && pool.GetTargetSpecs(card).Count == 0 && MagicCardPool.StaticEffectsOf(card).Count == 0
        && pool.SpellEntryOf(card.Id) is ActivatedAbility { IsManaAbility: false, CanActivateOnSelf: true, Activation.Count: 0,
            Targets.Count: 0, Effects.Count: 0 } spell
        && spell.Id == card.Id + ":spell" && spell.Text == card.OracleText
        && spell.Costs is [MagicManaCost cost] && cost.Cost.Value == p.NormalCost.Value
        && cost.Cost.Colors.SequenceEqual(p.NormalCost.Colors)
        && pool.GetManaCost(card).Value == p.NormalCost.Value && pool.GetManaCost(card).Colors.SequenceEqual(p.NormalCost.Colors);

    internal static bool IsChoice(IReadOnlyList<string>? choices) => choices is [Choice];

    internal static ICardAbility AsAuraSpell(CardDefinition card, Program program) =>
        new ActivatedAbility(card.Id + AbilitySuffix, "Bestow " + card.Name,
            [new MagicManaCost(program.AlternateCost)], [MagicTargets.Creature], [new AttachAuraEffect()], card.OracleText);
}
