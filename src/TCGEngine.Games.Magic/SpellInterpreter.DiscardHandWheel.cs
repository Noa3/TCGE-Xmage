// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using System.Text.RegularExpressions;
using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

public static partial class SpellInterpreter
{
    [GeneratedRegex(@"\ADiscard (?:your hand, then draw (?<n>a|an|one|two|three|four|five|six|seven|eight|nine|ten|\d+) cards?|all the cards in your hand, then draw that many cards)\.?\z", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex DiscardHandWheelText();

    [GeneratedRegex(@"\ADiscard (?:your hand|all the cards in your hand), then draw\b", RegexOptions.IgnoreCase)]
    private static partial Regex DiscardHandWheelStart();

    private static bool TryReadDiscardHandWheel(CardDefinition definition, MagicMana.ManaCost? cost, out ICardAbility? ability)
    {
        ability = null;
        var text = definition.OracleText.Trim();
        if (!DiscardHandWheelStart().IsMatch(text)) return false;
        // Adventure/Omen and other specialized spell types need their own complete lifecycle.
        if (definition.Types.Count == 0 || definition.Types.Any(type =>
                type != MagicCardTypes.Instant && type != MagicCardTypes.Sorcery && type != "Adventure")) return true;
        var adventure = definition.Types.Count == 2 && definition.Extra.ContainsKey(Adventure.SelectedKey)
            && definition.HasType("Adventure")
            && (definition.HasType(MagicCardTypes.Instant) || definition.HasType(MagicCardTypes.Sorcery));
        if (definition.Types.Count != 1 && !adventure) return true;
        if (!DiscardHandWheelText().IsMatch(text) || HandWheelText.ReadSelf(text) is not { } wheel) return true;
        ability = new ActivatedAbility($"{definition.Id}:spell", $"Cast {definition.Name}",
            new ICost[] { new MagicManaCost(cost ?? new MagicMana.ManaCost(definition.ManaValue, Array.Empty<MagicColors>())) },
            Array.Empty<ITargetSpec>(), new IEffect[] { wheel }, definition.OracleText);
        return true;
    }
}
