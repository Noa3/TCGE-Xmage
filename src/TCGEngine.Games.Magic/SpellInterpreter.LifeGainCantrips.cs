// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using System.Text.RegularExpressions;
using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

public static partial class SpellInterpreter
{
    [GeneratedRegex(@"\AYou gain (?<life>3|4|6) life\.(?:\s+|\s*\${1,2}\s*)Draw a card\.\z", RegexOptions.IgnoreCase)]
    private static partial Regex LifeGainCantripText();

    [GeneratedRegex(@"\AYou gain \d+ life\.(?:\s+|\s*\${1,2}\s*)Draw\b", RegexOptions.IgnoreCase)]
    private static partial Regex LifeGainCantripStart();

    private static bool TryReadLifeGainCantrip(CardDefinition definition, MagicMana.ManaCost? cost, out ICardAbility? ability)
    {
        ability = null;
        if (!definition.HasType(MagicCardTypes.Instant) && !definition.HasType(MagicCardTypes.Sorcery)) return false;
        var text = definition.OracleText.Trim();
        if (!LifeGainCantripStart().IsMatch(text)) return false;
        var match = LifeGainCantripText().Match(text);
        if (!match.Success) return true; // Own unread tails/counts; never register life gain without the draw.
        var life = int.Parse(match.Groups["life"].Value, System.Globalization.CultureInfo.InvariantCulture);
        ability = new ActivatedAbility($"{definition.Id}:spell", $"Cast {definition.Name}",
            new ICost[] { new MagicManaCost(cost ?? new MagicMana.ManaCost(definition.ManaValue, Array.Empty<MagicColors>())) },
            Array.Empty<ITargetSpec>(), new IEffect[] { new ChangeLifeEffect(life), new DrawCardsEffect(1) }, definition.OracleText);
        return true;
    }
}
