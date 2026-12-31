// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using System.Text.RegularExpressions;
using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

public static partial class SpellInterpreter
{
    [GeneratedRegex(@"\A(?<operation>Destroy|Exile) target creature with power (?<bound>2 or less|3 or less|4 or greater)\.(?<gain> You gain 3 life\.)?\z", RegexOptions.IgnoreCase)]
    private static partial Regex PowerLimitedCreatureDestructionText();
    [GeneratedRegex(@"\A(?:Destroy|Exile) target creature with power\b", RegexOptions.IgnoreCase)]
    private static partial Regex PowerLimitedCreatureDestructionStart();

    private static bool TryReadPowerLimitedCreatureDestruction(CardDefinition definition, MagicMana.ManaCost? cost, out ICardAbility? ability)
    {
        ability = null;
        if (!definition.HasType(MagicCardTypes.Instant) && !definition.HasType(MagicCardTypes.Sorcery)) return false;
        var text = definition.OracleText.Trim();
        if (!PowerLimitedCreatureDestructionStart().IsMatch(text)) return false;
        var match = PowerLimitedCreatureDestructionText().Match(text);
        if (!match.Success || definition.Types.Count != 1) return true; // Refuse tails and Adventure/Omen halves.
        var high = match.Groups["bound"].Value.Equals("4 or greater", StringComparison.OrdinalIgnoreCase);
        var lowLimit = match.Groups["bound"].Value.StartsWith("2", StringComparison.Ordinal) ? 2 : 3;
        var gainsLife = match.Groups["gain"].Success;
        var exile = match.Groups["operation"].Value.Equals("exile", StringComparison.OrdinalIgnoreCase);
        if (exile && (gainsLife || (!high && lowLimit != 3) || !definition.HasType(MagicCardTypes.Instant)
            || !MagicPrintedManaCost.IsSupported(definition) || definition.PrintedManaCost != (high ? "{3}{W}" : "{2}{B}"))) return true;
        if (!exile && !high && lowLimit == 2
            && (gainsLife || !MagicPrintedManaCost.IsSupported(definition) || definition.PrintedManaCost != "{1}{B}")) return true;
        if (gainsLife && (!high || !definition.HasType(MagicCardTypes.Instant) || !MagicPrintedManaCost.IsSupported(definition)
            || definition.PrintedManaCost != "{3}{W}")) return true;
        var target = new TargetSpec(high ? "target creature with power 4 or greater" : $"target creature with power {lowLimit} or less", (state, id) =>
        {
            var card = state.Cards.TryGet(id);
            if (card is null || card.Zone.Kind != ZoneKind.Battlefield
                || !MagicRules.HasCurrentType(state, id, MagicCardTypes.Creature)) return false;
            var power = MagicRules.PowerOf(state, card);
            return high ? power >= 4 : power <= lowLimit;
        });
        ability = new ActivatedAbility($"{definition.Id}:spell", $"Cast {definition.Name}",
            new ICost[] { new MagicManaCost(cost ?? new MagicMana.ManaCost(definition.ManaValue, Array.Empty<MagicColors>())) },
            new[] { target }, gainsLife ? new IEffect[] { new DestroyEffect(), new ChangeLifeEffect(3) }
                : new IEffect[] { exile ? new ExileEffect() : new DestroyEffect() }, definition.OracleText);
        return true;
    }
}
