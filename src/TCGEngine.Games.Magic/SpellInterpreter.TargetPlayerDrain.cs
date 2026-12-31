// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using System.Globalization;
using System.Text.RegularExpressions;
using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

public static partial class SpellInterpreter
{
    [GeneratedRegex(@"\ATarget player loses (?<life>3|4) life and you gain \k<life> life\.\z", RegexOptions.IgnoreCase)]
    private static partial Regex TargetPlayerDrainText();

    [GeneratedRegex(@"\ATarget player loses\b", RegexOptions.IgnoreCase)]
    private static partial Regex TargetPlayerDrainStart();

    private static bool TryReadTargetPlayerDrain(CardDefinition definition, MagicMana.ManaCost? cost, out ICardAbility? ability)
    {
        ability = null;
        if (!definition.HasType(MagicCardTypes.Instant) && !definition.HasType(MagicCardTypes.Sorcery)) return false;
        var text = definition.OracleText.Trim();
        if (!TargetPlayerDrainStart().IsMatch(text)) return false;
        var match = TargetPlayerDrainText().Match(text);
        // Own the entire prefix: an unread quantity, qualifier or tail must not become self-only healing.
        if (!match.Success || definition.Types.Count != 1) return true;
        var amount = int.Parse(match.Groups["life"].Value, CultureInfo.InvariantCulture);
        ability = new ActivatedAbility($"{definition.Id}:spell", $"Cast {definition.Name}",
            [new MagicManaCost(cost ?? new MagicMana.ManaCost(definition.ManaValue, []))],
            [new PlayerTargetSpec()], [new LoseLifeTargetPlayerEffect(amount), new ChangeLifeEffect(amount)], definition.OracleText);
        return true;
    }
}
