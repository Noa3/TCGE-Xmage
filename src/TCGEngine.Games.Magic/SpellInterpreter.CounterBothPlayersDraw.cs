// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using System.Text.RegularExpressions;
using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

public static partial class SpellInterpreter
{
    [GeneratedRegex(@"\ACounter target spell\.(?:\s+|\s*\${1,2}\s*)Its controller draws a card\."
        + @"(?:\s+|\s*\${1,2}\s*)Draw a card\.\z", RegexOptions.IgnoreCase)]
    private static partial Regex CounterBothPlayersDrawText();

    [GeneratedRegex(@"\ACounter target spell\.(?:\s+|\s*\${1,2}\s*)Its controller draws\b", RegexOptions.IgnoreCase)]
    private static partial Regex CounterBothPlayersDrawStart();

    private static bool TryReadCounterBothPlayersDraw(CardDefinition definition, MagicMana.ManaCost? cost, out ICardAbility? ability)
    {
        ability = null;
        var text = definition.OracleText.Trim();
        if (!CounterBothPlayersDrawStart().IsMatch(text)) return false;
        if (definition.Types.Count == 0 || definition.Types.Any(type =>
                type != MagicCardTypes.Instant && type != MagicCardTypes.Sorcery)
            || !CounterBothPlayersDrawText().IsMatch(text)) return true;
        var target = new StackTargetSpec("target spell", (_, entry) => entry.Kind == StackItemKind.Spell);
        ability = new ActivatedAbility($"{definition.Id}:spell", $"Cast {definition.Name}",
            new ICost[] { new MagicManaCost(cost ?? new MagicMana.ManaCost(definition.ManaValue, Array.Empty<MagicColors>())) },
            new[] { target }, new IEffect[] { new CounterTargetSpellEffect(0), new DrawStackControllerEffect(0), new DrawCardsEffect(1) },
            definition.OracleText);
        return true;
    }
}
