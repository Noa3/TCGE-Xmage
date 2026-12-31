// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using System.Text.RegularExpressions;
using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>
/// "If ~ would be put into a graveyard from anywhere, reveal ~ and shuffle it into its owner's library instead." (CR 614.1a):
/// a replacement of the card's own move to a graveyard from any zone; the card goes to its owner's library, which is then
/// shuffled (MagicRules.ReplaceDestination and the arrival hook).
/// </summary>
internal static partial class ShuffleInsteadOfGraveyard
{
    internal const string Tag = "magic.shuffle-instead-of-graveyard";

    [GeneratedRegex(@"\AIf (?<who>.+?) would be put into a graveyard from anywhere, (?:reveal (?<shown>.+?) and )?shuffle it into its owner's library instead\.\z",
        RegexOptions.CultureInvariant)]
    private static partial Regex Line();

    internal static bool IsLine(string name, string line) =>
        Line().Match(line.Trim()) is { Success: true } match && Names(name, match.Groups["who"].Value)
        && (!match.Groups["shown"].Success || Names(name, match.Groups["shown"].Value));

    private static bool Names(string name, string who) => who == name || who is "this card" or "this creature" or "this artifact"
        || name.Contains(',') && who == name[..name.IndexOf(',')];

    internal static bool Has(CardDefinition definition) => definition.OracleText.Split('$').Any(line => IsLine(definition.Name, line));
}

/// <summary>
/// "If ~ would be put into a graveyard from anywhere, exile it instead." (CR 614.1a; the disturb backs and others): a replacement of
/// the card's own move to a graveyard from any zone (MagicRules.ReplaceDestination).
/// </summary>
internal static partial class ExileInsteadOfGraveyard
{
    [GeneratedRegex(@"\AIf (?<who>.+?) would be put into a graveyard from anywhere, exile it instead\.\z", RegexOptions.CultureInvariant)]
    private static partial Regex Line();

    internal static bool IsLine(string name, string line) =>
        Line().Match(line.Trim()) is { Success: true } match && (match.Groups["who"].Value == name
            || match.Groups["who"].Value is "this card" or "this creature" or "this artifact" or "this enchantment" or "this permanent"
            || name.Contains(',') && match.Groups["who"].Value == name[..name.IndexOf(',')]);

    internal static bool Has(CardDefinition definition) => definition.OracleText.Split('$').Any(line => IsLine(definition.Name, line));
}
