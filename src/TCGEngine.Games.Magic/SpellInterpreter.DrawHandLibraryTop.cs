// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using System.Text.RegularExpressions;
using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

public static partial class SpellInterpreter
{
    [GeneratedRegex(@"\ADraw (?<draw>three|four) cards, then put two cards from your hand on top of your library in any order\.\z", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex DrawHandLibraryTopText();

    [GeneratedRegex(@"\A(?:You )?Draw\b(?=[\s\S]*\bput\b)(?=[\s\S]*\blibrary\b)", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex DrawHandLibraryTopStart();

    private static bool TryReadDrawHandLibraryTop(CardDefinition definition, MagicMana.ManaCost? cost, out ICardAbility? ability)
    {
        ability = null;
        var text = definition.OracleText.Trim();
        if (!DrawHandLibraryTopStart().IsMatch(text)) return false;
        // Own the complete program before the legacy draw-prefix reader can discard its tail.
        if (definition.Types.Count != 1
            || (definition.Types[0] != MagicCardTypes.Instant && definition.Types[0] != MagicCardTypes.Sorcery)) return true;
        var match = DrawHandLibraryTopText().Match(text);
        if (!match.Success) return true;
        var draws = match.Groups["draw"].Value.Equals("three", StringComparison.OrdinalIgnoreCase) ? 3 : 4;
        ability = new ActivatedAbility($"{definition.Id}:spell", $"Cast {definition.Name}",
            new ICost[] { new MagicManaCost(cost ?? new MagicMana.ManaCost(definition.ManaValue, Array.Empty<MagicColors>())) },
            Array.Empty<ITargetSpec>(), new IEffect[] { new DrawCardsEffect(draws), new HandLibraryTopEffect() }, definition.OracleText);
        return true;
    }
}
