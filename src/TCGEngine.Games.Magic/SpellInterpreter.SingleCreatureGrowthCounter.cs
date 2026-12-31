// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

public static partial class SpellInterpreter
{
    private static bool TryReadSingleCreatureGrowthCounter(CardDefinition definition, MagicMana.ManaCost? cost, out ICardAbility? ability)
    {
        ability = null;
        if (!definition.HasType(MagicCardTypes.Instant) && !definition.HasType(MagicCardTypes.Sorcery)) return false;
        var text = definition.OracleText.Trim();
        if (!text.StartsWith("Put a +1/+1 counter", StringComparison.OrdinalIgnoreCase)) return false;
        // Own the complete clause so optional recipients, morbid/extra instructions,
        // alternate costs or additional fields cannot silently become plain growth.
        if (definition.Types.Count != 1 || !text.Equals("Put a +1/+1 counter on target creature.", StringComparison.OrdinalIgnoreCase)) return true;
        ability = new ActivatedAbility($"{definition.Id}:spell", $"Cast {definition.Name}",
            [new MagicManaCost(cost ?? new MagicMana.ManaCost(definition.ManaValue, []))],
            [MagicTargets.Creature], [new AddCounterEffect(MagicCounters.PlusOnePlusOne)], definition.OracleText);
        return true;
    }
}
