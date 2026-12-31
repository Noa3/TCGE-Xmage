// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>Records the resolving player's life-for-mana permission for the current turn.</summary>
internal sealed class ChannelPermissionEffect : EffectComponent
{
    internal const string TurnKey = "magic.channel.life-for-mana.turn";
    public override string Id => "channel:life-for-mana-until-eot";
    public override string Describe() => "allow the spell's controller to pay life for colorless mana this turn";

    public override void Resolve(EffectContext ctx) => SetTurn(ctx.State.Player(ctx.Controller), ctx.State.TurnNumber, ctx.Runtime);

    internal static void Expire(MatchState state, IEffectRuntime runtime)
    {
        foreach (var player in state.Players)
            if (player.Resources[TurnKey] > 0 && player.Resources[TurnKey] <= state.TurnNumber)
                SetTurn(player, 0, runtime);
    }

    internal static void SetTurn(PlayerState player, int turn, IEffectRuntime runtime)
    {
        var before = player.Resources[TurnKey];
        if (before == turn) return;
        player.Resources.Set(TurnKey, turn);
        runtime.Emit(new ResourceChangedEvent(player.Id, TurnKey, before, turn));
    }
}
