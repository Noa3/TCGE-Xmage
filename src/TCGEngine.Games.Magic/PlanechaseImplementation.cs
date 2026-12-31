// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

namespace TCGEngine.Games.Magic;

/// <summary>
/// The plane and phenomenon cards the Planechase rules run exactly as printed (owned by the rules).
/// </summary>
/// <remarks>
/// <para>
/// A name is listed only when every line of its Oracle text is implemented - its static abilities in
/// <see cref="PlanechaseRules.StatBonus"/>, <see cref="PlanechaseRules.GrantsKeyword"/> or
/// <see cref="PlanechaseRules.CreaturesCantBlock"/>, its triggered abilities in <see cref="PlanechaseRules"/> -
/// and each of those abilities has an engine-level test (<c>PlanechaseCardTests</c>).
/// <see cref="PlanechaseCoverage"/> lets a test hold the implemented sentences against the catalogue line by line.
/// </para>
/// <para>
/// Twenty-one planes and three phenomena: an automatic planar deck needs ten different cards with at most two
/// phenomena (CR 901.3). A card that cannot be made exact stays out; it is never shipped approximated. The cards after
/// the first fifteen are written in <c>PlanechaseRules.Added.cs</c>; none of them is played with shared team turns.
/// </para>
/// </remarks>
internal static class PlanechaseImplementation
{
    internal static readonly string[] Names =
    [
        "Academy at Tolaria West",
        "Gavony",
        "Krosa",
        "Lethe Lake",
        "Megaflora Jungle",
        "Naar Isle",
        "Panopticon",
        "Spectrox Mines",
        "Tazeem",
        "The Hippodrome",
        "The Zephyr Maze",
        "UNIT Headquarters",
        "The Fourth Sphere",
        "Mutual Epiphany",
        "Planewide Disaster",
        "Ten Wizards Mountain",
        "Stairs to Infinity",
        "Chaotic Aether",
        "Sanctum of Serra",
        "Riptide Island",
        "The Pyramid of Mars",
        "Nephalia",
        "Inys Haen",
        "Grove of the Dreampods",
    ];
}
