// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using System.Text.RegularExpressions;

namespace TCGEngine.Games.Magic;

/// <summary>
/// "... loses life equal to the number of Elves you control" is the counted form "... loses X life, where X is the number of
/// Elves you control" (CR 107.3: X is the number the clause names, taken as the instruction resolves, CR 608.2h). The sentence is
/// rewritten to the where-X form that <see cref="CountedAmount"/> reads once per value; only life, damage and card amounts are
/// rewritten, one instruction per sentence.
/// </summary>
internal static partial class CountedEqualTo
{
    [GeneratedRegex(@"\A(?<head>[^$,]+? (?:loses?|gains?)) life equal to the number of (?<plural>[^.,$]+?)\.?\z", RegexOptions.CultureInvariant)]
    private static partial Regex Life();

    [GeneratedRegex(@"\A(?<head>[^$,]+? deals?) damage (?<to>to [^.,$]+? )?equal to the number of (?<plural>[^.,$]+?)\.?\z", RegexOptions.CultureInvariant)]
    private static partial Regex Damage();

    [GeneratedRegex(@"\A(?<head>(?:[^$,]+? )?[Dd]raws?|[Dd]raws?) cards equal to the number of (?<plural>[^.,$]+?)\.?\z", RegexOptions.CultureInvariant)]
    private static partial Regex Cards();

    [GeneratedRegex(@"\A(?<head>[^$,]*?(?:[Cc]reate|[Pp]ut)) a number of (?<tokens>[^.,$]+? tokens?)(?<onto> onto the battlefield)? equal to (?<devotion>your devotion to [a-z ]+?)\.?\z", RegexOptions.CultureInvariant)]
    private static partial Regex DevotionTokens();

    /// <summary>The where-X sentence, or null when the sentence is not an "equal to the number of" amount.</summary>
    internal static string? Rewrite(string sentence)
    {
        var text = sentence.Trim();
        if (!text.Contains(" equal to the number of ", StringComparison.Ordinal) && !text.Contains(" equal to your devotion to ", StringComparison.Ordinal)) return null;
        // "that player loses life equal to ..." belongs to the damage triggers, which record who that player is (PlayerDamageTriggers).
        if (Life().Match(text) is { Success: true } life && life.Groups["head"].Value != "that player loses")
            return life.Groups["head"].Value + " X life, where X is the number of " + life.Groups["plural"].Value + ".";
        if (Damage().Match(text) is { Success: true } damage)
            return damage.Groups["head"].Value + " X damage" + (damage.Groups["to"].Success ? " " + damage.Groups["to"].Value.Trim() : "") + ", where X is the number of " + damage.Groups["plural"].Value + ".";
        if (DevotionTokens().Match(text) is { Success: true } tokens)
            return tokens.Groups["head"].Value + " X " + tokens.Groups["tokens"].Value + tokens.Groups["onto"].Value + ", where X is " + tokens.Groups["devotion"].Value + ".";
        if (Cards().Match(text) is { Success: true } cards)
            return cards.Groups["head"].Value + " X cards, where X is the number of " + cards.Groups["plural"].Value + ".";
        return null;
    }
}
