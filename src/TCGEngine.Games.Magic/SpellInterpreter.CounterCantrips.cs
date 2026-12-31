// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using System.Text.RegularExpressions;
using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

public static partial class SpellInterpreter
{
    [GeneratedRegex(@"\ACounter target (?<creature>creature )?spell\."
        + @"(?:\s+|\s*\${1,2}\s*)Draw a card\.\z", RegexOptions.IgnoreCase)]
    private static partial Regex CounterCantripText();

    [GeneratedRegex(@"\ACounter target (?:creature )?spell\."
        + @"(?:\s+|\s*\${1,2}\s*)Draw\b", RegexOptions.IgnoreCase)]
    private static partial Regex CounterCantripStart();

    private static bool TryReadCounterCantrip(CardDefinition definition, MagicMana.ManaCost? cost, out ICardAbility? ability)
    {
        ability = null;
        if (!definition.HasType(MagicCardTypes.Instant) && !definition.HasType(MagicCardTypes.Sorcery)) return false;
        var text = definition.OracleText.Trim(); if (!CounterCantripStart().IsMatch(text)) return false;
        var match = CounterCantripText().Match(text); if (!match.Success) return true;
        var creature = match.Groups["creature"].Success;
        var target = new StackTargetSpec(creature ? "target creature spell" : "target spell",
            creature ? SpellTypeFilter("creature") : (_, entry) => entry.Kind == StackItemKind.Spell);
        ability = new ActivatedAbility($"{definition.Id}:spell", $"Cast {definition.Name}",
            new ICost[] { new MagicManaCost(cost ?? new MagicMana.ManaCost(definition.ManaValue, Array.Empty<MagicColors>())) },
            new[] { target }, new IEffect[] { new CounterTargetSpellEffect(0), new DrawCardsEffect(1) }, definition.OracleText);
        return true;
    }
}
