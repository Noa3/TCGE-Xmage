// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

public static partial class SpellInterpreter
{
    private static bool TryReadCreatureLibraryTop(CardDefinition definition, MagicMana.ManaCost? cost, out ICardAbility? ability)
    {
        ability = null;
        if (!definition.HasType(MagicCardTypes.Instant) && !definition.HasType(MagicCardTypes.Sorcery)) return false;
        var text = definition.OracleText.Trim();
        // "Put target attacking or blocking creature on top of its owner's library." (Whisk Away),
        // optionally followed by the Conspire keyword line (Aethertow); the shared combat spec
        // restricts the targets while the combat context holds the attackers/blockers.
        const string attackingSentence = "Put target attacking or blocking creature on top of its owner's library.";
        var attacking = text.Equals(attackingSentence, StringComparison.OrdinalIgnoreCase)
            || text.StartsWith(attackingSentence, StringComparison.OrdinalIgnoreCase)
                && text[attackingSentence.Length..].TrimStart(' ', '\r', '\n')
                    .StartsWith("Conspire", StringComparison.OrdinalIgnoreCase);
        if (!attacking && !text.StartsWith("Put target creature on ", StringComparison.OrdinalIgnoreCase)) return false;
        var scry = text.Equals("Put target creature on top of its owner's library. Scry 1.", StringComparison.OrdinalIgnoreCase);
        if (definition.Types.Count != 1 || !MagicPrintedManaCost.IsSupported(definition)
            || !scry && !attacking && !text.Equals("Put target creature on top of its owner's library.", StringComparison.OrdinalIgnoreCase)) return true;
        var target = attacking ? ExactActivationBody.AttackingOrBlockingCreature : new TargetSpec("target creature", (state, id) =>
            state.Cards.TryGet(id) is { Zone.Kind: ZoneKind.Battlefield } card
            && MagicRules.HasCurrentType(state, id, MagicCardTypes.Creature));
        ability = new ActivatedAbility($"{definition.Id}:spell", $"Cast {definition.Name}",
            new ICost[] { new MagicManaCost(cost ?? new MagicMana.ManaCost(definition.ManaValue, Array.Empty<MagicColors>())) },
            new[] { target }, scry ? new IEffect[] { new PutCreatureOnOwnersLibraryEffect(), new ScryOneEffect() }
                : new IEffect[] { new PutCreatureOnOwnersLibraryEffect() }, definition.OracleText);
        return true;
    }
}
