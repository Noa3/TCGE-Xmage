// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using System.Text.RegularExpressions;
using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>"Discard this card" as an activation cost: the source moves from its owner's hand to the graveyard (CR 702.29a).</summary>
internal sealed record DiscardSelfCost : ICost
{
    public string ResourceType => string.Empty;
    public int Amount => 0;
    public string Describe() => "discard this card";
}

/// <summary>
/// Cycling {cost} (CR 702.29) and the land/typecycling family (CR 702.29e): "{cost}, Discard this card: Draw a card." or
/// "...: Search your library for a [basic land | Plains | Island | Swamp | Mountain | Forest] card, reveal it, put it into
/// your hand, then shuffle." These are the abilities the engine lets a player activate from the hand. Only plain mana costs
/// (generic, single colors and hybrid symbols, the latter as one ability per colour split) are read; X and life variants stay unread. "Mountaincycling {2}, forestcycling {2}"
/// is two separate abilities, as printed.
/// </summary>
internal static partial class CyclingRecipe
{
    internal const string Suffix = ":cycling";
    private const string TypedMarker = ":landcycling:";

    // Printed word, id key, accepted types (all required for "basic land"), reminder noun phrase.
    private sealed record Kind(string Word, string Key, string[] Types, bool All, string Phrase);
    private static readonly Kind[] Kinds =
    [
        new("Basic landcycling", "basic", ["Basic", MagicCardTypes.Land], true, "a basic land"),
        new("Plainscycling", "plains", ["Plains"], false, "a Plains"),
        new("Islandcycling", "island", ["Island"], false, "an Island"),
        new("Swampcycling", "swamp", ["Swamp"], false, "a Swamp"),
        new("Mountaincycling", "mountain", ["Mountain"], false, "a Mountain"),
        new("Forestcycling", "forest", ["Forest"], false, "a Forest"),
    ];

    private const string Symbols = @"(?:\{[0-9WUBRG]+\})+";

    private const string PlainSymbols = @"(?:\{[0-9WUBRG]+\}|\{[WUBRG]/[WUBRG]\})+";

    [GeneratedRegex(@"^Cycling\s+(?<cost>" + PlainSymbols + @")(?:\s*(?:<i>)?\(\{?(?<again>" + PlainSymbols + @")\}?,\s*Discard this card:\s*Draw a card\.\)(?:</i>)?)?\s*$", RegexOptions.CultureInvariant)]
    private static partial Regex PlainLine();

    // "Cycling {X}{2}{W}" (Valor's Flagship): X is announced while activating (XManaCost, as for
    // any {X} activation cost) and recorded on the card for its cycle trigger (DiscardTriggers).
    [GeneratedRegex(@"\ACycling\s+(?<cost>(?:\{X\}|\{[0-9WUBRG]+\})+)\s*(?:<i>)?(?:\([^()]*\))?(?:</i>)?\z", RegexOptions.CultureInvariant)]
    private static partial Regex XPlainLine();

    [GeneratedRegex(@"^(?<head>(?:Basic landcycling|(?:Plains|Island|Swamp|Mountain|Forest)cycling)\s+" + Symbols
        + @"(?:,\s*(?:plains|island|swamp|mountain|forest)cycling\s+" + Symbols + @")?)(?:\s*(?:<i>)?(?<reminder>\([^)]*\))(?:</i>)?)?\s*$", RegexOptions.CultureInvariant)]
    private static partial Regex TypedLine();

    [GeneratedRegex(@"(?<word>Basic landcycling|[A-Za-z]+cycling)\s+(?<cost>" + Symbols + ")", RegexOptions.CultureInvariant | RegexOptions.IgnoreCase)]
    private static partial Regex Part();

    /// <summary>The abilities this line prints, or an empty list when the line is anything else.</summary>
    internal static IReadOnlyList<ActivatedAbility> TryReadAll(XmageCard card, string line)
    {
        var text = line.Trim();
        var xPlain = XPlainLine().Match(text);
        if (xPlain.Success && Regex.Matches(xPlain.Groups["cost"].Value, @"\{X\}").Count == 1)
        {
            var fixedCost = ParseCost(xPlain.Groups["cost"].Value.Replace("{X}", string.Empty));
            return fixedCost is null ? [] : [new ActivatedAbility(card.Id + Suffix, "Cycling",
                [new MagicManaCost(fixedCost.Value), new XManaCost(1), new DiscardSelfCost()],
                [], [new DrawCardsEffect(1)], "Cycling " + xPlain.Groups["cost"].Value)];
        }
        var plain = PlainLine().Match(text);
        if (plain.Success)
        {
            if (plain.Groups["again"].Success && plain.Groups["again"].Value != plain.Groups["cost"].Value) return [];
            // A hybrid symbol is paid with either of its colours (CR 107.4e): one ordinary cost per colour split, as printed
            // ("Cycling {W/U}" is "Cycling {W}" or "Cycling {U}"); the first keeps the plain id.
            var splits = HybridSplits(plain.Groups["cost"].Value);
            var hybridAbilities = new List<ActivatedAbility>();
            foreach (var split in splits)
            {
                var cost = ParseCost(split);
                if (cost is null) return [];
                hybridAbilities.Add(new ActivatedAbility(card.Id + Suffix + (hybridAbilities.Count == 0 ? string.Empty : ":" + hybridAbilities.Count), "Cycling",
                    [new MagicManaCost(cost.Value), new DiscardSelfCost()], [], [new DrawCardsEffect(1)], "Cycling " + split));
            }
            return hybridAbilities;
        }

        var typed = TypedLine().Match(text);
        if (!typed.Success) return [];
        var parts = Part().Matches(typed.Groups["head"].Value).Select(match => (Kind: KindOf(match.Groups["word"].Value),
            Symbols: match.Groups["cost"].Value)).ToList();
        if (parts.Count is 0 or > 2 || parts.Any(part => part.Kind is null) || parts.Select(part => part.Kind!.Key).Distinct().Count() != parts.Count) return [];
        if (typed.Groups["reminder"].Success && typed.Groups["reminder"].Value != Reminder(parts.Select(part => (part.Kind!, part.Symbols)).ToList())) return [];

        var abilities = new List<ActivatedAbility>();
        foreach (var (kind, symbols) in parts)
        {
            var cost = ParseCost(symbols);
            if (cost is null || kind is null) return [];
            abilities.Add(new ActivatedAbility(card.Id + TypedMarker + kind.Key, kind.Word, [new MagicManaCost(cost.Value), new DiscardSelfCost()],
                [], [Search(kind)], kind.Word + " " + symbols));
        }
        return abilities;
    }

