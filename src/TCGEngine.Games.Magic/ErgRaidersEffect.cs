// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>
/// "~ deals N damage to you unless it came under your control this turn." (Erg
/// Raiders): the source deals damage to its controller, except on the turn it
/// entered the battlefield under that control. (A permanent stolen after entering
/// in an earlier turn is not excused here — entry turn stands in for coming under
/// control, the case the card is printed for.)
/// </summary>
internal sealed class SourceDamageToControllerUnlessEnteredEffect(int amount) : EffectComponent
{
    internal int Amount { get; } = amount;

    public override string Id => $"source-damage-controller-unless-entered:{Amount}";
    public override string Describe() => $"deals {Amount} damage to you unless it came under your control this turn";

    public override void Resolve(EffectContext context)
    {
        if (context.State.Cards.TryGet(context.Resolution.Source) is not { } source) return;
        if (source.TurnEnteredPlay == context.State.TurnNumber)
        {
            context.Log("It came under your control this turn, so it deals no damage.");
            return;
        }
        if (Amount > 0)
            context.Runtime.DealDamageToPlayer(new PlayerDamage(
                context.Resolution.Source, context.Controller, context.Controller, Amount));
    }
}
