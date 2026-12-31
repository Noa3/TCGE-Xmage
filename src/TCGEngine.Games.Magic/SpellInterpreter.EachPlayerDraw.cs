// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using System.Text.RegularExpressions;
using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

public static partial class SpellInterpreter
{
    [GeneratedRegex(@"\AEach player draws (?:a card|(?<count>two|three|four|five|six|seven|eight|nine|ten|eleven|twelve|thirteen|fourteen|fifteen|sixteen|seventeen|eighteen|nineteen|twenty|[1-9]\d{0,2}) cards)\.\z", RegexOptions.IgnoreCase)]
    private static partial Regex EachPlayerDrawText();

    [GeneratedRegex(@"\AEach player draws\b", RegexOptions.IgnoreCase)]
    private static partial Regex EachPlayerDrawStart();

    private static bool TryReadEachPlayerDraw(CardDefinition definition, MagicMana.ManaCost? cost, out ICardAbility? ability)
    {
        ability = null;
        var text = definition.OracleText.Trim();
        if (!EachPlayerDrawStart().IsMatch(text)) return false;
        if (definition.Types.Count == 0 || definition.Types.Any(type => type != MagicCardTypes.Instant && type != MagicCardTypes.Sorcery)
            || EachPlayerDrawText().Match(text) is not { Success: true } match) return true;
        var count = match.Groups["count"].Success ? Number(match.Groups["count"].Value) : 1;
        ability = new ActivatedAbility($"{definition.Id}:spell", $"Cast {definition.Name}",
            new ICost[] { new MagicManaCost(cost ?? new MagicMana.ManaCost(definition.ManaValue, Array.Empty<MagicColors>())) },
            Array.Empty<ITargetSpec>(), new IEffect[] { new DrawEachPlayerEffect(count) }, definition.OracleText);
        return true;
    }
}
