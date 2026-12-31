// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using System.Text.RegularExpressions;
using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

public static partial class SpellInterpreter
{
    [GeneratedRegex(@"\ACreatures? your opponents control get -", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex OpponentStatReductionStart();

    [GeneratedRegex(@"\ACreatures your opponents control get -(?<power>1|4)/-(?<toughness>0|1) until end of turn\.\z", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex OpponentStatReductionText();

    private static bool TryReadOpponentStatReduction(CardDefinition definition, MagicMana.ManaCost? cost, out ICardAbility? ability)
    {
        ability = null;
        if (!definition.HasType(MagicCardTypes.Instant) && !definition.HasType(MagicCardTypes.Sorcery)) return false;
        var text = definition.OracleText.Trim();
        if (!OpponentStatReductionStart().IsMatch(text)) return false;
        var match = OpponentStatReductionText().Match(text);
        if (!match.Success || definition.Types.Count != 1 || !MagicPrintedManaCost.IsSupported(definition)) return true;
        var power = int.Parse(match.Groups["power"].Value, System.Globalization.CultureInfo.InvariantCulture);
        var toughness = int.Parse(match.Groups["toughness"].Value, System.Globalization.CultureInfo.InvariantCulture);
        // The -2/-0 sentence also occurs on an MDFC face; this reader does not resolve card layouts.
        if ((power, toughness, definition.PrintedManaCost) is not ((1, 1, "{1}{B}{B}") or (1, 1, "{2}{B}") or (4, 0, "{2}{U}"))) return true;
        ability = new ActivatedAbility($"{definition.Id}:spell", $"Cast {definition.Name}",
            [new MagicManaCost(cost ?? new MagicMana.ManaCost(definition.ManaValue, []))], [],
            [new ModifyOpponentCreatureStatsEffect(-power, -toughness)], definition.OracleText);
        return true;
    }
}