    private static Kind? KindOf(string word) => Kinds.FirstOrDefault(kind => string.Equals(kind.Word, word, StringComparison.OrdinalIgnoreCase));

    private static SearchLibraryEffect Search(Kind kind) => new(1, FetchDestination.Hand, optional: true, acceptedTypes: kind.Types, requireAllTypes: kind.All);

    // The reminder prints one cost and one noun phrase ("a Mountain or Forest card"); it is only checked when the costs agree.
    private static string Reminder(IReadOnlyList<(Kind Kind, string Symbols)> parts)
    {
        if (parts.Select(part => part.Symbols).Distinct().Count() != 1) return string.Empty;
        var subject = parts.Count == 1 ? parts[0].Kind.Phrase
            : parts[0].Kind.Phrase + " or " + parts[1].Kind.Phrase["a ".Length..].Replace("an ", string.Empty);
        return "(" + parts[0].Symbols + ", Discard this card: Search your library for " + subject + " card, reveal it, and put it into your hand. Then shuffle your library.)";
    }

    /// <summary>The plain symbol runs a cost with hybrid symbols can be paid as, without repeats (at most four hybrid symbols).</summary>
    private static List<string> HybridSplits(string symbols)
    {
        var splits = new List<string> { symbols };
        for (var round = 0; round < 4 && splits.Any(split => split.Contains('/')); round++)
            splits = [.. splits.SelectMany(split => Regex.Match(split, @"\{(?<a>[WUBRG])/(?<b>[WUBRG])\}") is { Success: true } hybrid
                ? new[] { split.Remove(hybrid.Index, hybrid.Length).Insert(hybrid.Index, "{" + hybrid.Groups["a"].Value + "}"),
                    split.Remove(hybrid.Index, hybrid.Length).Insert(hybrid.Index, "{" + hybrid.Groups["b"].Value + "}") }
                : [split]).GroupBy(split => string.Concat(Regex.Matches(split, @"\{[^}]+\}").Select(m => m.Value).Order(StringComparer.Ordinal))).Select(group => group.First())];
        return splits;
    }

    private static MagicMana.ManaCost? ParseCost(string symbols)
    {
        var generic = 0;
        var colors = new List<MagicColors>();
        foreach (Match symbol in Regex.Matches(symbols, @"\{([0-9WUBRG]+)\}"))
        {
            var text = symbol.Groups[1].Value;
            if (char.IsDigit(text[0])) generic += int.Parse(text, System.Globalization.CultureInfo.InvariantCulture);
            else if (text.Length == 1) colors.Add(text[0] switch
            {
                'W' => MagicColors.White, 'U' => MagicColors.Blue, 'B' => MagicColors.Black, 'R' => MagicColors.Red, _ => MagicColors.Green,
            });
            else return null;
        }
        return new MagicMana.ManaCost(generic, colors);
    }

    /// <summary>Whether the ability has the exact shape this recipe reads (plain cycling or one of the typed searches).</summary>
    internal static bool IsCycling(ICardAbility ability) => ability is ActivatedAbility
        { IsManaAbility: false, Targets.Count: 0, Activation.Count: 0 } activated
        && (activated.Costs is [MagicManaCost, DiscardSelfCost] || activated.Costs is [MagicManaCost, XManaCost, DiscardSelfCost])
        && activated.Effects.Count == 1 && (IsPlain(activated) || TypedKindOf(activated) is not null);

    private static bool IsPlain(ActivatedAbility activated) => activated.Effects[0] is DrawCardsEffect { Value: StaticValue { Value: 1 }, Who: null }
        && activated.Id.Contains(Suffix, StringComparison.Ordinal) && activated.Text.StartsWith("Cycling ", StringComparison.Ordinal);

    private static Kind? TypedKindOf(ActivatedAbility activated)
    {
        var at = activated.Id.LastIndexOf(TypedMarker, StringComparison.Ordinal);
        if (at < 0 || activated.Effects[0] is not SearchLibraryEffect search) return null;
        var kind = Kinds.FirstOrDefault(candidate => candidate.Key == activated.Id[(at + TypedMarker.Length)..]);
        return kind is not null && activated.Name == kind.Word && activated.Text.StartsWith(kind.Word + " ", StringComparison.Ordinal)
            && search is { Count: 1, Destination: FetchDestination.Hand, Tapped: false, Optional: true, RequireAllTypes: var all,
                AcceptedNameSubstrings.Count: 0, AcceptedColors.Count: 0 }
            && all == kind.All && search.AcceptedTypes.SequenceEqual(kind.Types) ? kind : null;
    }

    internal static bool Supports(CardDefinition definition, ActivatedAbility ability) => IsCycling(ability)
        && (ability.Id == definition.Id + Suffix || ability.Id.StartsWith(definition.Id + Suffix + ":", StringComparison.Ordinal) || ability.Id.StartsWith(definition.Id + TypedMarker, StringComparison.Ordinal));
}
