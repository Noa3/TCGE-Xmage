// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>
/// "Untap all creatures you control and all creatures target opponent controls. You and that
/// opponent each gain control of all creatures the other controls until end of turn. Those
/// creatures gain haste until end of turn." (Reins of Power): both armies are snapshotted as the
/// instant resolves (CR 611.2c), untapped, swapped under until-end-of-turn control changes, and
/// granted haste until end of turn.
/// </summary>
internal sealed class ReinsOfPowerEffect : EffectComponent
{
    public override string Id => "magic:reins-of-power";
    public override string Describe() =>
        "untap all creatures you control and all creatures target opponent controls, swap control of them until end of turn; they gain haste until end of turn";

    public override void Resolve(EffectContext context)
    {
        if (context.PlayerTargetOrNull(0) is not { } opponent || opponent.HasLost)
        {
            context.Log("That opponent is no longer in the game.");
            return;
        }
        var mine = context.State.Battlefields
            .Where(card => card.Controller == context.Controller
                && MagicRules.HasCurrentType(context.State, card.Id, MagicCardTypes.Creature))
            .OrderBy(card => card.Id.Value).ToArray();
        var theirs = context.State.Battlefields
            .Where(card => card.Controller == opponent.Id
                && MagicRules.HasCurrentType(context.State, card.Id, MagicCardTypes.Creature))
            .OrderBy(card => card.Id.Value).ToArray();
        foreach (var creature in mine.Concat(theirs))
        {
            if (creature.IsTapped) context.Runtime.Untap(creature.Id);
        }
        foreach (var creature in theirs)
            ControlUntilEndOfTurn.Take(context.State, creature, context.Controller, tapWhenControlEnds: false);
        foreach (var creature in mine)
            ControlUntilEndOfTurn.Take(context.State, creature, opponent.Id, tapWhenControlEnds: false);
        foreach (var creature in mine.Concat(theirs))
            GrantKeywordUntilEndOfTurnEffect.TryGrant(creature, MagicKeywords.Haste, context.State.TurnNumber);
        context.Log($"{context.Controller} and {opponent.Id} swap control of their creatures until end of turn; those creatures gain haste.");
    }
}
