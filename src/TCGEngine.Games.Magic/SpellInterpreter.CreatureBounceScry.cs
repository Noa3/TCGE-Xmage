// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using System.Text.RegularExpressions;
using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

public static partial class SpellInterpreter
{
    [GeneratedRegex(@"\AReturn target creature to its owner's hand\.(?:\s+|\s*\${1,2}\s*)Scry\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex CreatureBounceScryStart();

    [GeneratedRegex(@"\AReturn target creature to its owner's hand\.(?:\s+|\s*\${1,2}\s*)Scry 1\."
        + @"(?: \(Look at the top card of your library\. You may put that card on the bottom of your library\.\))?\z",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex CreatureBounceScryText();

    private static bool TryReadCreatureBounceScry(CardDefinition definition, MagicMana.ManaCost? cost, out ICardAbility? ability)
    {
        ability = null;
        if (!definition.HasType(MagicCardTypes.Instant) && !definition.HasType(MagicCardTypes.Sorcery)) return false;
        var text = definition.OracleText.Trim();
        if (!CreatureBounceScryStart().IsMatch(text)) return false;
        if (definition.Types.Count != 1 || !MagicPrintedManaCost.IsSupported(definition) || !CreatureBounceScryText().IsMatch(text)) return true;
        var target = new TargetSpec("target creature", (state, id) =>
            state.Cards.TryGet(id) is { Zone.Kind: ZoneKind.Battlefield } card
            && MagicRules.HasCurrentType(state, id, MagicCardTypes.Creature));
        ability = new ActivatedAbility($"{definition.Id}:spell", $"Cast {definition.Name}",
            new ICost[] { new MagicManaCost(cost ?? new MagicMana.ManaCost(definition.ManaValue, Array.Empty<MagicColors>())) },
            new[] { target }, new IEffect[] { new ReturnToHandEffect(), new ScryOneEffect() }, definition.OracleText);
        return true;
    }
}
