// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using System.Text.RegularExpressions;
using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

public static partial class SpellInterpreter
{
    [GeneratedRegex(@"\ACounter target (?<qualifier>noncreature )?spell\.(?:\s+|\s*\${1,2}\s*)Its controller loses (?<amount>2|3) life\.\z", RegexOptions.IgnoreCase)]
    private static partial Regex CounterControllerLossText();
    [GeneratedRegex(@"\ACounter target (?:noncreature )?spell\.(?:\s+|\s*\${1,2}\s*)Its controller loses\b", RegexOptions.IgnoreCase)]
    private static partial Regex CounterControllerLossStart();

    private static bool TryReadCounterControllerLifeLoss(CardDefinition definition, MagicMana.ManaCost? cost, out ICardAbility? ability)
    {
        ability = null; var text = definition.OracleText.Trim();
        if (!CounterControllerLossStart().IsMatch(text)) return false;
        var match = CounterControllerLossText().Match(text);
        if (!match.Success || definition.Types.Count == 0 || definition.Types.Any(type => type != MagicCardTypes.Instant && type != MagicCardTypes.Sorcery)) return true;
        var noncreature = match.Groups["qualifier"].Success;
        var target = new StackTargetSpec(noncreature ? "target noncreature spell" : "target spell",
            noncreature ? SpellTypeFilter("noncreature") : (_, entry) => entry.Kind == StackItemKind.Spell);
        ability = new ActivatedAbility($"{definition.Id}:spell", $"Cast {definition.Name}",
            new ICost[] { new MagicManaCost(cost ?? new MagicMana.ManaCost(definition.ManaValue, Array.Empty<MagicColors>())) },
            new[] { target }, new IEffect[] { new CounterTargetSpellEffect(0), new LoseLifeStackControllerEffect(int.Parse(match.Groups["amount"].Value)) }, definition.OracleText);
        return true;
    }
}
