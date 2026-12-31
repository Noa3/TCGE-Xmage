// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using System.Text.RegularExpressions;
using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

public static partial class SpellInterpreter
{
    [GeneratedRegex(@"\ACounter target spell\.(?:\s|\$)+Its controller loses 3 life and you gain 3 life\.\z", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex CounterLifeDrainText();

    private static bool TryReadCounterLifeDrain(CardDefinition definition, MagicMana.ManaCost? cost, out ICardAbility? ability)
    {
        ability = null;
        if (!CounterLifeDrainText().IsMatch(definition.OracleText.Trim())) return false;
        if (definition.Types.Count != 1 || !definition.HasType(MagicCardTypes.Instant)
            || definition.PrintedManaCost != "{W}{U}{U}{B}" || !MagicPrintedManaCost.IsSupported(definition)) return true;
        ability = new ActivatedAbility($"{definition.Id}:spell", $"Cast {definition.Name}",
            [new MagicManaCost(cost ?? new MagicMana.ManaCost(0, [MagicColors.White, MagicColors.Blue, MagicColors.Blue, MagicColors.Black]))],
            [new StackTargetSpec("target spell", (_, entry) => entry.Kind == StackItemKind.Spell)],
            [new CounterTargetSpellEffect(0), new LoseLifeStackControllerEffect(3), new ChangeLifeEffect(3)], definition.OracleText);
        return true;
    }
}
