// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>
/// "Each opponent loses life equal to the life they lost this turn." (Warlock Class level 3): every
/// opponent loses that much, read off the per-player life-lost-this-turn total recorded as damage
/// and life loss happen. Amounts are read for every opponent before any life changes hands.
/// </summary>
internal sealed class LoseLifeLostThisTurnEffect : EffectComponent
{
    public override string Id => "lose-life-lost-this-turn";

    public override string Describe() => "each opponent loses life equal to the life they lost this turn";

    public override void Resolve(EffectContext context)
    {
        var amounts = context.State.OpponentsOf(context.Controller)
            .Select(opponent => (Opponent: opponent.Id, Amount: opponent.Resources[InterveningIfGate.LifeLostTurnKey]))
            .Where(pair => pair.Amount > 0).ToArray();
        foreach (var (opponent, amount) in amounts)
            context.Runtime.LoseLife(opponent, amount);
    }
}
