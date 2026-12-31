// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using System.Text.RegularExpressions;
using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

public static partial class SpellInterpreter
{
    [GeneratedRegex(@"\AYou gain life equal to target creature's (?:power|toughness)\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex TargetPowerLifePrefix();

    private static bool TryReadTargetPowerLife(CardDefinition definition, MagicMana.ManaCost? cost, out ICardAbility? ability)
    {
        ability = null;
        if (!definition.HasType(MagicCardTypes.Instant) && !definition.HasType(MagicCardTypes.Sorcery)) return false;
        var text = definition.OracleText.Trim();
        if (!TargetPowerLifePrefix().IsMatch(text)) return false;
        // Own unknown characteristics and tails instead of silently dropping a second instruction.
        if (definition.Types.Count != 1 || !definition.HasType(MagicCardTypes.Instant)
            || definition.PrintedManaCost != "{1}{W}" || !MagicPrintedManaCost.IsSupported(definition)
            || !string.Equals(text, "You gain life equal to target creature's power.", StringComparison.OrdinalIgnoreCase)) return true;
        var target = new TargetSpec("target creature", (state, id) =>
            state.Cards.TryGet(id) is { Zone.Kind: ZoneKind.Battlefield } card
            && MagicRules.HasCurrentType(state, id, MagicCardTypes.Creature));
        ability = new ActivatedAbility($"{definition.Id}:spell", $"Cast {definition.Name}",
            new ICost[] { new MagicManaCost(cost ?? new MagicMana.ManaCost(definition.ManaValue, Array.Empty<MagicColors>())) },
            new ITargetSpec[] { target }, new IEffect[] { new ChangeLifeEffect(new NonnegativeValue(new TargetPower(0))) }, definition.OracleText);
        return true;
    }
}
