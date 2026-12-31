// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using System.Text.RegularExpressions;
using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>
/// Ability words (CR 207.2c) such as "Landfall —" or "Vicious Mockery —" have no rules meaning: the ability is
/// exactly the text after the dash. Printed cards italicize them, but catalogue rows flatten the italics away, so
/// every title-case dash prefix is stripped unless it is a rules-bearing keyword or zone marker in
/// <see cref="RulesBearing"/> (stripping those would drop a restriction such as "activate only once", "only while
/// solved", a deckbuilding condition, or a hand/graveyard-only ability).
/// </summary>
internal static partial class AbilityWords
{
    // Prefixes that carry rules rather than naming an ability word. They stay attached and stay unread until
    // the engine reads their actual rule.
    private static readonly HashSet<string> RulesBearing = new(StringComparer.OrdinalIgnoreCase)
    {
        "Bloodthirst", "Bloodrush", "Boast", "Buyback", "Channel", "Companion", "Eminence", "Exhaust",
        "Forecast", "Grandeur", "Max speed", "Renew", "Rulebreaker", "Solved", "Sweep", "To solve", "Ward",
    };

    [GeneratedRegex(@"\A(?:<i>)?(?<word>[A-Z][A-Za-z'\u2019-]*(?: [A-Za-z][A-Za-z'\u2019-]*){0,7})(?:</i>)?(?: ?(?:--|-|\u2014|\u2013|\uFFFD) |   )(?<rest>\S.*)\z", RegexOptions.CultureInvariant)]
    private static partial Regex Prefixed();

    internal static string Strip(string text) =>
        Prefixed().Match(text = PrintedEntities.Fold(text)) is { Success: true } match
        && !RulesBearing.Contains(match.Groups["word"].Value)
        && !match.Groups["word"].Value.Contains("choose", StringComparison.OrdinalIgnoreCase)
            ? match.Groups["rest"].Value : text;
}
