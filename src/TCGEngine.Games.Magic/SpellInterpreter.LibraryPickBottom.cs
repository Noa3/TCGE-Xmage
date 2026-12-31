// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using System.Text.RegularExpressions;
using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

public static partial class SpellInterpreter
{
    [GeneratedRegex(@"\ALook at the top (two|three|four) cards of your library\b", RegexOptions.IgnoreCase)]
    private static partial Regex LibraryPickBottomStart();
    [GeneratedRegex(@"\ALook at the top (three|four) cards of your library\.\s+Put one of (?:them|those cards) into your hand and the rest on the bottom of your library in any order\.\z", RegexOptions.IgnoreCase)]
    private static partial Regex LibraryPickBottomText();
    [GeneratedRegex(@"\ALook at the top two cards of your library\.\s+Put one of them into your hand and the other on the bottom of your library\.\z", RegexOptions.IgnoreCase)]
    private static partial Regex LibraryPickTwoBottomText();
    private const string LibraryPickGraveyardText = "Look at the top three cards of your library. Put one of them into your hand and the rest into your graveyard.";
    private const string LegacyLibraryPickGraveyardText = "Look at the top three cards of your library. Put one of them into your hand and the rest in the graveyard.";

    private static bool TryReadLibraryPickBottom(CardDefinition definition, MagicMana.ManaCost? cost, out ICardAbility? ability)
    {
        ability = null;
        var text = definition.OracleText.Trim();
        if (!LibraryPickBottomStart().IsMatch(text)) return false;
        var match = LibraryPickBottomText().Match(text);
        var two = LibraryPickTwoBottomText().IsMatch(text);
        var graveyard = definition.Types is [MagicCardTypes.Sorcery]
            && (text.Equals(LibraryPickGraveyardText, StringComparison.OrdinalIgnoreCase)
                || definition is { Name: "Strategic Planning", SetCode: "Hour of Devastation", CollectorNumber: "47" }
                    && text.Equals(LegacyLibraryPickGraveyardText, StringComparison.OrdinalIgnoreCase));
        if ((!match.Success && !two && !graveyard) || definition.Types.Count == 0 || definition.Types.Any(type => type != MagicCardTypes.Instant && type != MagicCardTypes.Sorcery)) return true;
        var count = two ? 2 : graveyard || match.Groups[1].Value.Equals("three", StringComparison.OrdinalIgnoreCase) ? 3 : 4;
        ability = new ActivatedAbility($"{definition.Id}:spell", $"Cast {definition.Name}",
            new ICost[] { new MagicManaCost(cost ?? new MagicMana.ManaCost(definition.ManaValue, Array.Empty<MagicColors>())) },
            Array.Empty<ITargetSpec>(), new IEffect[] { new LibraryPickBottomEffect(count, graveyard) }, definition.OracleText);
        return true;
    }
}
