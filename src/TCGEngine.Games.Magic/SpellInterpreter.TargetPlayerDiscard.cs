// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using System.Text.RegularExpressions;
using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

public static partial class SpellInterpreter
{
    [GeneratedRegex(@"\ATarget player discards (?<count>two|three) cards\.\z", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex TargetPlayerDiscardText();

    [GeneratedRegex(@"\ATarget player discards their hand\.\z", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex TargetPlayerDiscardHandText();

    [GeneratedRegex(@"\ATarget player discards (?<count>two|three) cards and loses (?<loss>[1-9]\d*) life\.\z", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex TargetPlayerDiscardAndLoseLifeText();

    private static bool TryReadTargetPlayerDiscard(CardDefinition definition, MagicMana.ManaCost? cost, out ICardAbility? ability)
    {
        ability = null;
        var text = definition.OracleText.Trim();
        if (!text.StartsWith("Target player discards ", StringComparison.OrdinalIgnoreCase)) return false;
        var match = TargetPlayerDiscardText().Match(text);
        var handMatch = TargetPlayerDiscardHandText().Match(text);
        var lifeMatch = TargetPlayerDiscardAndLoseLifeText().Match(text);
        // Arcane remains a subtype; additional instructions and specialized spell faces stay unread.
        if (!(match.Success || handMatch.Success || lifeMatch.Success)
            || !definition.HasType(MagicCardTypes.Instant) && !definition.HasType(MagicCardTypes.Sorcery)
            || !(definition.Types.Count == 1 || definition.Types.Count == 2 && definition.HasType("Arcane"))
            || !MagicPrintedManaCost.IsSupported(definition)) return true;
        IEffect[] effects;
        if (handMatch.Success)
            effects = [new TargetPlayerDiscardHandEffect()];
        else if (lifeMatch.Success)
        {
            if (!int.TryParse(lifeMatch.Groups["loss"].Value, System.Globalization.NumberStyles.None,
                    System.Globalization.CultureInfo.InvariantCulture, out var loss) || loss <= 0) return true;
            var lifeCount = lifeMatch.Groups["count"].Value.Equals("two", StringComparison.OrdinalIgnoreCase) ? 2 : 3;
            effects = [new DiscardEffect(lifeCount, "target player"), new LoseLifeTargetPlayerEffect(loss)];
        }
        else
        {
            var count = match.Groups["count"].Value.Equals("two", StringComparison.OrdinalIgnoreCase) ? 2 : 3;
            effects = [new DiscardEffect(count, "target player")];
        }
        ability = new ActivatedAbility($"{definition.Id}:spell", $"Cast {definition.Name}",
            [new MagicManaCost(cost ?? new MagicMana.ManaCost(definition.ManaValue, []))],
            [new PlayerTargetSpec()], effects, definition.OracleText);
        return true;
    }
}
