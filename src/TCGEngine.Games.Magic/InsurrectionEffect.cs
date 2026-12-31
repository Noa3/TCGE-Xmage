// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>
/// "Untap all creatures and gain control of them until end of turn. They gain haste until end of
/// turn." (Insurrection): recipients are every creature on the battlefield as the sorcery resolves
/// (CR 611.2c); each is untapped, taken under the caster's control until end of turn, and granted
/// haste until end of turn.
/// </summary>
internal sealed class InsurrectionEffect : EffectComponent
{
    public override string Id => "magic:insurrection";
    public override string Describe() =>
        "untap all creatures and gain control of them until end of turn; they gain haste until end of turn";

    public override void Resolve(EffectContext context)
    {
        var creatures = context.State.Battlefields
            .Where(card => MagicRules.HasCurrentType(context.State, card.Id, MagicCardTypes.Creature))
            .OrderBy(card => card.Id.Value).ToArray();
        foreach (var creature in creatures)
        {
            if (creature.IsTapped) context.Runtime.Untap(creature.Id);
            ControlUntilEndOfTurn.Take(context.State, creature, context.Controller, tapWhenControlEnds: false);
            GrantKeywordUntilEndOfTurnEffect.TryGrant(creature, MagicKeywords.Haste, context.State.TurnNumber);
        }
        context.Log($"All {creatures.Length} creature(s) are untapped and under {context.Controller}'s control until end of turn and gain haste.");
    }
}
