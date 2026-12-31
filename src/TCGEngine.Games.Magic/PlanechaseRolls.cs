// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

namespace TCGEngine.Games.Magic;

/// <summary>
/// The public Planechase facts a seat's view carries as player resources (CR 311.5, 901.6, 901.9): who the
/// planar controller is and how often a player rolled the planar die as a special action this turn.
/// </summary>
/// <remarks>
/// Resource keys are visible to every client, so only public facts live here - never the order of a planar
/// deck. Bots and clients read them through these names instead of repeating the strings.
/// </remarks>
public static class PlanechaseRolls
{
    /// <summary>Player resource: 1 on the planar controller, 0 (or absent) on everyone else.</summary>
    public const string ControllerKey = "magic.planechase.planar-controller";

    /// <summary>Player resource: times this player took the roll special action on turn <see cref="RollTurnKey"/>.</summary>
    public const string RollsKey = "magic.planechase.rolls";

    /// <summary>Player resource: the turn number <see cref="RollsKey"/> counts.</summary>
    public const string RollTurnKey = "magic.planechase.roll-turn";

    /// <summary>
    /// How many times a player has taken the roll special action on <paramref name="turnNumber"/>, which is also
    /// the generic mana their next roll costs (CR 901.9).
    /// </summary>
    public static int TakenOnTurn(IReadOnlyDictionary<string, int> resources, int turnNumber)
    {
        ArgumentNullException.ThrowIfNull(resources);
        return resources.GetValueOrDefault(RollTurnKey) == turnNumber ? resources.GetValueOrDefault(RollsKey) : 0;
    }

    /// <summary>
    /// What the public throw feed names a planar die roll (<c>RandomOutcomeView.Why</c>): a die of
    /// <see cref="DieSides"/> faces (CR 901.3a) whose result <see cref="PlaneswalkerFace"/> is the Planeswalker
    /// symbol, <see cref="ChaosFace"/> the chaos symbol, and any other result one of the four blank faces.
    /// </summary>
    public const string DieWhy = "planar die";

    /// <summary>The planar die's faces: one Planeswalker symbol, one chaos symbol, four blank faces (CR 901.3a).</summary>
    public const int DieSides = 6;

    /// <summary>The feed result of the Planeswalker symbol (CR 901.9b: the roller planeswalks).</summary>
    public const int PlaneswalkerFace = 1;

    /// <summary>The feed result of the chaos symbol (CR 901.9c: chaos ensues).</summary>
    public const int ChaosFace = 2;

    /// <summary>Whether a planar die result is a blank face (results 3 to 6).</summary>
    public static bool IsBlankFace(int result) => result is > ChaosFace and <= DieSides;
}
