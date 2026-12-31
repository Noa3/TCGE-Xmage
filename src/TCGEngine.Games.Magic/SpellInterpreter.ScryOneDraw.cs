// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using System.Text.RegularExpressions;
using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

public static partial class SpellInterpreter
{
    [GeneratedRegex(@"\A(?:Scry\b|Look at the top card of your library\.|Draw\b[^.$]*\.[\s$]+Scry\b)", RegexOptions.IgnoreCase)]
    private static partial Regex ScryDrawStart();

    [GeneratedRegex(@"\A(?:Scry 1\.(?: \(Look at the top card of your library\. You may put that card on the bottom of your library\.\))?|Look at the top card of your library\. You may put that card on the bottom of your library\.)[\s$]+Draw a card\.\z", RegexOptions.IgnoreCase)]
    private static partial Regex ScryOneDrawText();

    private static bool TryReadScryOneDraw(CardDefinition definition, MagicMana.ManaCost? cost, out ICardAbility? ability)
    {
        ability = null;
        var text = definition.OracleText.Trim();
        if (!ScryDrawStart().IsMatch(text)) return false;
        // Own the prefix, but never drop unsupported quantities, subjects, reminders or extra instructions.
        if (definition.Types.Count == 0 || definition.Types.Any(type =>
                type != MagicCardTypes.Instant && type != MagicCardTypes.Sorcery)
            || !ScryOneDrawText().IsMatch(text)) return true;
        ability = new ActivatedAbility($"{definition.Id}:spell", $"Cast {definition.Name}",
            new ICost[] { new MagicManaCost(cost ?? new MagicMana.ManaCost(definition.ManaValue, Array.Empty<MagicColors>())) },
            Array.Empty<ITargetSpec>(), new IEffect[] { new ScryOneEffect(), new DrawCardsEffect(1) }, definition.OracleText);
        return true;
    }
}
