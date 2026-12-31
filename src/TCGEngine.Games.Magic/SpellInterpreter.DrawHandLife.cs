// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using System.Text.RegularExpressions;
using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

public static partial class SpellInterpreter
{
    [GeneratedRegex(@"\ADraw a card, then you gain life equal to the number of cards in your hand\.\z", RegexOptions.IgnoreCase)]
    private static partial Regex DrawHandLifeText();

    [GeneratedRegex(@"\ADraw \S+ cards?, then you gain life equal to\b", RegexOptions.IgnoreCase)]
    private static partial Regex DrawHandLifeStart();

    private static bool TryReadDrawHandLife(CardDefinition definition, MagicMana.ManaCost? cost, out ICardAbility? ability)
    {
        ability = null;
        if (!definition.HasType(MagicCardTypes.Instant) && !definition.HasType(MagicCardTypes.Sorcery)) return false;
        var text = definition.OracleText.Trim();
        if (!DrawHandLifeStart().IsMatch(text)) return false;
        if (!DrawHandLifeText().IsMatch(text)) return true; // Refuse unread tails rather than execute only the draw.
        ability = new ActivatedAbility($"{definition.Id}:spell", $"Cast {definition.Name}",
            new ICost[] { new MagicManaCost(cost ?? new MagicMana.ManaCost(definition.ManaValue, Array.Empty<MagicColors>())) },
            Array.Empty<ITargetSpec>(), new IEffect[] { new DrawCardsEffect(1), new ChangeLifeEffect(new CountCardsInHand()) },
            definition.OracleText);
        return true;
    }
}
