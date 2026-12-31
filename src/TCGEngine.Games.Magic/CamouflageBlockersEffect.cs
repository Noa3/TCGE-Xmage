// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>Replaces blocker declarations for the rest of the current turn.</summary>
public sealed class CamouflageBlockersEffect : EffectComponent
{
    private const string TurnKey = "magic.camouflage.blockers.turn";

    public override string Id => "camouflage:blockers-until-eot";
    public override string Describe() => "replace blocker declarations with randomly assigned piles this turn";

    public override void Resolve(EffectContext ctx)
    {
        // The replacement belongs to the turn, not to the spell controller or a single combat.
        var turnOwner = ctx.State.Player(ctx.State.ActivePlayer);
        SetTurn(turnOwner, ctx.State.TurnNumber, ctx.Runtime);
    }

    internal static bool Applies(MatchState state) => state.TurnNumber > 0
        && state.Player(state.ActivePlayer).Resources[TurnKey] == state.TurnNumber;

    internal static void Expire(MatchState state, IEffectRuntime runtime)
    {
        var turnOwner = state.Player(state.ActivePlayer);
        if (turnOwner.Resources[TurnKey] > 0)
            SetTurn(turnOwner, 0, runtime);
    }

    private static void SetTurn(PlayerState player, int turn, IEffectRuntime runtime)
    {
        var before = player.Resources[TurnKey];
        if (before == turn) return;
        player.Resources.Set(TurnKey, turn);
        runtime.Emit(new ResourceChangedEvent(player.Id, TurnKey, before, turn));
    }
}
