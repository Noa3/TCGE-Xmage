// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using System.Text.RegularExpressions;
using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

public static partial class SpellInterpreter
{
    [GeneratedRegex(@"\ACreatures you control get \+\d+/\+\d+ and gain ", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex ControlledStatKeywordStart();

    [GeneratedRegex(@"\ACreatures you control get \+(?<power>\d+)/\+(?<toughness>\d+) and gain (?<keywords>trample|reach|indestructible|fear|vigilance and lifelink|vigilance) until end of turn\."
        + @"(?<reminder> \(They can't be blocked except by artifact creatures and/or black creatures\.\))?\z",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex ControlledStatKeywordText();

    private static bool TryReadControlledStatKeyword(CardDefinition definition, MagicMana.ManaCost? cost, out ICardAbility? ability)
    {
        ability = null;
        var text = definition.OracleText.Trim();
        if (!ControlledStatKeywordStart().IsMatch(text)) return false;
        var match = ControlledStatKeywordText().Match(text);
        if (!match.Success || !int.TryParse(match.Groups["power"].Value, out var power)
            || !int.TryParse(match.Groups["toughness"].Value, out var toughness) || !MagicPrintedManaCost.IsSupported(definition)) return true;
        var keywords = match.Groups["keywords"].Value.ToLowerInvariant();
        // Exact whole-program combinations, not an arbitrary coefficient/keyword-list compiler.
        if ((power, toughness, keywords) is not ((3, 3, MagicKeywords.Trample) or (2, 2, MagicKeywords.Trample)
            or (0, 5, MagicKeywords.Reach) or (1, 0, MagicKeywords.Indestructible) or (1, 0, MagicKeywords.Fear)
            or (2, 2, "vigilance and lifelink") or (10, 10, MagicKeywords.Vigilance))) return true;
        if (match.Groups["reminder"].Success && keywords != MagicKeywords.Fear) return true;
        var plain = definition.Types.Count == 1 && (definition.HasType(MagicCardTypes.Instant) || definition.HasType(MagicCardTypes.Sorcery));
        var arcane = definition.Types.Count == 2 && definition.HasType(MagicCardTypes.Sorcery) && definition.HasType("Arcane") && keywords == MagicKeywords.Fear;
        if (!plain && !arcane) return true;
        ability = new ActivatedAbility($"{definition.Id}:spell", $"Cast {definition.Name}",
            [new MagicManaCost(cost ?? new MagicMana.ManaCost(definition.ManaValue, []))], [],
            [new ModifyControlledCreatureStatsEffect(power, toughness),
                new GrantKeywordUntilEndOfTurnEffect(KeywordGrantSubject.ControlledCreatures, 0, keywords.Split(" and ", StringSplitOptions.None))], definition.OracleText);
        return true;
    }
}
