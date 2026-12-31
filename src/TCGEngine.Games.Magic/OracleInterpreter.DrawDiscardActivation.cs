// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

public static partial class OracleInterpreter
{
    private static ICardAbility? ReadTapDrawDiscardBody(XmageCard card, string wholeText, string body, IReadOnlyList<ICost> costs, IReadOnlyList<ICondition>? activation = null)
    {
        // Activated instructions are not spell faces; keep the whole body and the exact initial cost shape.
        var paidTome = card.Name == "Jalum Tome" && costs is [ResourceCost { ResourceType: "mana", Amount: 2 }, TapCost];
        if (costs is not [TapCost] && !paidTome)
            return null;
        var (draw, discard) = body.Equals("Draw a card, then discard a card.", StringComparison.OrdinalIgnoreCase) ? (1, 1)
            : body.Equals("Draw two cards, then discard three cards.", StringComparison.OrdinalIgnoreCase) ? (2, 3) : (0, 0);
        return draw == 0 || paidTome && (draw, discard) != (1, 1) ? null : new ActivatedAbility($"{card.Id}:ability", body.TrimEnd('.'), costs,
            [], [new DrawCardsEffect(draw), new DiscardEffect(discard)], wholeText, activation: activation ?? []);
    }
}

internal static class TapDrawDiscardRecipe
{
    internal static IReadOnlyList<string> ReadTypes(XmageCard card, IReadOnlyList<string> types)
    {
        if (card.Name != "Jalum Tome" || card.ManaCost != "{3}" || card.Power != "" || card.Toughness != ""
            || !types.SequenceEqual(new[] { "Artifact" }, StringComparer.Ordinal)
            || card.OracleText is not ("{2}, {T}: Draw a card, then discard a card." or "{2}, {tap}: Draw a card, then discard a card.")) return types;
        // Current Oracle adds Book only to this exact complete program; retain the literal source types.
        return new[] { "Artifact", "Book" };
    }

    internal static bool Knows(string name) => name is "Merfolk Looter" or "Thought Courier" or "Magus of the Bazaar" or "Bazaar of Baghdad" or "Jalum Tome";
    internal static bool IsProgram(ICardAbility? ability) =>
        ability is ActivatedAbility { IsManaAbility: false, Targets.Count: 0, Activation.Count: 0 }
        && ability.Effects is [DrawCardsEffect { Value: StaticValue, Who: null } draw, DiscardEffect { Whom: null } discard]
        && (ability.Costs is [TapCost] && (draw.Count, discard.Count) is (1, 1) or (2, 3)
            || ability.Costs is [ResourceCost { ResourceType: "mana", Amount: 2 }, TapCost] && (draw.Count, discard.Count) == (1, 1));

    internal static bool Accept(MagicCardPool pool, CardDefinition definition)
    {
        if (definition.Name == "Jalum Tome") return AcceptPaidTome(pool, definition);
        var land = definition.Name == "Bazaar of Baghdad";
        var largeDiscard = land || definition.Name == "Magus of the Bazaar";
        if (!Knows(definition.Name) || definition.PrintedManaCost != (land ? "" : "{1}{U}")
            || (land ? !definition.Types.SequenceEqual(new[] { MagicCardTypes.Land })
                : !definition.HasType(MagicCardTypes.Creature) || definition.HasType(MagicCardTypes.Land)
                    || definition.Stats.Power != (largeDiscard ? 0 : 1) || definition.Stats.Toughness != 1)
            || definition.Keywords.Count != 0 || pool.GetTargetSpecs(definition).Count != 0 || MagicCardPool.StaticEffectsOf(definition).Count != 0
            || (largeDiscard ? definition.OracleText is not ("{T}: Draw two cards, then discard three cards." or "{tap}: Draw two cards, then discard three cards.")
                : definition.OracleText is not ("{T}: Draw a card, then discard a card." or "{tap}: Draw a card, then discard a card.")))
            return false;
        var abilities = pool.GetActivatedAbilities(definition).ToArray(); var price = pool.GetManaCost(definition);
        return abilities is [var ability] && IsProgram(ability) && ability.Text == definition.OracleText
            && ability.Effects is [DrawCardsEffect { Count: var draw }, DiscardEffect { Count: var discard }]
            && (draw, discard) == (largeDiscard ? (2, 3) : (1, 1))
            && price.Value == (land ? 0 : 1) && price.Colors.SequenceEqual(land ? Array.Empty<MagicColors>() : new[] { MagicColors.Blue });
    }

    private static bool AcceptPaidTome(MagicCardPool pool, CardDefinition definition)
    {
        if (definition.PrintedManaCost != "{3}" || !definition.Types.SequenceEqual(new[] { "Artifact", "Book" }, StringComparer.Ordinal)
            || definition.Stats.Power != 0 || definition.Stats.Toughness != 0 || definition.Keywords.Count != 0
            || pool.GetTargetSpecs(definition).Count != 0 || MagicCardPool.StaticEffectsOf(definition).Count != 0
            || definition.OracleText is not ("{2}, {T}: Draw a card, then discard a card." or "{2}, {tap}: Draw a card, then discard a card.")) return false;
        var abilities = pool.GetActivatedAbilities(definition).ToArray(); var price = pool.GetManaCost(definition);
        return abilities is [var ability] && IsProgram(ability) && ability.Text == definition.OracleText
            && ability.Costs is [ResourceCost { ResourceType: "mana", Amount: 2 }, TapCost]
            && ability.Effects is [DrawCardsEffect { Count: 1 }, DiscardEffect { Count: 1 }]
            && price.Value == 3 && price.Colors.Count == 0;
    }
}
