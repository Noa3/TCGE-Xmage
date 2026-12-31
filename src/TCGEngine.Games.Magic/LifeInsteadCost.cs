// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using System.Globalization;
using System.Text.RegularExpressions;
using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>
/// "If you control a Swamp, you may pay 2 life rather than pay Rouse's mana cost." (CR 601.2b):
/// an alternative cast announced with the life-instead-of-mana mode - no mana is paid, the life is
/// paid as the cast completes (CompleteSpellCast), and the land condition is checked at both
/// announcement and cost computation.
/// </summary>
internal static partial class LifeInsteadCost
{
    internal const string Choice = "magic.life-instead-of-mana";

    internal sealed record Cost(string LandType, int Life);

    [GeneratedRegex(@"\AIf you control a (?<land>Swamp|Island|Mountain|Forest|Plains), you may pay (?<n>\d+) life rather than pay (?<who>.+?)'s mana cost\.\z", RegexOptions.CultureInvariant)]
    private static partial Regex Line();

    internal static Cost? Of(CardDefinition definition)
    {
        foreach (var field in definition.OracleText.Split('$'))
        {
            if (Line().Match(field.Trim()) is not { Success: true } match) continue;
            if (match.Groups["who"].Value != definition.Name) continue;
            return int.TryParse(match.Groups["n"].Value, NumberStyles.None, CultureInfo.InvariantCulture, out var life)
                ? new Cost(match.Groups["land"].Value, life) : null;
        }
        return null;
    }

    internal static bool IsLine(string line, string name) =>
        Line().Match(line.Trim()) is { Success: true } match && match.Groups["who"].Value == name;

    internal static bool IsChosen(IReadOnlyList<string>? choices) =>
        choices?.Contains(Choice, StringComparer.Ordinal) == true;

    internal static bool ControlsLand(MatchState state, PlayerId player, string landType) =>
        MagicRules.CountCurrentLands(state, player, landType) > 0;
}
