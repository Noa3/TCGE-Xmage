// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>
/// Planechase with shared team turns (CR 901.12): who "you" is when the planar controller's team takes its turn
/// together, and which cards can be played that way.
/// </summary>
/// <remarks>
/// <para>
/// CR 901.12 speaks of Two-Headed Giant. The Archenemy team setup shares its turns the same way (CR 904.2, 805), and
/// CR 901.12 is the only place the rules say what a planar controller and a plane's "you" are when a team holds the
/// turn, so the same additions are applied to every table that shares team turns (<see cref="MagicTeamTurns"/>).
/// </para>
/// <para>
/// Without shared team turns a team is one player - the planar controller - and nothing here changes a game.
/// </para>
/// </remarks>
internal static partial class PlanechaseRules
{
    /// <summary>
    /// Cards whose static abilities refer to "you" in a way CR 901.12c leaves open, so the card is kept out of a
    /// team game even though each of its triggered abilities is classified. Empty while no implemented static
    /// ability says "you".
    /// </summary>
    private static readonly string[] TeamRefusedStatics = [];

    /// <summary>
    /// Whether every ability of this implemented card applies to the planar controller's team exactly
    /// (<see cref="PlanarTeamUse"/>): no triggered ability is <see cref="PlanarTeamUse.Refused"/> and no static
    /// ability is in <see cref="TeamRefusedStatics"/>.
    /// </summary>
    internal static bool PlaysWithTeams(string card) =>
        PlanechaseImplementation.Names.Contains(card, StringComparer.Ordinal)
        && !TeamRefusedStatics.Contains(card, StringComparer.Ordinal)
        && AllAbilities.Where(ability => ability.Card == card).All(ability => ability.Team != PlanarTeamUse.Refused);

    /// <summary>
    /// The players a plane's "you" means for an ability controlled by <paramref name="controller"/>: with shared team
    /// turns each member of the controller's team still in the game, in seat order (the order this engine chooses for a
    /// team, CR 805.6 / 805.6a); otherwise the controller alone.
    /// </summary>
    internal static IReadOnlyList<PlayerId> TeamOf(MatchState state, PlayerId controller)
    {
        if (state.TurnTeamOf(controller) is not { } team)
            return [controller];
        var members = team.Where(member => state.TryGetPlayer(member, out var seat) && !seat.HasLost).ToArray();
        return members.Length == 0 ? [controller] : members;
    }
}
