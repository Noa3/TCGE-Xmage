// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>
/// Basic-land classification and the five basic land type names.
/// </summary>
/// <remarks>
/// Basic land types (CR 305.6) and basic land cards (CR 305.8) are different concepts. Wastes has
/// the Basic supertype without a basic land subtype; a nonbasic dual may have two such subtypes.
/// Keep the five-name type list separate from classification by the actual printed supertype.
/// </remarks>
public static class MagicBasicLands
{
    public const string Plains = "Plains";

    public const string Island = "Island";

    public const string Swamp = "Swamp";

    public const string Mountain = "Mountain";

    public const string Forest = "Forest";

    /// <summary>All five, in the order the rules list them.</summary>
    public static readonly IReadOnlyList<string> All = new[]
    {
        Plains, Island, Swamp, Mountain, Forest,
    };

    /// <summary>Whether the definition is a basic land card under CR 305.8.</summary>
    public static bool Is(CardDefinition def) =>
        def.HasType("Basic") && def.HasType(MagicCardTypes.Land);

    /// <summary>The colour a basic land produces, or <see cref="MagicColors.Colorless"/> for anything else.</summary>
    public static MagicColors ColorOf(string name) => name.ToLowerInvariant() switch
    {
        "plains" => MagicColors.White,
        "island" => MagicColors.Blue,
        "swamp" => MagicColors.Black,
        "mountain" => MagicColors.Red,
        "forest" => MagicColors.Green,
        _ => MagicColors.Colorless,
    };
}
