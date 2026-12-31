// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

public static partial class SpellInterpreter
{
    private static ICardAbility? ReadNoHandLimitManaArtifact(CardDefinition definition, bool partial, MagicMana.ManaCost? cost)
    {
        if (!definition.Types.SequenceEqual(new[] { MagicCardTypes.Artifact }, StringComparer.OrdinalIgnoreCase)
            || definition.PrintedManaCost != "{2}"
            || definition.OracleText.Trim() is not ("You have no maximum hand size.${T}: Add {C}."
                or "You have no maximum hand size.${tap}: Add {C}.")) return null;
        // The tap ability is registered separately. Neither mana nor the standing hand rule is an ETB instruction.
        return new ActivatedAbility(definition.Id + ":spell", "Cast " + definition.Name,
            new ICost[] { new MagicManaCost(cost ?? new MagicMana.ManaCost(2, Array.Empty<MagicColors>())) },
            Array.Empty<ITargetSpec>(), partial ? new IEffect[] { new NoMaximumHandSizeEffect() } : Array.Empty<IEffect>(),
            definition.OracleText);
    }
}
