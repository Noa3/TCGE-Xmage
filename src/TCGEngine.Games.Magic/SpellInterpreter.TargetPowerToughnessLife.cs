// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using System.Text.RegularExpressions;
using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

public static partial class SpellInterpreter
{
    [GeneratedRegex(@"\AChoose target creature you control\.(?:\s|\$)*You gain life\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex TargetPowerToughnessLifePrefix();

    [GeneratedRegex(@"\AChoose target creature you control\.(?:\s|\$)+You gain life equal to that creature's power plus its toughness\.\z", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex TargetPowerToughnessLifeText();

    private static bool TryReadTargetPowerToughnessLife(CardDefinition definition, MagicMana.ManaCost? cost, out ICardAbility? ability)
    {
        ability = null;
        if (!definition.HasType(MagicCardTypes.Instant) && !definition.HasType(MagicCardTypes.Sorcery)) return false;
        var text = definition.OracleText.Trim();
        if (!TargetPowerToughnessLifePrefix().IsMatch(text)) return false;
        if (definition.Types.Count != 1 || !definition.HasType(MagicCardTypes.Instant)
            || definition.PrintedManaCost != "{2}{G}" || !MagicPrintedManaCost.IsSupported(definition)
            || !TargetPowerToughnessLifeText().IsMatch(text)) return true;
        var target = new TargetSpec("target creature you control", (state, chooser, id) =>
            state.Cards.TryGet(id) is { Zone.Kind: ZoneKind.Battlefield } card && card.Controller == chooser
            && MagicRules.HasCurrentType(state, id, MagicCardTypes.Creature));
        ability = new ActivatedAbility($"{definition.Id}:spell", $"Cast {definition.Name}",
            [new MagicManaCost(cost ?? new MagicMana.ManaCost(definition.ManaValue, []))], [target],
            [new ChangeLifeEffect(new NonnegativeValue(new SumValue(new TargetPower(0), new TargetToughness(0))))], definition.OracleText);
        return true;
    }
}
