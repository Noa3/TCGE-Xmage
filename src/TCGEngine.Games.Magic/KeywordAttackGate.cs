// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using System.Text.RegularExpressions;
using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>
/// "Creatures without flying or islandwalk can't attack." (Stormtide Leviathan): the Moat rule (MoatStatics) with one or two
/// keywords. While a face-up permanent printing the line is on the battlefield, a creature that has none of the keywords can't
/// attack (CR 508.1c). Moat's own one-keyword line "Creatures without flying can't attack." stays with MoatStatics.
/// </summary>
internal static partial class KeywordAttackGate
{
    private static readonly HashSet<string> Known = new(StringComparer.Ordinal)
    {
        MagicKeywords.Flying, MagicKeywords.Islandwalk, MagicKeywords.Swampwalk, MagicKeywords.Forestwalk, MagicKeywords.Mountainwalk,
        MagicKeywords.Plainswalk, MagicKeywords.Reach, MagicKeywords.Horsemanship, MagicKeywords.Shadow,
    };

    [GeneratedRegex(@"\ACreatures without (?<a>[a-z]+)(?: or (?<b>[a-z]+))? can't attack\.\z", RegexOptions.CultureInvariant)]
    private static partial Regex Line();

    /// <summary>The keywords that let a creature attack, or null when the line is not this rule.</summary>
    internal static string[]? Read(string line)
    {
        if (line.Trim() == MoatStatics.LineText || Line().Match(line.Trim()) is not { Success: true } match) return null;
        var keywords = match.Groups["b"].Success ? new[] { match.Groups["a"].Value, match.Groups["b"].Value } : [match.Groups["a"].Value];
        return keywords.All(Known.Contains) ? keywords : null;
    }

    internal static bool IsLine(string line) => Read(line) is not null;

    /// <summary>The keyword list of the first source that forbids this creature to attack, or null.</summary>
    internal static string[]? Forbidding(MatchState state, CardInstance attacker)
    {
        foreach (var source in state.Battlefields)
        {
            if (source.IsFaceDown || !MagicRules.HasPrintedAbilities(source)) continue;
            var text = state.Cards.GetDefinition(source.Id).OracleText;
            if (!text.Contains("can't attack.", StringComparison.Ordinal)) continue;
            foreach (var field in text.Split('$'))
                if (Read(field) is { } keywords && !keywords.Any(keyword => MagicRules.HasBlockingKeyword(state, attacker, keyword)))
                    return keywords;
        }
        return null;
    }

    internal static bool ForbidsAttack(MatchState state, CardInstance attacker) => Forbidding(state, attacker) is not null;
}
