// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

public static partial class SpellInterpreter
{
    private static bool TryReadNonlandPermanentExile(CardDefinition definition, MagicMana.ManaCost? cost, out ICardAbility? ability)
    {
        ability = null;
        var text = definition.OracleText.Trim();
        if (!text.StartsWith("Exile target nonland permanent", StringComparison.OrdinalIgnoreCase)) return false;
        var losesLife = text.Equals("Exile target nonland permanent. You lose 3 life.", StringComparison.OrdinalIgnoreCase);
        if ((!losesLife && !text.Equals("Exile target nonland permanent.", StringComparison.OrdinalIgnoreCase))
            || definition.Types.Count != 1 || !definition.HasType(MagicCardTypes.Instant)
            || !MagicPrintedManaCost.IsSupported(definition)
            || definition.PrintedManaCost != (losesLife ? "{1}{W}{B}" : "{2}{W}{B}")) return true;

        var target = new TargetSpec("target nonland permanent", (state, id) =>
        {
            var card = state.Cards.TryGet(id);
            if (card is null || card.Zone.Kind != ZoneKind.Battlefield) return false;
            if (card.IsFaceDown) return true; // The modeled concealed object is a creature, not its private printed types.
            var current = state.Cards.GetDefinition(id);
            return MagicLossProtection.HasPermanentType(current.Types) && !current.HasType(MagicCardTypes.Land);
        });
        ability = new ActivatedAbility($"{definition.Id}:spell", $"Cast {definition.Name}",
            new ICost[] { new MagicManaCost(cost ?? new MagicMana.ManaCost(definition.ManaValue, Array.Empty<MagicColors>())) },
            new[] { target }, losesLife ? new IEffect[] { new ExileEffect(), new ChangeLifeEffect(-3) }
                : new IEffect[] { new ExileEffect() }, definition.OracleText);
        return true;
    }
}
