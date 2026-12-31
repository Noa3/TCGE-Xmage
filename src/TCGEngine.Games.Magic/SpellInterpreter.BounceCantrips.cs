// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using System.Text.RegularExpressions;
using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

public static partial class SpellInterpreter
{
    [GeneratedRegex(@"\AReturn target (?<subject>creature|nonland permanent) to its owner's hand\."
        + @"(?:\s+|\s*\${1,2}\s*)Draw a card\.\z", RegexOptions.IgnoreCase)]
    private static partial Regex BounceCantripText();

    [GeneratedRegex(@"\AReturn target (?:creature|nonland permanent) to its owner's hand\."
        + @"(?:\s+|\s*\${1,2}\s*)Draw\b", RegexOptions.IgnoreCase)]
    private static partial Regex BounceCantripStart();

    private static bool TryReadBounceCantrip(CardDefinition definition, MagicMana.ManaCost? cost, out ICardAbility? ability)
    {
        ability = null;
        if (!definition.HasType(MagicCardTypes.Instant) && !definition.HasType(MagicCardTypes.Sorcery)) return false;
        var text = definition.OracleText.Trim();
        if (!BounceCantripStart().IsMatch(text)) return false;
        var match = BounceCantripText().Match(text);
        if (!match.Success) return true; // Own unread tails; never execute only the bounce.
        var creature = match.Groups["subject"].Value.Equals("creature", StringComparison.OrdinalIgnoreCase);
        var target = new TargetSpec(creature ? "target creature" : "target nonland permanent", (state, id) =>
        {
            if (state.Cards.TryGet(id) is not { Zone.Kind: ZoneKind.Battlefield }) return false;
            return creature ? MagicRules.HasCurrentType(state, id, MagicCardTypes.Creature)
                : !MagicRules.HasCurrentType(state, id, MagicCardTypes.Land);
        });
        ability = new ActivatedAbility($"{definition.Id}:spell", $"Cast {definition.Name}",
            new ICost[] { new MagicManaCost(cost ?? new MagicMana.ManaCost(definition.ManaValue, Array.Empty<MagicColors>())) },
            new[] { target }, new IEffect[] { new ReturnToHandEffect(), new DrawCardsEffect(1) }, definition.OracleText);
        return true;
    }
}
