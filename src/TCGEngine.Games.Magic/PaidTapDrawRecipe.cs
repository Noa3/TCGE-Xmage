// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

internal static class PaidTapDrawRecipe
{
    private static int PrintedPrice(string name) => name switch { "Jayemdae Tome" => 4, "Arcane Encyclopedia" => 3, _ => 0 };

    internal static bool Knows(string name) => PrintedPrice(name) != 0;

    private static bool HasExactBody(string text, int price) =>
        text == "{" + price + "}, {T}: Draw a card." || text == "{" + price + "}, {tap}: Draw a card.";

    internal static IReadOnlyList<string> ReadTypes(XmageCard card, IReadOnlyList<string> types)
    {
        var price = PrintedPrice(card.Name);
        if (price == 0 || card.ManaCost != "{" + price + "}" || card.Power != "" || card.Toughness != ""
            || !types.SequenceEqual(new[] { "Artifact" }, StringComparer.Ordinal)
            || !HasExactBody(card.OracleText, price)) return types;
        // Current Oracle adds Book to these complete programs; preserve their literal imported types.
        return new[] { "Artifact", "Book" };
    }

    internal static bool Accept(MagicCardPool pool, CardDefinition definition)
    {
        var price = PrintedPrice(definition.Name);
        if (price == 0 || definition.PrintedManaCost != "{" + price + "}"
            || !definition.Types.SequenceEqual(new[] { "Artifact", "Book" }, StringComparer.Ordinal)
            || definition.Stats.Power != 0 || definition.Stats.Toughness != 0 || definition.Keywords.Count != 0
            || pool.GetTargetSpecs(definition).Count != 0 || MagicCardPool.StaticEffectsOf(definition).Count != 0
            || !HasExactBody(definition.OracleText, price)) return false;
        var abilities = pool.GetActivatedAbilities(definition).ToArray(); var mana = pool.GetManaCost(definition);
        return abilities is [ActivatedAbility { IsManaAbility: false, Targets.Count: 0, Activation.Count: 0 } ability]
            && ability.Text == definition.OracleText
            && ability.Costs is [ResourceCost { ResourceType: "mana", Amount: var amount }, TapCost] && amount == price
            && ability.Effects is [DrawCardsEffect { Value: StaticValue { Value: 1 }, Who: null }]
            && mana.Value == price && mana.Colors.Count == 0;
    }
}
