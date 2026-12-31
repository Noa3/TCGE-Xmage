// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>Restricts new combat declarations; does not remove a creature from combat.</summary>
internal sealed class CannotAttackOrBlockUntilEndOfTurnEffect : EffectComponent
{
    internal const string Kind = "magic.cannot-attack-or-block-this-turn";
    public override string Id => Kind;
    public override string Describe() => "target creature can't attack or block this turn";

    public override void Resolve(EffectContext context)
    {
        if (context.TargetOrNull(0) is not { Zone.Kind: ZoneKind.Battlefield } target) return;
        var mark = new TurnBoundEffect(Kind, null, context.State.TurnNumber);
        if (!target.TurnBound.Contains(mark)) target.TurnBound.Add(mark);
    }
}
