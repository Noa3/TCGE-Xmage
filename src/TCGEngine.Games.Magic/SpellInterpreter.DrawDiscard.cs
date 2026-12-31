// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using System.Text.RegularExpressions;
using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

public static partial class SpellInterpreter
{
    // The trailing period is optional: a split face's packed field may end without one (Market).
    [GeneratedRegex(@"\ADraw (?<draw>two|three|four) cards, then discard (?<discard>a card|two cards)(?<random> at random)?\.?\z", RegexOptions.IgnoreCase)]
    private static partial Regex DrawDiscardText();

    [GeneratedRegex(@"\ADraw \S+ cards?,?\s+then\s+(?:you\s+)?discard\b", RegexOptions.IgnoreCase)]
    private static partial Regex DrawDiscardStart();

    private static bool TryReadDrawDiscard(CardDefinition definition, MagicMana.ManaCost? cost, out ICardAbility? ability)
    {
        ability = null;
        var text = definition.OracleText.Trim();
        if (!DrawDiscardStart().IsMatch(text)) return false;
        // Adventure/Omen and other specialized spell types need their own complete lifecycle.
        if (definition.Types.Count == 0 || definition.Types.Any(type =>
                type != MagicCardTypes.Instant && type != MagicCardTypes.Sorcery)) return true;
        var match = DrawDiscardText().Match(text);
        if (!match.Success) return true; // Own unread counts/tails instead of offering draw-only behavior.
        var draw = match.Groups["draw"].Value.ToLowerInvariant() switch { "four" => 4, "three" => 3, _ => 2 };
        var discard = match.Groups["discard"].Value.Equals("two cards", StringComparison.OrdinalIgnoreCase) ? 2 : 1;
        var random = match.Groups["random"].Success;
        if ((draw == 3 && discard == 2) || (draw == 4 && discard != 2) || random && (draw != 2 || discard != 1)) return true; // Only observed whole programs are certified.
        IEffect discardEffect = random ? new DiscardAtRandomEffect(discard, null) : new DiscardEffect(discard);
        ability = new ActivatedAbility($"{definition.Id}:spell", $"Cast {definition.Name}",
            new ICost[] { new MagicManaCost(cost ?? new MagicMana.ManaCost(definition.ManaValue, Array.Empty<MagicColors>())) },
            Array.Empty<ITargetSpec>(), new IEffect[] { new DrawCardsEffect(draw), discardEffect }, definition.OracleText);
        return true;
    }
}
