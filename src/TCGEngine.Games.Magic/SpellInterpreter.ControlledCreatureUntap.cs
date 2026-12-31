// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using System.Text.RegularExpressions;
using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

public static partial class SpellInterpreter
{
    [GeneratedRegex(@"\AUntap all creatures you control\.", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex ControlledCreatureUntapStart();

    [GeneratedRegex(@"\AUntap all creatures you control\.(?:(?:\s+|\s*\${1,2}\s*)(?:(?<draw>Draw a card\.)|They gain "
        + @"(?<keywords>hexproof and indestructible|flying and double strike) until end of turn\."
        + @"|(?<samurai>Samurai creatures you control get \+1/\+1 until end of turn\.)"
        + @"|(?<flying>Creatures you control with flying get \+2/\+2 until end of turn\.)))?\z",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex ControlledCreatureUntapText();

    private static bool TryReadControlledCreatureUntap(CardDefinition definition, MagicMana.ManaCost? cost, out ICardAbility? ability)
    {
        ability = null;
        var text = definition.OracleText.Trim();
        if (!ControlledCreatureUntapStart().IsMatch(text)) return false;
        var match = ControlledCreatureUntapText().Match(text);
        if (!match.Success || definition.Types.Count != 1 || !MagicPrintedManaCost.IsSupported(definition)
            || (!definition.HasType(MagicCardTypes.Instant) && !definition.HasType(MagicCardTypes.Sorcery))) return true;
        var effects = new List<IEffect> { new UntapControlledCreaturesEffect() };
        if (match.Groups["draw"].Success) effects.Add(new DrawCardsEffect(1));
        if (match.Groups["keywords"].Success)
            effects.Add(new GrantKeywordUntilEndOfTurnEffect(KeywordGrantSubject.ControlledCreatures, 0,
                match.Groups["keywords"].Value.ToLowerInvariant().Split(" and ", StringSplitOptions.None)));
        if (match.Groups["samurai"].Success)
            effects.Add(new ModifyControlledCreatureStatsEffect(1, 1, ControlledCreatureStatFilter.Samurai));
        if (match.Groups["flying"].Success)
            effects.Add(new ModifyControlledCreatureStatsEffect(2, 2, ControlledCreatureStatFilter.Flying));
        ability = new ActivatedAbility($"{definition.Id}:spell", $"Cast {definition.Name}",
            [new MagicManaCost(cost ?? new MagicMana.ManaCost(definition.ManaValue, []))], [], effects, definition.OracleText);
        return true;
    }
}
