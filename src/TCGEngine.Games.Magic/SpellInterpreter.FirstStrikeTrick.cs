// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using System.Text.RegularExpressions;
using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

public static partial class SpellInterpreter
{
    [GeneratedRegex(@"\ATarget creature gets [+-]\d+/[+-]\d+ and gains first strike\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex FirstStrikeTrickStart();

    [GeneratedRegex(@"\ATarget creature gets \+(?<power>[1-3])/\+(?<toughness>[0-3]) and gains first strike until end of turn\."
        + @"(?: \(It deals combat damage before creatures without first strike\.\))?"
        + @"(?:(?:\s+|\s*\${1,2}\s*)(?:(?<draw>Draw a card\.)|(?<scry>Scry 1\.)))?\z", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex FirstStrikeTrickText();

    private static bool TryReadFirstStrikeTrick(CardDefinition definition, MagicMana.ManaCost? cost, out ICardAbility? ability)
    {
        ability = null;
        var text = definition.OracleText.Trim();
        if (!FirstStrikeTrickStart().IsMatch(text)) return false;
        var match = FirstStrikeTrickText().Match(text);
        if (!match.Success || definition.Types.Count != 1
            || !definition.HasType(MagicCardTypes.Instant) && !definition.HasType(MagicCardTypes.Sorcery)
            || !MagicPrintedManaCost.IsSupported(definition)) return true;
        var power = int.Parse(match.Groups["power"].Value); var toughness = int.Parse(match.Groups["toughness"].Value);
        // Only coefficient pairs represented by complete observed programs are admitted.
        if (toughness != 0 && toughness != power) return true;
        if (match.Groups["scry"].Success && (toughness != 0 || power is not (1 or 3))) return true;
        var effects = new List<IEffect> { new ModifyStatsEffect(power, toughness, "until end of turn"),
            new GrantKeywordUntilEndOfTurnEffect(KeywordGrantSubject.Target, 0, MagicKeywords.FirstStrike) };
        if (match.Groups["draw"].Success) effects.Add(new DrawCardsEffect(1));
        if (match.Groups["scry"].Success) effects.Add(new ScryOneEffect());
        ability = new ActivatedAbility($"{definition.Id}:spell", $"Cast {definition.Name}",
            [new MagicManaCost(cost ?? new MagicMana.ManaCost(definition.ManaValue, []))], [TargetFor("creature")], effects, definition.OracleText);
        return true;
    }
}
