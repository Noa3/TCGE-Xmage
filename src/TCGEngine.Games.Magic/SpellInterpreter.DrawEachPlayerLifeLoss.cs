// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using System.Text.RegularExpressions;
using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

public static partial class SpellInterpreter
{
    [GeneratedRegex(@"\ADraw two cards[.](?:\s+|\s*\${1,2}\s*)Each player loses 2 life\.\z", RegexOptions.IgnoreCase)]
    private static partial Regex DrawEachPlayerLifeLossText();

    [GeneratedRegex(@"\ADraw \S+ cards?\.(?:\s+|\s*\${1,2}\s*)Each player loses\b", RegexOptions.IgnoreCase)]
    private static partial Regex DrawEachPlayerLifeLossStart();

    private static bool TryReadDrawEachPlayerLifeLoss(CardDefinition definition, MagicMana.ManaCost? cost, out ICardAbility? ability)
    {
        ability = null;
        if (!definition.HasType(MagicCardTypes.Instant) && !definition.HasType(MagicCardTypes.Sorcery)) return false;
        var text = definition.OracleText.Trim();
        if (!DrawEachPlayerLifeLossStart().IsMatch(text)) return false;
        if (!DrawEachPlayerLifeLossText().IsMatch(text)) return true;
        ability = new ActivatedAbility($"{definition.Id}:spell", $"Cast {definition.Name}",
            new ICost[] { new MagicManaCost(cost ?? new MagicMana.ManaCost(definition.ManaValue, Array.Empty<MagicColors>())) },
            Array.Empty<ITargetSpec>(), new IEffect[] { new DrawCardsEffect(2), new LoseLifeEachPlayerEffect(2) }, definition.OracleText);
        return true;
    }
}
