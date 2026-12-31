// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using System.Text.RegularExpressions;
using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

public static partial class SpellInterpreter
{
    [GeneratedRegex(@"\ASurveil\b", RegexOptions.IgnoreCase)]
    private static partial Regex SurveilDrawStart();

    [GeneratedRegex(@"\A(?:Surveil 1\.(?: \(Look at the top card of your library\. You may put (?:it|that card) into your graveyard\.\))?|Look at the top card of your library\. You may put that card into your graveyard\.)[\s$]+Draw a card\.\z", RegexOptions.IgnoreCase)]
    private static partial Regex SurveilOneDrawText();

    private static bool TryReadSurveilOneDraw(CardDefinition definition, MagicMana.ManaCost? cost, out ICardAbility? ability)
    {
        ability = null;
        var text = definition.OracleText.Trim();
        var complete = SurveilOneDrawText().IsMatch(text);
        // Exact older Consider look wording is accepted; other Look programs retain their own reader.
        if (!complete && !SurveilDrawStart().IsMatch(text)) return false;
        if (!complete || definition.Types.Count == 0 || definition.Types.Any(type =>
                type != MagicCardTypes.Instant && type != MagicCardTypes.Sorcery)) return true;
        ability = new ActivatedAbility($"{definition.Id}:spell", $"Cast {definition.Name}",
            new ICost[] { new MagicManaCost(cost ?? new MagicMana.ManaCost(definition.ManaValue, Array.Empty<MagicColors>())) },
            Array.Empty<ITargetSpec>(), new IEffect[] { new SurveilOneEffect(), new DrawCardsEffect(1) }, definition.OracleText);
        return true;
    }
}
