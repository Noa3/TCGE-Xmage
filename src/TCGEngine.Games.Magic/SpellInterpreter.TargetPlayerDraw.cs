// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using System.Text.RegularExpressions;
using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

public static partial class SpellInterpreter
{
    [GeneratedRegex(@"\ATarget player draws (?:a card|(?<count>two|three|four|five|six|seven|eight|nine|ten|eleven|twelve|thirteen|fourteen|fifteen|sixteen|seventeen|eighteen|nineteen|twenty|[1-9]\d{0,2}) cards)(?: and loses (?<life>[1-9]\d{0,2}) life)?\.\z", RegexOptions.IgnoreCase)]
    private static partial Regex TargetPlayerDrawText();

    private static bool TryReadTargetPlayerDraw(CardDefinition definition, MagicMana.ManaCost? cost, out ICardAbility? ability)
    {
        ability = null;
        var text = definition.OracleText.Trim();
        if (!text.StartsWith("Target player draws ", StringComparison.OrdinalIgnoreCase)) return false;
        var match = TargetPlayerDrawText().Match(text);
        if (!match.Success || definition.Types.Count != 1
            || definition.Types[0] is not (MagicCardTypes.Instant or MagicCardTypes.Sorcery)) return true;
        var count = match.Groups["count"].Success ? Number(match.Groups["count"].Value) : 1;
        IEffect[] effects = match.Groups["life"].Success
            ? [new DrawTargetPlayerEffect(count), new LoseLifeTargetPlayerEffect(int.Parse(match.Groups["life"].Value, System.Globalization.CultureInfo.InvariantCulture))]
            : [new DrawTargetPlayerEffect(count)];
        ability = new ActivatedAbility($"{definition.Id}:spell", $"Cast {definition.Name}",
            [new MagicManaCost(cost ?? new MagicMana.ManaCost(definition.ManaValue, []))],
            [new PlayerTargetSpec()], effects, definition.OracleText);
        return true;
    }
}
