// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>
/// Simulacrum: "You gain life equal to the damage dealt to you this turn. Simulacrum deals damage
/// to target creature you control equal to the damage dealt to you this turn." The amount is the
/// controller's damage-dealt-to-them total this turn (recorded in ApplyPlayerDamage on the
/// player's resources, reset with the other turn facts).
/// </summary>
internal sealed class SimulacrumEffect : EffectComponent
{
    internal const string DamageDealtTurnKey = "magic.turn-damage-dealt-to";

    public override string Id => "simulacrum";
    public override string Describe() =>
        "gain life equal to the damage dealt to you this turn; this spell deals that much damage to target creature you control";

    public override void Resolve(EffectContext context)
    {
        var amount = context.State.Player(context.Controller).Resources[DamageDealtTurnKey];
        if (amount <= 0) return;
        context.Runtime.GainLife(context.Controller, amount);
        context.Log($"{context.Controller} gains {amount} life.");
        if (context.TargetOrNull(0) is { Zone.Kind: ZoneKind.Battlefield } target)
        {
            context.Runtime.DealDamage(target.Id, amount,
                context.State.Cards.GetDefinition(context.Resolution.Source).Name);
            context.Log($"{MagicCardNames.Name(context, target)} is dealt {amount} damage.");
        }
    }
}
