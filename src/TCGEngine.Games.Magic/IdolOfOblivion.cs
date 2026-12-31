// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>
/// "Activate this ability only if you created a token this turn." (Idol of Oblivion): an activation
/// limit read off the player's created-token turn fact, recorded by MagicRules.OnTokenCreated on the
/// engine's token-creation hook (the last turn on which the player created a token).
/// </summary>
internal sealed class CreatedTokenThisTurnCondition : ICondition
{
    internal const string TurnKey = "magic.created-token-turn";

    public bool IsMet(EffectContext ctx) =>
        ctx.State.TryGetPlayer(ctx.Controller, out var player)
        && player.Resources[TurnKey] == ctx.State.TurnNumber;

    public string Describe() => "you created a token this turn";
}

public sealed partial class MagicRules
{
    /// <summary>Records the current turn as the player's last token-creation turn (Idol of Oblivion's gate).</summary>
    public void OnTokenCreated(MatchState state, PlayerId player, IEffectRuntime runtime)
    {
        if (state.TryGetPlayer(player, out var seat)) seat.Resources.Set(CreatedTokenThisTurnCondition.TurnKey, state.TurnNumber);
    }
}
