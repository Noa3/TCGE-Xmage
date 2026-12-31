// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using System.Globalization;
using System.Text.RegularExpressions;
using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

public static partial class SpellInterpreter
{
    [GeneratedRegex(@"\ATarget player gains? (?<life>[1-9][0-9]*) life\.\z", RegexOptions.IgnoreCase)]
    private static partial Regex TargetPlayerLifeText();

    private static bool TryReadTargetPlayerLife(CardDefinition definition, MagicMana.ManaCost? cost, out ICardAbility? ability)
    {
        ability = null;
        if (!definition.HasType(MagicCardTypes.Instant) && !definition.HasType(MagicCardTypes.Sorcery)) return false;
        var text = definition.OracleText.Trim();
        if (!text.StartsWith("Target player gain", StringComparison.OrdinalIgnoreCase)) return false;
        IDynamicValue value;
        if (Regex.IsMatch(text, @"\ATarget player gains? 2 life for each creature on the battlefield\.\z", RegexOptions.IgnoreCase))
        {
            if (definition.Types.Count != 1 || !definition.HasType(MagicCardTypes.Instant)
                || !MagicPrintedManaCost.IsSupported(definition) || definition.PrintedManaCost != "{3}{W}") return true;
            value = new ScaledValue(new CountBattlefieldCreatures(), 2);
        }
        else
        {
            var match = TargetPlayerLifeText().Match(text);
            if (!match.Success || !int.TryParse(match.Groups["life"].Value, NumberStyles.None,
                    CultureInfo.InvariantCulture, out var life) || life > 1_000_000) return true;
            value = new StaticValue(life);
        }
        ability = new ActivatedAbility($"{definition.Id}:spell", $"Cast {definition.Name}",
            [new MagicManaCost(cost ?? new MagicMana.ManaCost(definition.ManaValue, []))],
            [new PlayerTargetSpec()], [new GainLifeTargetPlayerEffect(value)], definition.OracleText);
        return true;
    }
}
