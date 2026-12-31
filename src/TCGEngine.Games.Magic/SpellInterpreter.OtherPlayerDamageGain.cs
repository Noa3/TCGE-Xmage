// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using System.Text.RegularExpressions;
using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

public static partial class SpellInterpreter
{
    private static bool TryReadOtherPlayerDamageGain(CardDefinition definition, MagicMana.ManaCost? cost, out ICardAbility? ability)
    {
        ability = null;
        if (!definition.HasType(MagicCardTypes.Instant) && !definition.HasType(MagicCardTypes.Sorcery)) return false;
        var text = definition.OracleText.Trim();
        if (!text.StartsWith(definition.Name + " deals ", StringComparison.OrdinalIgnoreCase)
            || !text.Contains(" damage to each other player", StringComparison.OrdinalIgnoreCase)) return false;
        // Own this complete subject. Unread amounts, qualifiers or tails must not become damage-only.
        var pattern = @"\A" + Regex.Escape(definition.Name) + @" deals 2 damage to each other player\. You gain life equal to the damage dealt this way\.\z";
        if (definition.Types.Count != 1 || !Regex.IsMatch(text, pattern, RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)) return true;
        ability = new ActivatedAbility($"{definition.Id}:spell", $"Cast {definition.Name}",
            [new MagicManaCost(cost ?? new MagicMana.ManaCost(definition.ManaValue, []))],
            [], [new DamageOtherPlayersGainLifeEffect(2)], definition.OracleText);
        return true;
    }
}
