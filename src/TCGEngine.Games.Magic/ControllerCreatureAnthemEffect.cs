// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

internal sealed class ControllerCreatureAnthemEffect(bool attackingOnly, bool drawnCount = false) : EffectComponent
{
    internal bool AttackingOnly { get; } = attackingOnly;
    /// <summary>"Creatures you control get +X/+X, where X is the number of cards you've drawn
    /// this turn." (Knowledge Is Power): the bonus is the controller's drawn-this-turn count,
    /// read live from the resource mirror instead of a flat +1.</summary>
    internal bool DrawnCount { get; } = drawnCount;
    public override string Id => DrawnCount ? "controller_creature_anthem:drawn"
        : AttackingOnly ? "controller_attacking_creature_anthem:1:0" : "controller_creature_anthem:1:1";
    public override string Describe() => DrawnCount
        ? "creatures you control get +X/+X, where X is the number of cards you've drawn this turn"
        : AttackingOnly ? "attacking creatures you control get +1/+0" : "creatures you control get +1/+1";

    // This is a battlefield rule, not an instruction to stamp modifiers at spell resolution.
    public override void Resolve(EffectContext ctx) { }

    internal static int BoardBonusFor(MatchState state, CardInstanceId creature, bool toughness)
    {
        if (state.Cards.TryGet(creature) is not { Zone.Kind: ZoneKind.Battlefield } recipient
            || !MagicRules.HasCurrentType(state, creature, MagicCardTypes.Creature))
            return 0;

        var receivesAttackingBonus = !toughness && recipient.IsAttacking;
        var total = 0;
        foreach (var source in state.Battlefields)
        {
            // A face-down permanent has no underlying printed abilities. Team and ownership are
            // irrelevant: "you" is the source's current controller.
            if (source.IsFaceDown || source.Controller != recipient.Controller) continue;
            var definition = state.Cards.GetDefinition(source.Id);
            if (ControllerAnthemRecipe.Knows(definition.Name)
                && MagicCardPool.StaticEffectsOf(definition) is [ControllerCreatureAnthemEffect effect]
                && (!effect.AttackingOnly || receivesAttackingBonus))
                total += effect.DrawnCount
                    ? state.Player(source.Controller).Resources[InterveningIfGate.CardsDrawnTurnKey]
                    : 1;
        }
        return total;
    }
}
