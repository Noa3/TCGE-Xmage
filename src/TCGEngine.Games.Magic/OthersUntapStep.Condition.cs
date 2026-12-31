// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using System.Globalization;
using System.Text.RegularExpressions;
using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>
/// "As long as there are four or more quest counters on Quest for Renewal, untap all creatures you control during each other
/// player's untap step.": the Seedborn Muse rule (CR 502.3) under a counter condition on the source itself, checked as the
/// untap step happens (CR 611.3a: a static ability's condition is read whenever it applies).
/// </summary>
internal static partial class OthersUntapStep
{
    [GeneratedRegex(@"\AAs long as there are (?<n>one|two|three|four|five|six|seven|eight|nine|ten|\d+) or more (?<kind>[a-z]+) counters on (?<who>[^,]+), untap (?<rest>.+)\z", RegexOptions.CultureInvariant)]
    private static partial Regex CounterCondition();

    /// <summary>The line without its counter condition, in the unconditioned wording; any other line unchanged.</summary>
    private static string Unconditioned(string line) =>
        CounterCondition().Match(line) is { Success: true } match ? "Untap " + match.Groups["rest"].Value : line;

    private static int? Number(string word) => word switch
    {
        "one" => 1, "two" => 2, "three" => 3, "four" => 4, "five" => 5, "six" => 6, "seven" => 7, "eight" => 8, "nine" => 9, "ten" => 10,
        _ => int.TryParse(word, NumberStyles.None, CultureInfo.InvariantCulture, out var n) ? n : null,
    };

    /// <summary>Whether the line's counter condition (if any) holds for its source now.</summary>
    private static bool ConditionHolds(MatchState state, CardInstance source, string line)
    {
        if (CounterCondition().Match(line.Trim()) is not { Success: true } match) return true;
        var name = state.Cards.GetDefinition(source.Id).Name;
        var who = match.Groups["who"].Value;
        var self = who == name || who is "this enchantment" or "this artifact" or "this creature" or "this permanent"
            || name.Contains(',') && who == name[..name.IndexOf(',')];
        return self && Number(match.Groups["n"].Value) is { } needed && source.CounterTotal(match.Groups["kind"].Value) >= needed;
    }
}
