// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

public static partial class SpellInterpreter
{
    private static bool TryReadRegenerateCreature(CardDefinition definition, MagicMana.ManaCost? cost, out ICardAbility? ability)
    {
        ability = null;
        var text = definition.OracleText.Trim();
        if (!text.StartsWith("Regenerate target creature", StringComparison.OrdinalIgnoreCase)) return false;
        if (definition.Types.Count != 1 || !definition.HasType(MagicCardTypes.Instant)
            || !MagicPrintedManaCost.IsSupported(definition)
            || !text.Equals("Regenerate target creature.", StringComparison.OrdinalIgnoreCase)) return true;
        var target = new TargetSpec("target creature", (state, id) =>
            state.Cards.TryGet(id) is { Zone.Kind: ZoneKind.Battlefield } card
            && MagicRules.HasCurrentType(state, id, MagicCardTypes.Creature));
        ability = new ActivatedAbility($"{definition.Id}:spell", $"Cast {definition.Name}",
            new ICost[] { new MagicManaCost(cost ?? new MagicMana.ManaCost(definition.ManaValue, Array.Empty<MagicColors>())) },
            new[] { target }, new IEffect[] { new RegenerateTargetEffect() }, definition.OracleText);
        return true;
    }
}
