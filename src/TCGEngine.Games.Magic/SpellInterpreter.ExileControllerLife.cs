// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using System.Text.RegularExpressions;
using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

public static partial class SpellInterpreter
{
    [GeneratedRegex(@"\AExile target creature\.(?:\s+|\s*\${1,2}\s*)Its controller gains life equal to its power\.\z", RegexOptions.IgnoreCase)]
    private static partial Regex ExileControllerLifeText();

    [GeneratedRegex(@"\AExile target creature\.(?:\s+|\s*\${1,2}\s*)Its controller gains life\b", RegexOptions.IgnoreCase)]
    private static partial Regex ExileControllerLifeStart();

    private static bool TryReadExileControllerLife(CardDefinition definition, MagicMana.ManaCost? cost, out ICardAbility? ability)
    {
        ability = null;
        if (!definition.HasType(MagicCardTypes.Instant) && !definition.HasType(MagicCardTypes.Sorcery)) return false;
        var text = definition.OracleText.Trim();
        if (!ExileControllerLifeStart().IsMatch(text)) return false;
        if (!ExileControllerLifeText().IsMatch(text)) return true; // Own unread tails; never drop conditions or extra effects.
        var creature = new TargetSpec("target creature", (state, id) =>
        {
            var target = state.Cards.TryGet(id);
            return target is not null && target.Zone.Kind == ZoneKind.Battlefield
                && MagicRules.HasCurrentType(state, id, MagicCardTypes.Creature);
        });
        ability = new ActivatedAbility($"{definition.Id}:spell", $"Cast {definition.Name}",
            new ICost[] { new MagicManaCost(cost ?? new MagicMana.ManaCost(definition.ManaValue, Array.Empty<MagicColors>())) },
            new[] { creature }, new IEffect[] { new ExileCreatureForControllerLifeEffect() }, definition.OracleText);
        return true;
    }
}
