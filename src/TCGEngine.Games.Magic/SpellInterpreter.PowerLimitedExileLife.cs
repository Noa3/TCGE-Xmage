// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using System.Text.RegularExpressions;
using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

public static partial class SpellInterpreter
{
    [GeneratedRegex(@"\AExile target creature with power 2 or less\.(?:\s+|\s*\${1,2}\s*)Its controller gains 4 life\.\z", RegexOptions.IgnoreCase)]
    private static partial Regex PowerLimitedExileLifeText();
    // Other power bounds belong to the general closed removal reader, not this power-two life program.
    [GeneratedRegex(@"\AExile target creature with power 2\b", RegexOptions.IgnoreCase)]
    private static partial Regex PowerLimitedExileLifeStart();

    private static bool TryReadPowerLimitedExileLife(CardDefinition definition, MagicMana.ManaCost? cost, out ICardAbility? ability)
    {
        ability = null;
        if (!definition.HasType(MagicCardTypes.Instant) && !definition.HasType(MagicCardTypes.Sorcery)) return false;
        var text = definition.OracleText.Trim();
        if (!PowerLimitedExileLifeStart().IsMatch(text)) return false;
        if (!PowerLimitedExileLifeText().IsMatch(text)) return true;
        var creature = new TargetSpec("target creature with power 2 or less", (state, id) =>
        {
            var target = state.Cards.TryGet(id);
            return target is not null && target.Zone.Kind == ZoneKind.Battlefield
                && MagicRules.HasCurrentType(state, id, MagicCardTypes.Creature)
                && MagicRules.PowerOf(state, target) <= 2;
        });
        ability = new ActivatedAbility($"{definition.Id}:spell", $"Cast {definition.Name}",
            new ICost[] { new MagicManaCost(cost ?? new MagicMana.ManaCost(definition.ManaValue, Array.Empty<MagicColors>())) },
            new[] { creature }, new IEffect[] { new ExileCreatureForFixedControllerLifeEffect(4) }, definition.OracleText);
        return true;
    }
}
