// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using System.Text.RegularExpressions;
using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>
/// Devotion (CR 700.5): "your devotion to [color]" is the number of mana symbols of that color among the mana costs of permanents
/// you control; "devotion to white and blue" counts each symbol that is white or blue once (a {W/U} symbol counts once).
/// Used by counted amounts ("... equal to your devotion to white") and by the Theros gods' "As long as your devotion to red is
/// less than five, ~ isn't a creature." (a type-changing static, CR 613.1d, read from the board by MagicRules.UnanimatedTypeSymbols).
/// </summary>
internal static partial class Devotion
{
    [GeneratedRegex(@"\AAs long as your devotion to (?<colors>(?:white|blue|black|red|green)(?: and (?:white|blue|black|red|green))?) is less than (?<n>two|three|four|five|six|seven|eight|nine|ten|\d+), (?<who>[^,.]+?) isn't a creature\.?\z", RegexOptions.CultureInvariant)]
    private static partial Regex NotACreatureLine();

    [GeneratedRegex(@"\Ayour devotion to (?<colors>(?:white|blue|black|red|green)(?: and (?:white|blue|black|red|green))?)\z", RegexOptions.CultureInvariant)]
    private static partial Regex Phrase();

    [GeneratedRegex(@"\{([^}]+)\}", RegexOptions.CultureInvariant)]
    private static partial Regex Symbol();

    private static string Letters(string colors) => string.Concat(colors.Split(" and ").Select(word => word switch
    { "white" => 'W', "blue" => 'U', "black" => 'B', "red" => 'R', "green" => 'G', _ => '?' }));

    internal static int Of(MatchState state, PlayerId controller, string colors)
    {
        var letters = Letters(colors);
        var devotion = 0;
        foreach (var permanent in state.Battlefields)
        {
            if (permanent.Controller != controller || permanent.IsFaceDown || permanent.PhasedOut) continue;
            foreach (Match symbol in Symbol().Matches(state.Cards.GetDefinition(permanent.Id).PrintedManaCost ?? ""))
                if (symbol.Groups[1].Value.Split('/').Any(part => part.Length == 1 && letters.Contains(part[0]))) devotion++;
        }
        return devotion;
    }

    /// <summary>The count of "your devotion to white and blue", or null for any other phrase.</summary>
    internal static ForEachCount.Count? Read(string phrase) => Phrase().Match(phrase.Trim().TrimEnd('.')) is { Success: true } match
        ? (state, source) => Of(state, source.Controller, match.Groups["colors"].Value) : null;

    internal static bool IsLine(string line) => NotACreatureLine().IsMatch(line.Trim());

    /// <summary>Whether the card's own "isn't a creature" devotion line holds right now (the god is not a creature).</summary>
    internal static bool NotACreature(MatchState state, CardInstance card)
    {
        if (card.IsFaceDown) return false;
        var text = state.Cards.GetDefinition(card.Id).OracleText;
        if (text is null || !text.Contains("devotion to", StringComparison.Ordinal)) return false;
        foreach (var line in text.Split('$', '\n'))
            if (NotACreatureLine().Match(line.Trim()) is { Success: true } match
                && (match.Groups["who"].Value == state.Cards.GetDefinition(card.Id).Name || match.Groups["who"].Value is "this creature" or "~"
                    || state.Cards.GetDefinition(card.Id).Name.Split(',')[0] == match.Groups["who"].Value))
                return Of(state, card.Controller, match.Groups["colors"].Value) < Threshold(match.Groups["n"].Value);
        return false;
    }

    private static int Threshold(string word) => int.TryParse(word, out var n) ? n
        : Array.IndexOf(["", "", "two", "three", "four", "five", "six", "seven", "eight", "nine", "ten"], word);
}
