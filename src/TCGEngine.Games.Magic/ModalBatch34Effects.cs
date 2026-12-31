// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using System.Globalization;
using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>
/// "Prevent all combat damage that would be dealt to you and creatures you control this turn."
/// (You Look Upon the Tarrasque).
/// </summary>
internal sealed class PreventCombatDamageToYouAndControlledCreaturesThisTurnEffect : EffectComponent
{
    internal const string Key = "magic.prevent-combat-damage-own.turn";
    public override string Id => "prevent-combat-damage-to-you-and-controlled-creatures";
    public override string Describe() =>
        "prevent all combat damage that would be dealt to you and creatures you control this turn";

    public override void Resolve(EffectContext context)
    {
        var player = context.State.Player(context.Controller);
        var before = player.Resources[Key];
        var turn = context.State.TurnNumber;
        if (before != turn)
        {
            player.Resources.Set(Key, turn);
            context.Runtime.Emit(new ResourceChangedEvent(player.Id, Key, before, turn));
        }
        context.Log("Combat damage to you and creatures you control is prevented this turn.");
    }

    internal static bool PreventsPlayer(MatchState state, PlayerId player) =>
        state.TurnNumber > 0 && state.Player(player).Resources[Key] == state.TurnNumber;

    internal static bool PreventsPermanent(MatchState state, CardInstanceId id) =>
        state.Cards.TryGet(id) is { Zone.Kind: ZoneKind.Battlefield } card && PreventsPlayer(state, card.Controller);

    internal static void Expire(MatchState state, IEffectRuntime runtime)
    {
        foreach (var player in state.Players)
        {
            var before = player.Resources[Key];
            if (before <= 0 || before > state.TurnNumber) continue;
            player.Resources.Set(Key, 0);
            runtime.Emit(new ResourceChangedEvent(player.Id, Key, before, 0));
        }
    }
}
