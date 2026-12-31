// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using System.Text.RegularExpressions;
using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>
/// "All lands are Islands in addition to their other types." (Stormtide Leviathan) on a nonland permanent: the same additive
/// land-type grant as Urborg's "Each land is a Swamp in addition to its other land types." (AddLandTypeEffect, read from the
/// battlefield by MagicRules' land-type layer, CR 305.7 / 613.1d), so every land also has the basic land type and its
/// intrinsic mana ability (CR 305.6) while the source is on the battlefield.
/// </summary>
internal static partial class GlobalLandTypeStatics
{
    [GeneratedRegex(@"\AAll lands are (?<type>Plains|Islands|Swamps|Mountains|Forests) in addition to their other types\.\z", RegexOptions.CultureInvariant)]
    private static partial Regex Line();

    private static MagicColors? Colour(string line) => Line().Match(line.Trim()) is { Success: true } match
        ? match.Groups["type"].Value switch
        {
            "Plains" => MagicColors.White,
            "Islands" => MagicColors.Blue,
            "Swamps" => MagicColors.Black,
            "Mountains" => MagicColors.Red,
            _ => MagicColors.Green,
        }
        : null;

    internal static bool IsLine(string line) => Colour(line) is not null;

    /// <summary>The grants a nonland permanent prints, or null when it prints none.</summary>
    internal static IReadOnlyList<IEffect>? Read(CardDefinition definition)
    {
        if (!MagicCardTypes.IsPermanent(definition.Types) || definition.HasType(MagicCardTypes.Land)) return null;
        var grants = definition.OracleText.Split('$').Select(Colour).OfType<MagicColors>().Select(colour => (IEffect)new AddLandTypeEffect(colour)).ToArray();
        return grants.Length == 0 ? null : grants;
    }
}
