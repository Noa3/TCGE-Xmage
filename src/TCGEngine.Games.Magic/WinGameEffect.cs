// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>
/// "you win the game" (CR 104.2a, 104.3h): every opponent of the controller who is still in the game loses it, unless an opponent is
/// protected by "You can't lose the game and your opponents can't win the game." (MagicLossProtection), which stops the win.
/// </summary>
internal sealed class WinGameEffect : EffectComponent
{
    public override string Id => "win-the-game";
    public override string Describe() => "you win the game";

    public override void Resolve(EffectContext context)
    {
        // CR 810.8a: with shared team turns the controller's teammates win with them, so only the other
        // team's players are opponents who lose.
        var opponents = context.State.Players.Where(player => player.Id != context.Controller && !player.HasLost
            && context.State.TurnTeamOf(context.Controller)?.Contains(player.Id) != true).Select(player => player.Id).ToArray();
        if (opponents.Any(opponent => MagicLossProtection.PreventsGameLoss(context.State, opponent)))
        {
            context.Log("An opponent can't lose the game, so the controller can't win it.");
            return;
        }
        foreach (var opponent in opponents)
            context.Runtime.PlayerLost(opponent, $"{context.Controller} won the game.");
    }
}
