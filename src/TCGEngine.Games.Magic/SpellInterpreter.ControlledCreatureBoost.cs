// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;
using System.Text.RegularExpressions;

namespace TCGEngine.Games.Magic;

public static partial class SpellInterpreter
{
    [GeneratedRegex(@"\ACreatures you control get \+(?<power>[0-9]+)/\+(?<toughness>[0-9]+) until end of turn\.\z", RegexOptions.IgnoreCase)]
    private static partial Regex ControlledCreatureBoostText();

    private static bool TryReadControlledCreatureBoost(CardDefinition definition, MagicMana.ManaCost? cost, out ICardAbility? ability)
    {
        ability = null;
        var text = definition.OracleText.Trim();
        if (!text.StartsWith("Creatures you control get +", StringComparison.OrdinalIgnoreCase)) return false;
        var match = ControlledCreatureBoostText().Match(text);
        // Not this arm's exact bare sentence (a following untap/draw sentence follows): the general
        // walk steps read the pump-all sentence and the tail each on their own.
        if (!match.Success) return false;
        // Only verified whole-program coefficients; keywords, choices and extra spell halves stay unread.
        if (definition.Types.Count != 1 || definition.Types[0] is not (MagicCardTypes.Instant or MagicCardTypes.Sorcery)
            || !int.TryParse(match.Groups["power"].Value, out var power)
            || !int.TryParse(match.Groups["toughness"].Value, out var toughness)) return true;
        var supported = (power, toughness) switch
        {
            (2, 2) => IsRighteousCharge(definition, cost) || ModalDoubleFaced.IsFace(definition.Name, definition.SetCode, definition.CollectorNumber),
            (1, 1) or (1, 0) or (0, 2) or (0, 3) or (0, 4) or (0, 5) or (2, 0) or (2, 1) or (7, 7) => true,
            _ => false,
        };
        if (!supported) return true;
        ability = new ActivatedAbility($"{definition.Id}:spell", $"Cast {definition.Name}",
            [new MagicManaCost(cost ?? new MagicMana.ManaCost(definition.ManaValue, []))],
            [], [new ModifyControlledCreatureStatsEffect(power, toughness)], definition.OracleText);
        return true;
    }

    // Flourish has the same text but is one half of a split card; Makindi Stampede is a modal double-faced front.
    private static bool IsRighteousCharge(CardDefinition card, MagicMana.ManaCost? cost) =>
        card.Name == "Righteous Charge" && card.Types is [MagicCardTypes.Sorcery]
        && card.OracleText == "Creatures you control get +2/+2 until end of turn."
        && card.OracleText == card.RulesText && card.PrintedManaCost == "{1}{W}{W}"
        && card.Keywords.Count == 0 && card.Abilities.Count == 0
        && card.Stats is { Power: 0, Toughness: 0, Extra.Count: 0 }
        && cost is { Value: 1, Colors: [MagicColors.White, MagicColors.White] }
        && (card.SetCode, card.CollectorNumber) is (("Gatecrash", "23") or ("Masters Edition IV", "23")
            // XMage's stable number is 140; the corresponding Portal Second Age printing is P02 20.
            or ("Portal Second Age", "140") or ("Starter 1999", "22"))
        && card.Id == XmageCard.Slug(card.Name) + "|" + XmageCard.Slug(card.SetCode!);
}
