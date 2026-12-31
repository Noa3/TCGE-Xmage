// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using System.Text.RegularExpressions;
using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

public static partial class SpellInterpreter
{
    [GeneratedRegex(@"\A(?<operation>Destroy|Exile) target tapped creature\.(?<gain> You gain 2 life\.)?\z", RegexOptions.IgnoreCase)]
    private static partial Regex TappedCreatureDestructionText();
    [GeneratedRegex(@"\A(?:Destroy|Exile) target tapped creature\b", RegexOptions.IgnoreCase)]
    private static partial Regex TappedCreatureDestructionStart();

    private static bool TryReadTappedCreatureDestruction(CardDefinition definition, MagicMana.ManaCost? cost, out ICardAbility? ability)
    {
        ability = null;
        if (!definition.HasType(MagicCardTypes.Instant) && !definition.HasType(MagicCardTypes.Sorcery)) return false;
        var text = definition.OracleText.Trim();
        if (!TappedCreatureDestructionStart().IsMatch(text)) return false;
        var match = TappedCreatureDestructionText().Match(text);
        if (!match.Success || definition.Types.Count != 1) return true;
        var gainsLife = match.Groups["gain"].Success;
        var exile = match.Groups["operation"].Value.Equals("exile", StringComparison.OrdinalIgnoreCase);
        if (exile && (gainsLife || !MagicPrintedManaCost.IsSupported(definition)
            || !(definition.HasType(MagicCardTypes.Instant) && definition.PrintedManaCost == "{2}{W}"
                || definition.HasType(MagicCardTypes.Sorcery) && definition.PrintedManaCost == "{3}{W}"))) return true;
        if (gainsLife && (!definition.HasType(MagicCardTypes.Sorcery) || !MagicPrintedManaCost.IsSupported(definition)
            || definition.PrintedManaCost != "{1}{W}")) return true;
        var target = new TargetSpec("target tapped creature", (state, id) =>
        {
            var card = state.Cards.TryGet(id);
            return card is not null && card.Zone.Kind == ZoneKind.Battlefield && card.IsTapped
                && MagicRules.HasCurrentType(state, id, MagicCardTypes.Creature);
        });
        ability = new ActivatedAbility($"{definition.Id}:spell", $"Cast {definition.Name}",
            new ICost[] { new MagicManaCost(cost ?? new MagicMana.ManaCost(definition.ManaValue, Array.Empty<MagicColors>())) },
            new[] { target }, gainsLife ? new IEffect[] { new DestroyEffect(), new ChangeLifeEffect(2) }
                : new IEffect[] { exile ? new ExileEffect() : new DestroyEffect() }, definition.OracleText);
        return true;
    }
}
