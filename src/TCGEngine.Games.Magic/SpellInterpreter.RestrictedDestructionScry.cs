// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using System.Text.RegularExpressions;
using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

public static partial class SpellInterpreter
{
    [GeneratedRegex(@"\ADestroy target (?:(?:creature with power (?:3|three) or greater)|(?:artifact, enchantment, or creature with flying))\b", RegexOptions.IgnoreCase)]
    private static partial Regex RestrictedDestructionScryStart();
    [GeneratedRegex(@"\ADestroy target (?:(?<power>creature with power (?:3|three) or greater)|artifact, enchantment, or creature with flying)\.(?<scry> Scry 1\.)?\z", RegexOptions.IgnoreCase)]
    private static partial Regex RestrictedDestructionScryText();

    private static bool TryReadRestrictedDestructionScry(CardDefinition definition, MagicMana.ManaCost? cost, out ICardAbility? ability)
    {
        ability = null;
        if (!definition.HasType(MagicCardTypes.Instant) && !definition.HasType(MagicCardTypes.Sorcery)) return false;
        var text = definition.OracleText.Trim();
        if (!RestrictedDestructionScryStart().IsMatch(text)) return false;
        var match = RestrictedDestructionScryText().Match(text);
        var power = match.Groups["power"].Success;
        var scries = match.Groups["scry"].Success;
        if (!match.Success || definition.Types.Count != 1 || !definition.HasType(MagicCardTypes.Instant)
            || !MagicPrintedManaCost.IsSupported(definition) || (power && !scries)
            || (scries ? definition.PrintedManaCost != (power ? "{2}{W}" : "{2}{G}")
                : definition.PrintedManaCost is not ("{2}{G}" or "{3}{G}"))) return true;
        var target = new TargetSpec(power ? "target creature with power 3 or greater" : "target artifact, enchantment, or creature with flying", (state, id) =>
        {
            var card = state.Cards.TryGet(id);
            if (card is null || card.Zone.Kind != ZoneKind.Battlefield) return false;
            if (card.IsFaceDown) return power ? MagicRules.PowerOf(state, card) >= 3
                : MagicRules.HasBlockingKeyword(state, card, MagicKeywords.Flying);
            var current = state.Cards.GetDefinition(id);
            if (power) return current.HasType(MagicCardTypes.Creature) && MagicRules.PowerOf(state, card) >= 3;
            // Flying restricts only the creature branch; ground artifact/enchantment creatures remain legal.
            return current.HasType(MagicCardTypes.Artifact) || current.HasType(MagicCardTypes.Enchantment)
                || current.HasType(MagicCardTypes.Creature) && MagicRules.HasBlockingKeyword(state, card, MagicKeywords.Flying);
        });
        ability = new ActivatedAbility($"{definition.Id}:spell", $"Cast {definition.Name}",
            new ICost[] { new MagicManaCost(cost ?? new MagicMana.ManaCost(definition.ManaValue, Array.Empty<MagicColors>())) },
            new[] { target }, scries ? new IEffect[] { new DestroyEffect(), new ScryOneEffect() }
                : new IEffect[] { new DestroyEffect() }, definition.OracleText);
        return true;
    }
}
