// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using System.Text.RegularExpressions;
using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

public static partial class SpellInterpreter
{
    [GeneratedRegex(@"\AYou draw (?<count>two|three) cards and (?:you )?lose (?<life>2|3) life\.\z", RegexOptions.IgnoreCase)]
    private static partial Regex DrawLifeLossText();

    [GeneratedRegex(@"\AYou draw \S+ cards?(?:,| and\b)", RegexOptions.IgnoreCase)]
    private static partial Regex CompoundSelfDrawStart();

    private static bool TryReadDrawLifeLoss(CardDefinition definition, MagicMana.ManaCost? cost, out ICardAbility? ability)
    {
        ability = null;
        if (!definition.HasType(MagicCardTypes.Instant) && !definition.HasType(MagicCardTypes.Sorcery)) return false;
        var text = definition.OracleText.Trim();
        if (!CompoundSelfDrawStart().IsMatch(text)) return false;
        var match = DrawLifeLossText().Match(text);
        if (!match.Success) return true; // Refuse unread quantities/tails, not a cheaper draw-only spell.
        var count = match.Groups["count"].Value.Equals("two", StringComparison.OrdinalIgnoreCase) ? 2 : 3;
        var life = match.Groups["life"].Value == "2" ? 2 : 3;
        if (count != life) return true;
        ability = new ActivatedAbility($"{definition.Id}:spell", $"Cast {definition.Name}",
            new ICost[] { new MagicManaCost(cost ?? new MagicMana.ManaCost(definition.ManaValue, Array.Empty<MagicColors>())) },
            Array.Empty<ITargetSpec>(), new IEffect[] { new DrawCardsEffect(count), new ChangeLifeEffect(-life) }, definition.OracleText);
        return true;
    }
}
