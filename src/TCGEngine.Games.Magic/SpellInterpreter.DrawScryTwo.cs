// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using System.Text.RegularExpressions;
using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

public static partial class SpellInterpreter
{
    [GeneratedRegex(@"\ADraw a card\.[\s$]+Scry 2\.(?: \((?:To scry 2, look at the top two cards of your library, then put any number of them on the bottom of your library and the rest on top in any order\.|Look at the top two cards of your library, then put any number of them on the bottom of your libary and the rest of top in any order\.)\))?\z", RegexOptions.IgnoreCase)]
    private static partial Regex DrawScryTwoText();

    private static bool TryReadDrawScryTwo(CardDefinition definition, MagicMana.ManaCost? cost, out ICardAbility? ability)
    {
        ability = null;
        if (!DrawScryTwoText().IsMatch(definition.OracleText.Trim())) return false;
        // Accept only the observed complete programs, including the catalogue's literal reminder typo.
        // The existing scry-prefix guard retains ownership/refusal of unread draw-then-scry siblings.
        if (definition.Types.Count == 0 || definition.Types.Any(type =>
                type != MagicCardTypes.Instant && type != MagicCardTypes.Sorcery)) return true;
        ability = new ActivatedAbility($"{definition.Id}:spell", $"Cast {definition.Name}",
            new ICost[] { new MagicManaCost(cost ?? new MagicMana.ManaCost(definition.ManaValue, Array.Empty<MagicColors>())) },
            Array.Empty<ITargetSpec>(), new IEffect[] { new DrawCardsEffect(1), new ScryTwoEffect() }, definition.OracleText);
        return true;
    }
}
