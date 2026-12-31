// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;
using TCGEngine.Games.Magic;

namespace TCGEngine.Bots;

public sealed partial class HeuristicMagicBot
{
    // Recognize only the shared unrestricted creature target and one wholly beneficial stat effect.
    // Mixed effects, debuffs and custom target domains need their own strategic classification.
    private bool IsPlainPositiveStatRecipe(CardDefinition definition)
    {
        if (!_planningPool.HasSpell(definition.Id)) return false;
        var recipe = _planningPool.AsSpellAbility(definition);
        return recipe.Targets.Count == 1 && ReferenceEquals(recipe.Targets[0], MagicTargets.Creature)
            && recipe.Effects is [ModifyStatsEffect { Power: >= 0, Toughness: >= 0 } stats]
            && (stats.Power > 0 || stats.Toughness > 0);
    }

    private static bool IsOwnObservedCreature(PlayerId viewer, CardInstanceId target,
        IReadOnlyDictionary<CardInstanceId, CardView> cards, IReadOnlySet<CardInstanceId> battlefield)
        => battlefield.Contains(target) && cards.TryGetValue(target, out var current)
            && current.Controller == viewer && current.Types.Contains(MagicCardTypes.Creature)
            && !current.Keywords.Any(keyword => string.Equals(keyword, MagicKeywords.Shroud, StringComparison.OrdinalIgnoreCase));
}
