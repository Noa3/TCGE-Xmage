// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

public static partial class SpellInterpreter
{
    private static bool TryReadCombatCreatureDamage(CardDefinition definition, MagicMana.ManaCost? cost, out ICardAbility? ability)
    {
        ability = null;
        if (!definition.HasType(MagicCardTypes.Instant) && !definition.HasType(MagicCardTypes.Sorcery)) return false;
        var text = definition.OracleText.Trim();
        if (!text.StartsWith(definition.Name + " deals ", StringComparison.OrdinalIgnoreCase)
            || !text.Contains("target attacking or blocking", StringComparison.OrdinalIgnoreCase)) return false;
        if (definition.Types.Count != 1 || !MagicPrintedManaCost.IsSupported(definition)
            || !text.Equals(definition.Name + " deals 4 damage to target attacking or blocking creature.", StringComparison.OrdinalIgnoreCase)) return true;
        var target = new TargetSpec("target attacking or blocking creature", (state, id) =>
        {
            var card = state.Cards.TryGet(id);
            return card is not null && card.Zone.Kind == ZoneKind.Battlefield
                && MagicRules.HasCurrentType(state, id, MagicCardTypes.Creature)
                && state.PhaseContext is MagicCombatContext combat
                && (card.IsAttacking && combat.OnAttackingSide(card.Controller) && combat.Attackers.Contains(id)
                    || combat.OnDefendingSide(card.Controller) && combat.BlockingCreatures?.Contains(id) == true);
        });
        ability = new ActivatedAbility($"{definition.Id}:spell", $"Cast {definition.Name}",
            new ICost[] { new MagicManaCost(cost ?? new MagicMana.ManaCost(definition.ManaValue, Array.Empty<MagicColors>())) },
            new[] { target }, new IEffect[] { new DamageTargetEffect(4) }, definition.OracleText);
        return true;
    }
}
