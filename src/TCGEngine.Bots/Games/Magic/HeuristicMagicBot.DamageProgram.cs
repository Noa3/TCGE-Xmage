// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;
using TCGEngine.Games.Magic;

namespace TCGEngine.Bots;

public sealed partial class HeuristicMagicBot
{
    /// <summary>
    /// A registered spell whose whole program can damage one creature target, optionally
    /// followed by fixed caster life gain, or by making the target damage itself.
    /// </summary>
    /// <remarks>
    /// The self-target filters must judge the whole program: reading only the leading damage would
    /// treat "2 damage to target creature and you gain 2 life" as plain removal and let the bot aim it
    /// at a creature it controls, where the damage is a cost and the life gain never pays for it.
    /// </remarks>
    private static bool IsPositiveDamageSpell(ICardAbility recipe) =>
        recipe.Targets.Count == 1
        && (IsCreatureSelfPowerDamageSpell(recipe)
            || recipe.Effects is [DamageTargetEffect { Amount: StaticValue { Value: > 0 } }]
            || recipe.Effects is
            [
                DamageTargetEffect { Amount: StaticValue { Value: > 0 } },
                ChangeLifeEffect { Value: StaticValue { Value: > 0 }, Who: null }
            ]);

    private static bool IsCreatureSelfPowerDamageSpell(ICardAbility recipe) =>
        recipe.Targets.Count == 1 && recipe.Effects is [CreatureSelfPowerDamageEffect];

    private bool IsUsefulCreatureSelfDamageTarget(PlayerView view, CardInstanceId id,
        IReadOnlyDictionary<CardInstanceId, CardView> cards, IReadOnlySet<CardInstanceId> battlefield) =>
        battlefield.Contains(id) && cards.TryGetValue(id, out var target)
        && target.Types.Contains(MagicCardTypes.Creature) && target.Power > 0
        && target.Controller is { } controller && IsObservedOpponent(view, controller);
}
