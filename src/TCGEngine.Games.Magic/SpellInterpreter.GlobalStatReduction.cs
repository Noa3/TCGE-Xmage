// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using System.Text.RegularExpressions;
using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

public static partial class SpellInterpreter
{
    [GeneratedRegex(@"\AAll creatures get -\d+/-\d+", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex GlobalStatReductionStart();

    [GeneratedRegex(@"\AAll creatures get -(?<power>1|2|4)/-(?<toughness>0|1|2|4) until end of turn\.(?<scry> Scry 1\.)?\z", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex GlobalStatReductionText();

    private static bool TryReadGlobalStatReduction(CardDefinition definition, MagicMana.ManaCost? cost, out ICardAbility? ability)
    {
        ability = null;
        if (!definition.HasType(MagicCardTypes.Instant) && !definition.HasType(MagicCardTypes.Sorcery)) return false;
        var text = definition.OracleText.Trim();
        if (!GlobalStatReductionStart().IsMatch(text)) return false;
        var match = GlobalStatReductionText().Match(text);
        if (!match.Success || definition.Types.Count != 1 || !MagicPrintedManaCost.IsSupported(definition)) return true;
        var power = int.Parse(match.Groups["power"].Value, System.Globalization.CultureInfo.InvariantCulture);
        var toughness = int.Parse(match.Groups["toughness"].Value, System.Globalization.CultureInfo.InvariantCulture);
        // Bounded complete cost/program combinations exclude the separately represented Rags half.
        if ((power, toughness, definition.PrintedManaCost) is not ((1, 1, "{1}{B}") or (2, 2, "{1}{B}{B}")
            or (4, 4, "{2}{B}{B}") or (1, 0, "{B}") or (2, 0, "{B}"))) return true;
        var scry = match.Groups["scry"].Success;
        if (scry && (power, toughness, definition.PrintedManaCost) != (2, 2, "{1}{B}{B}")) return true;
        ability = new ActivatedAbility($"{definition.Id}:spell", $"Cast {definition.Name}",
            [new MagicManaCost(cost ?? new MagicMana.ManaCost(definition.ManaValue, []))], [],
            scry ? new IEffect[] { new ModifyAllCreatureStatsEffect(-power, -toughness), new ScryOneEffect() }
                : [new ModifyAllCreatureStatsEffect(-power, -toughness)], definition.OracleText);
        return true;
    }
}
