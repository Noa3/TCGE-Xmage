// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using System.Text.RegularExpressions;
using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

public static partial class SpellInterpreter
{
    [GeneratedRegex(@"\ATarget (?<subject>player|opponent) (?:puts the top (?<count>five|seven|ten) cards of their library into their graveyard|mills (?<count>five|seven|ten) cards)\.\z", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex TargetPlayerMillText();

    private static bool TryReadTargetPlayerMill(CardDefinition definition, MagicMana.ManaCost? cost, out ICardAbility? ability)
    {
        ability = null;
        var text = definition.OracleText.Trim();
        if (!text.StartsWith("Target player puts the top ", StringComparison.OrdinalIgnoreCase)
            && !text.StartsWith("Target player mills ", StringComparison.OrdinalIgnoreCase)
            && !text.StartsWith("Target opponent puts the top ", StringComparison.OrdinalIgnoreCase)
            && !text.StartsWith("Target opponent mills ", StringComparison.OrdinalIgnoreCase)) return false;
        var match = TargetPlayerMillText().Match(text);
        var half = text.Equals("Target player puts the top half of their library, rounded down, into their graveyard.", StringComparison.OrdinalIgnoreCase)
            || text.Equals("Target player mills half their library, rounded down.", StringComparison.OrdinalIgnoreCase);
        if ((!match.Success && !half) || definition.Types.Count != 1
            || definition.Types[0] is not (MagicCardTypes.Instant or MagicCardTypes.Sorcery)
            || !MagicPrintedManaCost.IsSupported(definition)) return true;
        var opponentsOnly = match.Groups["subject"].Value.Equals("opponent", StringComparison.OrdinalIgnoreCase);
        var number = match.Groups["count"].Value.ToLowerInvariant();
        if (opponentsOnly ? number != "seven" : number == "seven") return true;
        int? count = half ? null : number switch { "five" => 5, "seven" => 7, _ => 10 };
        ability = new ActivatedAbility($"{definition.Id}:spell", $"Cast {definition.Name}",
            [new MagicManaCost(cost ?? new MagicMana.ManaCost(definition.ManaValue, []))],
            [new PlayerTargetSpec(opponentsOnly)], [new MillTargetPlayerEffect(count)], definition.OracleText);
        return true;
    }
}
