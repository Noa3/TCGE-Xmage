// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>Damage every other living player, then gain life from actual processed damage.</summary>
public sealed class DamageOtherPlayersGainLifeEffect : EffectComponent
{
    public DamageOtherPlayersGainLifeEffect(int amount)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(amount);
        Amount = amount;
    }

    public int Amount { get; }
    public override string Id => $"damage-other-players-gain-life:{Amount}";
    public override string Describe() => $"Deal {Amount} damage to each other player, then gain life equal to damage dealt this way.";

    public override void Resolve(EffectContext ctx)
    {
        // Freeze recipients for this instruction. Other players includes allies, not departed seats.
        var recipients = ctx.State.Players.Where(player => player.Id != ctx.Controller && !player.HasLost).Select(player => player.Id).ToArray();
        long dealt = 0;
        foreach (var recipient in recipients)
            dealt += ctx.Runtime.DealDamageToPlayer(new PlayerDamage(ctx.Resolution.Source, ctx.Controller, recipient, Amount));
        // No mutable result belongs to the printed ability or a later independent resolution.
        MagicRules.GainDamageLife(ctx.State, ctx.Runtime, ctx.Controller, dealt);
    }
}
