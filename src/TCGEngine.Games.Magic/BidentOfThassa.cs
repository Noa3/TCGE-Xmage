// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>
/// "Creatures your opponents control attack this turn if able." (Bident of Thassa): a this-turn
/// goad on every creature the controller's opponents control — the goad stamp expiring at the
/// end of the current turn (the must-attack requirement itself is unenforced engine-wide, as
/// documented on <see cref="Goad"/>).</summary>
internal sealed class OpponentsAttackThisTurnEffect : EffectComponent
{
    public override string Id => "opponents-attack-this-turn";
    public override string Describe() => "creatures your opponents control attack this turn if able";

    public override void Resolve(EffectContext context)
    {
        var goaded = 0;
        foreach (var creature in context.State.Battlefields
                     .Where(card => card.Controller != context.Controller
                         && MagicRules.HasCurrentType(context.State, card.Id, MagicCardTypes.Creature))
                     .ToArray())
        {
            Goad.Apply(creature, context.State.TurnNumber);
            goaded++;
        }
        context.Log(goaded == 0
            ? $"{context.Controller} goads nothing."
            : $"{context.Controller} forces {goaded} opposing creature(s) to attack this turn if able.");
    }
}
