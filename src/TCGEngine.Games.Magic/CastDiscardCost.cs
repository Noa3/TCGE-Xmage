// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using System.Text.RegularExpressions;
using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>
/// "As an additional cost to cast this spell, discard a card." in front of a spell program the
/// interpreter reads (Waste Away, Electric Revelation, Honor the God-Pharaoh, ...): the program
/// with a <see cref="DiscardCost"/> paid at casting through the chosen cost cards
/// (MagicCastingDiscardCosts), whatever the rest of the spell does. The exact-name discard-draw
/// recipes keep their own printings ahead of this reader.
/// </summary>
internal static partial class CastDiscardCost
{
    [GeneratedRegex(@"\AAs an additional cost to cast (?<who>this spell|.+?), discard (?<n>a|an|two) cards?\.(?:\s*\$\s*|\s+)(?<rest>\S.*)\z", RegexOptions.CultureInvariant | RegexOptions.Singleline)]
    private static partial Regex Sentence();

    [GeneratedRegex(@"\AAs an additional cost to cast (?<who>this spell|.+?), discard (?<n>a|an|two) cards?\.\z", RegexOptions.CultureInvariant)]
    private static partial Regex LineOnly();

    /// <summary>The discard count the spell's first sentence demands and the program text after it, or null.</summary>
    internal static (int Count, string Program)? Read(CardDefinition definition)
    {
        if (!(definition.HasType(MagicCardTypes.Instant) || definition.HasType(MagicCardTypes.Sorcery))
            || Sentence().Match(definition.OracleText.Trim()) is not { Success: true } match) return null;
        var who = match.Groups["who"].Value;
        if (who != "this spell" && who != definition.Name) return null;
        return (match.Groups["n"].Value == "two" ? 2 : 1, match.Groups["rest"].Value.Trim());
    }

    internal static bool IsLine(string line, string name)
    {
        var trimmed = line.Trim();
        return LineOnly().Match(trimmed) is { Success: true } match
            && (match.Groups["who"].Value == "this spell" || match.Groups["who"].Value == name);
    }
}
