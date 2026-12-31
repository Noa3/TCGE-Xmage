// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using System.Globalization;
using System.Text.RegularExpressions;
using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

public static partial class SpellInterpreter
{
    private static bool TryReadPlainCreatureSweep(CardDefinition definition, MagicMana.ManaCost? cost, out ICardAbility? ability)
    {
        ability = null;
        if (!definition.HasType(MagicCardTypes.Instant) && !definition.HasType(MagicCardTypes.Sorcery)) return false;
        var text = definition.OracleText.Trim();
        if (!text.StartsWith(definition.Name + " deals ", StringComparison.OrdinalIgnoreCase)
            || !text.Contains(" damage to each creature", StringComparison.OrdinalIgnoreCase)) return false;
        // Own the complete sentence: conditions, extra costs and additional effects stay unread.
        var pattern = @"\A" + Regex.Escape(definition.Name) + @" deals (?<amount>[1-9][0-9]*) damage to each creature\.\z";
        var match = Regex.Match(text, pattern, RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
        if (definition.Types.Count != 1 || !match.Success
            || !int.TryParse(match.Groups["amount"].Value, NumberStyles.None, CultureInfo.InvariantCulture, out var amount)) return true;
        ability = new ActivatedAbility($"{definition.Id}:spell", $"Cast {definition.Name}",
            [new MagicManaCost(cost ?? new MagicMana.ManaCost(definition.ManaValue, []))],
            [], [new DamageEachCreatureEffect(amount)], definition.OracleText);
        return true;
    }
}
