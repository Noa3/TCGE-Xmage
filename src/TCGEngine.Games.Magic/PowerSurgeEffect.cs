// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>
/// "At the beginning of each player's upkeep, Power Surge deals X damage to that
/// player, where X is the number of untapped lands they controlled at the beginning
/// of this turn." (Power Surge): the count is snapshotted as the turn begins,
/// before the untap step, so only lands that stayed untapped through the previous
/// turn count. The snapshot rides on the player's resources (captured in
/// <see cref="Capture"/> from MagicRules.BeginNextTurn).
/// </summary>
internal static class PowerSurgeSnapshot
{
    internal const string Key = "magic.power-surge.untapped-lands";

    internal static void Capture(MatchState state)
    {
        foreach (var player in state.ActivePlayers)
        {
            var count = state.Battlefields.Count(card => card.Controller == player
                && !card.IsTapped && MagicRules.HasCurrentType(state, card.Id, MagicCardTypes.Land));
            state.Player(player).Resources.Set(Key, count);
        }
    }
}

internal sealed class PowerSurgeDamageEffect : EffectComponent, IEventPlayerEffect
{
    public override string Id => "power-surge:untapped-lands";
    public override string Describe() =>
        "Power Surge deals X damage to that player, where X is the number of untapped lands they controlled at the beginning of this turn";

    public override void Resolve(EffectContext ctx)
    {
        if (EventPlayer.Of(ctx) is not { } player) return;
        var amount = ctx.State.Player(player).Resources[PowerSurgeSnapshot.Key];
        if (amount > 0)
            ctx.Runtime.DealDamageToPlayer(new PlayerDamage(ctx.Resolution.Source, ctx.Controller, player, amount));
    }
}
