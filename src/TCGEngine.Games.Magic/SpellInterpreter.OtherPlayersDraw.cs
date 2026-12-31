// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using System.Text.RegularExpressions;
using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

public static partial class SpellInterpreter
{
    [GeneratedRegex(@"\AYou draw two cards, then each other player draws a card\.\z", RegexOptions.IgnoreCase)]
    private static partial Regex OtherPlayersDrawText();

    [GeneratedRegex(@"\AYou draw \S+ cards?, then each other player draws\b", RegexOptions.IgnoreCase)]
    private static partial Regex OtherPlayersDrawStart();

    private static bool TryReadOtherPlayersDraw(CardDefinition definition, MagicMana.ManaCost? cost, out ICardAbility? ability)
    {
        ability = null;
        if (!definition.HasType(MagicCardTypes.Instant) && !definition.HasType(MagicCardTypes.Sorcery)) return false;
        var text = definition.OracleText.Trim();
        if (!OtherPlayersDrawStart().IsMatch(text)) return false;
        if (!OtherPlayersDrawText().IsMatch(text)) return true;
        ability = new ActivatedAbility($"{definition.Id}:spell", $"Cast {definition.Name}",
            new ICost[] { new MagicManaCost(cost ?? new MagicMana.ManaCost(definition.ManaValue, Array.Empty<MagicColors>())) },
            Array.Empty<ITargetSpec>(), new IEffect[] { new DrawCardsEffect(2), new DrawOtherPlayersEffect() }, definition.OracleText);
        return true;
    }
}
