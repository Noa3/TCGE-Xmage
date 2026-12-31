// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using System.Text.RegularExpressions;
using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

public static partial class SpellInterpreter
{
    [GeneratedRegex(@"\ATarget creature can't block this turn\.(?:\s+|\s*\${1,2}\s*)Draw a card\.\z",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex CannotBlockCantripText();

    private static bool TryReadCannotBlockCantrip(CardDefinition definition, MagicMana.ManaCost? cost, out ICardAbility? ability)
    {
        ability = null;
        var text = definition.OracleText.Trim();
        if (!text.StartsWith("Target creature can't block", StringComparison.OrdinalIgnoreCase)) return false;
        // Own the complete prefix: a different duration, face or unread follow-up is not this recipe.
        if (!CannotBlockCantripText().IsMatch(text) || definition.Types.Count != 1
            || !definition.HasType(MagicCardTypes.Instant) && !definition.HasType(MagicCardTypes.Sorcery)
            || !MagicPrintedManaCost.IsSupported(definition)) return true;
        ability = new ActivatedAbility($"{definition.Id}:spell", $"Cast {definition.Name}",
            [new MagicManaCost(cost ?? new MagicMana.ManaCost(definition.ManaValue, []))],
            [TargetFor("creature")], [new CannotBlockUntilEndOfTurnEffect(), new DrawCardsEffect(1)], definition.OracleText);
        return true;
    }
}
