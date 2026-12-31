// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using System.Text.RegularExpressions;
using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

public static partial class SpellInterpreter
{
    [GeneratedRegex(@"\ADestroy target creature with flying\.(?<gain> You gain 2 life\.)?\z", RegexOptions.IgnoreCase)]
    private static partial Regex FlyingCreatureDestructionText();

    [GeneratedRegex(@"\ADestroy target creature with flying\b", RegexOptions.IgnoreCase)]
    private static partial Regex FlyingCreatureDestructionStart();

    private static bool TryReadFlyingCreatureDestruction(CardDefinition definition, MagicMana.ManaCost? cost, out ICardAbility? ability)
    {
        ability = null;
        if (!definition.HasType(MagicCardTypes.Instant) && !definition.HasType(MagicCardTypes.Sorcery)) return false;
        var text = definition.OracleText.Trim();
        if (!FlyingCreatureDestructionStart().IsMatch(text)) return false;
        // Own the restricted subject and refuse unread extra instructions rather than widen its targets.
        var match = FlyingCreatureDestructionText().Match(text);
        if (!match.Success || definition.Types.Count != 1) return true;
        var gainsLife = match.Groups["gain"].Success;
        if (gainsLife && (!definition.HasType(MagicCardTypes.Instant) || !MagicPrintedManaCost.IsSupported(definition)
            || definition.PrintedManaCost != "{2}{G}")) return true;
        var target = new TargetSpec("target creature with flying", (state, id) =>
        {
            var card = state.Cards.TryGet(id);
            return card is not null && card.Zone.Kind == ZoneKind.Battlefield
                && MagicRules.HasCurrentType(state, id, MagicCardTypes.Creature)
                && MagicRules.HasBlockingKeyword(state, card, MagicKeywords.Flying);
        });
        ability = new ActivatedAbility($"{definition.Id}:spell", $"Cast {definition.Name}",
            new ICost[] { new MagicManaCost(cost ?? new MagicMana.ManaCost(definition.ManaValue, Array.Empty<MagicColors>())) },
            new[] { target }, gainsLife ? new IEffect[] { new DestroyEffect(), new ChangeLifeEffect(2) }
                : new IEffect[] { new DestroyEffect() }, definition.OracleText);
        return true;
    }
}
