// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using System.Text.RegularExpressions;
using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

public static partial class SpellInterpreter
{
    [GeneratedRegex(@"\ACreatures you control gain (?<keyword>trample|haste|first strike|double strike|reach|shroud|intimidate) until end of turn\."
        + @"(?:\s+(?<reminder>\([^$]*\)))?(?:(?:\s+|\s*\${1,2}\s*)(?<draw>Draw a card\.))?\z",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex ControlledCreatureKeywordText();

    private static bool TryReadControlledCreatureKeyword(CardDefinition definition, MagicMana.ManaCost? cost, out ICardAbility? ability)
    {
        ability = null;
        var text = definition.OracleText.Trim();
        if (!text.StartsWith("Creatures you control gain ", StringComparison.OrdinalIgnoreCase)) return false;
        var match = ControlledCreatureKeywordText().Match(text);
        // Not this arm's exact single-keyword shape: the general creatures-gain step in the walk reads
        // the multi-keyword lists ("flying, vigilance, and double strike").
        if (!match.Success) return false;
        if (definition.Types.Count != 1
            || !definition.HasType(MagicCardTypes.Instant) && !definition.HasType(MagicCardTypes.Sorcery)
            || !MagicPrintedManaCost.IsSupported(definition)) return true;
        var keyword = match.Groups["keyword"].Value.ToLowerInvariant();
        var reminder = keyword switch {
            MagicKeywords.Haste => "(They can attack and {tap} even if they just came under your control.)",
            MagicKeywords.DoubleStrike => "(They deal both first-strike and regular combat damage.)",
            MagicKeywords.Reach => "(They can block creatures with flying.)",
            MagicKeywords.Shroud => "(They can't be the targets of spells or abilities.)",
            MagicKeywords.Intimidate => "(Each of those creatures can't be blocked except by artifact creatures and/or creatures that share a color with it.)",
            _ => null,
        };
        // A reminder belongs to its keyword; never strip arbitrary parenthesized rules text.
        if (match.Groups["reminder"].Success && !string.Equals(match.Groups["reminder"].Value, reminder, StringComparison.OrdinalIgnoreCase)) return true;
        var effects = new List<IEffect> { new GrantKeywordUntilEndOfTurnEffect(KeywordGrantSubject.ControlledCreatures, 0, keyword) };
        if (match.Groups["draw"].Success) effects.Add(new DrawCardsEffect(1));
        ability = new ActivatedAbility($"{definition.Id}:spell", $"Cast {definition.Name}",
            [new MagicManaCost(cost ?? new MagicMana.ManaCost(definition.ManaValue, []))], [], effects, definition.OracleText);
        return true;
    }
}
