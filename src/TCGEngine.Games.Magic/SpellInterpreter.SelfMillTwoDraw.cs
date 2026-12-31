// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using System.Text.RegularExpressions;
using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

public static partial class SpellInterpreter
{
    [GeneratedRegex(@"\A(?:Mill\b|Put the top\b.*\byour library\b)", RegexOptions.IgnoreCase)]
    private static partial Regex SelfMillDrawStart();

    [GeneratedRegex(@"\A(?:Put the top two cards of your library into your graveyard\.|Mill two cards[.])[\s$]+Draw a card\.\z", RegexOptions.IgnoreCase)]
    private static partial Regex SelfMillTwoDrawText();

    private static bool TryReadSelfMillTwoDraw(CardDefinition definition, MagicMana.ManaCost? cost, out ICardAbility? ability)
    {
        ability = null;
        var text = definition.OracleText.Trim();
        if (!SelfMillDrawStart().IsMatch(text)) return false;
        if (!SelfMillTwoDrawText().IsMatch(text) || definition.Types.Count == 0
            || definition.Types.Any(type => type != MagicCardTypes.Instant && type != MagicCardTypes.Sorcery)) return true;
        ability = new ActivatedAbility($"{definition.Id}:spell", $"Cast {definition.Name}",
            new ICost[] { new MagicManaCost(cost ?? new MagicMana.ManaCost(definition.ManaValue, Array.Empty<MagicColors>())) },
            Array.Empty<ITargetSpec>(), new IEffect[] { new SelfMillTwoEffect(), new DrawCardsEffect(1) }, definition.OracleText);
        return true;
    }
}
