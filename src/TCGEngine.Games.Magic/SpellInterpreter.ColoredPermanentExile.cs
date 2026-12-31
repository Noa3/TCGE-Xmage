// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

public static partial class SpellInterpreter
{
    private static bool TryReadColoredPermanentExile(CardDefinition definition, MagicMana.ManaCost? cost, out ICardAbility? ability)
    {
        ability = null;
        var text = definition.OracleText.Trim();
        if (!text.StartsWith("Exile target black or red permanent", StringComparison.OrdinalIgnoreCase)) return false;
        if (!text.Equals("Exile target black or red permanent.", StringComparison.OrdinalIgnoreCase)
            || definition.Types.Count != 1 || !definition.HasType(MagicCardTypes.Instant)
            || !MagicPrintedManaCost.IsSupported(definition) || definition.PrintedManaCost != "{1}{W}") return true;

        var target = new TargetSpec("target black or red permanent", (state, id) =>
        {
            var card = state.Cards.TryGet(id);
            if (card is null || card.Zone.Kind != ZoneKind.Battlefield || card.IsFaceDown) return false;
            return MagicLossProtection.HasPermanentType(state.Cards.GetDefinition(id).Types)
                && (MagicRules.HasCurrentColor(state, id, "black") || MagicRules.HasCurrentColor(state, id, "red"));
        });
        ability = new ActivatedAbility($"{definition.Id}:spell", $"Cast {definition.Name}",
            new ICost[] { new MagicManaCost(cost ?? new MagicMana.ManaCost(definition.ManaValue, Array.Empty<MagicColors>())) },
            new[] { target }, new IEffect[] { new ExileEffect() }, definition.OracleText);
        return true;
    }
}
