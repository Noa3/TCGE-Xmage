// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>A duration-limited rule change, not a snapshot of the current creatures or a finite shield.</summary>
public sealed class PreventAllCombatDamageUntilEndOfTurnEffect : EffectComponent
{
    internal const string TurnKey = "magic.prevent-combat-damage.turn";
    public override string Id => "prevent_all_combat_damage:until_eot";
    public override string Describe() => "prevent all combat damage this turn";

    public override void Resolve(EffectContext ctx)
    {
        SetTurn(ctx.State, ctx.Runtime, ctx.Controller, ctx.State.TurnNumber);
        ctx.Log("All combat damage is prevented this turn.");
    }

    // Retained player records keep a resolved effect alive even if its caster subsequently leaves.
    internal static bool Applies(MatchState state) => state.TurnNumber > 0
        && state.Players.Any(player => player.Resources[TurnKey] == state.TurnNumber);

    internal static void Expire(MatchState state, IEffectRuntime runtime)
    {
        foreach (var player in state.Players)
            if (player.Resources[TurnKey] > 0 && player.Resources[TurnKey] <= state.TurnNumber)
                SetTurn(state, runtime, player.Id, 0);
    }

    private static void SetTurn(MatchState state, IEffectRuntime runtime, PlayerId player, int turn)
    {
        var resources = state.Player(player).Resources; var before = resources[TurnKey];
        if (before == turn) return;
        resources.Set(TurnKey, turn);
        runtime.Emit(new ResourceChangedEvent(player, TurnKey, before, turn));
    }
}
