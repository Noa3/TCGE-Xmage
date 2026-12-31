// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using System.Globalization;
using System.Text.RegularExpressions;
using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>
/// "Spells your opponents cast that target ~ cost {2} more to cast." (CR 601.2f): a cost increase on an opponent's spell
/// judged on its chosen targets, added by SpellGenericAdjustment for every face-up permanent printing it among the targets.
/// </summary>
internal static partial class TargetedSpellTax
{
    [GeneratedRegex(@"\ASpells your opponents cast that target (?<who>.+?) cost \{(?<n>\d+)\} more to cast\.\z", RegexOptions.CultureInvariant)]
    private static partial Regex Line();

    /// <summary>The generic tax the line prints for its own permanent, or null.</summary>
    internal static int? Read(string name, string line)
    {
        if (Line().Match(line.Trim()) is not { Success: true } match) return null;
        var who = match.Groups["who"].Value;
        var shortName = name.Contains(',') ? name[..name.IndexOf(',')] : name;
        return (who == name || who == shortName || who is "this creature" or "this permanent" or "this artifact" or "this enchantment")
            && int.TryParse(match.Groups["n"].Value, NumberStyles.None, CultureInfo.InvariantCulture, out var n) && n is > 0 and < 20 ? n : null;
    }

    internal static int Of(CardDefinition definition) =>
        definition.OracleText.Contains("Spells your opponents cast that target ", StringComparison.Ordinal)
            ? definition.OracleText.Split('$').Select(line => Read(definition.Name, line) ?? 0).Sum() : 0;

    /// <summary>The total increase for a spell its payer casts with these targets.</summary>
    internal static long For(MatchState state, PlayerId payer, IReadOnlyList<CardInstanceId>? targets) =>
        targets is null ? 0 : targets.Distinct().Sum(id => state.Cards.TryGet(id) is { Zone.Kind: ZoneKind.Battlefield, IsFaceDown: false } permanent
            && permanent.Controller != payer ? (long)Of(state.Cards.GetDefinition(id)) : 0);
}
