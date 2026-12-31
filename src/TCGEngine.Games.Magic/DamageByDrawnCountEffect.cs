// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>"... deals damage to that player equal to the number of cards they have drawn
/// this turn." (Cerebral Vortex): damage scaled by the targeted player's drawn-this-turn
/// count (the resource mirror), read as the spell resolves — after that player's draws
/// from this spell itself.</summary>
internal sealed class DamageByDrawnCountEffect : EffectComponent
{
    public override string Id => "magic:damage-target-player-by-drawn-count";
    public override string Describe() =>
        "deals damage to that player equal to the number of cards they have drawn this turn";

    public override void Resolve(EffectContext context)
    {
        if (context.PlayerTargetOrNull(0) is not { } player) return;
        var count = context.State.Player(player.Id).Resources[InterveningIfGate.CardsDrawnTurnKey];
        if (count <= 0)
        {
            context.Log("That player has drawn no cards this turn, so no damage is dealt.");
            return;
        }
        var dealt = context.Runtime.DealDamageToPlayer(
            new PlayerDamage(context.Resolution.Source, context.Controller, player.Id, count));
        if (dealt > 0) context.Log($"Deal {dealt} damage to {player.Id}.");
    }
}
