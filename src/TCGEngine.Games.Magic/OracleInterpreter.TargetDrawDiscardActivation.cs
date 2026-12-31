// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

public static partial class OracleInterpreter
{
    private static ICardAbility? ReadTargetTapDrawDiscardBody(XmageCard card, string wholeText, string body, IReadOnlyList<ICost> costs)
    {
        if (!TargetTapDrawDiscardRecipe.Knows(card.Name) || costs is not [TapCost]) return null;
        var count = TargetTapDrawDiscardRecipe.BodyCount(card.Name, body);
        return count == 0 ? null : new ActivatedAbility($"{card.Id}:ability", body.TrimEnd('.'), costs,
            [new PlayerTargetSpec()], [new DrawTargetPlayerEffect(count), new DiscardEffect(count, "target player")], wholeText);
    }
}

internal static class TargetTapDrawDiscardRecipe
{
    internal static bool Knows(string name) => name is "Cephalid Looter" or "Cephalid Broker" or "Reckless Scholar";
    internal static bool IsProgram(ICardAbility? ability) =>
        ability is ActivatedAbility { IsManaAbility: false, Targets: [PlayerTargetSpec { OpponentsOnly: false }], Activation.Count: 0 }
        && ability.Costs is [TapCost]
        && ability.Effects is [DrawTargetPlayerEffect { Count: 1 or 2 } draw, DiscardEffect { Whom: "target player" } discard]
        && draw.Count == discard.Count;

    internal static int BodyCount(string name, string body)
    {
        if (body.Equals("Target player draws a card, then discards a card.", StringComparison.OrdinalIgnoreCase)) return 1;
        if (body.Equals("Target player draws two cards, then discards two cards.", StringComparison.OrdinalIgnoreCase)) return 2;
        // Two native Scholar printings omit the third-person suffix. Preserve their literal source text.
        return name == "Reckless Scholar" && body == "Target player draw a card, then discards a card." ? 1 : 0;
    }

    internal static int PrintedCount(string name, string text)
    {
        foreach (var prefix in new[] { "{T}: ", "{tap}: " })
            if (text.StartsWith(prefix, StringComparison.Ordinal)) return BodyCount(name, text[prefix.Length..]);
        return 0;
    }

    internal static bool Accept(MagicCardPool pool, CardDefinition definition)
    {
        var broker = definition.Name == "Cephalid Broker";
        var count = broker ? 2 : 1;
        var subtype = definition.Name switch { "Cephalid Broker" => "Octopus", "Cephalid Looter" => "Octopus Rogue", _ => "Human Wizard" };
        if (!Knows(definition.Name) || definition.PrintedManaCost != (broker ? "{3}{U}" : "{2}{U}")
            || definition.Stats.Power != 2 || definition.Stats.Toughness != count
            || !definition.Types.SequenceEqual(new[] { "Creature", subtype }, StringComparer.Ordinal)
            || definition.Keywords.Count != 0 || pool.GetTargetSpecs(definition).Count != 0
            || MagicCardPool.StaticEffectsOf(definition).Count != 0 || PrintedCount(definition.Name, definition.OracleText) != count) return false;
        var abilities = pool.GetActivatedAbilities(definition).ToArray(); var price = pool.GetManaCost(definition);
        return abilities is [var ability] && IsProgram(ability) && ability.Text == definition.OracleText
            && ability.Effects is [DrawTargetPlayerEffect { Count: var actual }, DiscardEffect] && actual == count
            && price.Value == (broker ? 3 : 2) && price.Colors.SequenceEqual(new[] { MagicColors.Blue });
    }

    internal static IReadOnlyList<string> ReadTypes(XmageCard card, IReadOnlyList<string> types)
    {
        var broker = card.Name == "Cephalid Broker";
        if ((!broker && card.Name != "Cephalid Looter") || card.ManaCost != (broker ? "{3}{U}" : "{2}{U}")
            || card.Power != "2" || card.Toughness != (broker ? "2" : "1")
            || PrintedCount(card.Name, card.OracleText) != (broker ? 2 : 1)
            || !types.SequenceEqual(new[] { "Creature", broker ? "Cephalid" : "Cephalid Rogue" }, StringComparer.Ordinal)) return types;
        // Current Oracle subtypes for these two complete, reference-verified programs only.
        // Keep their literal legacy type fields, names, text and printing identities in the source records.
        return new[] { "Creature", broker ? "Octopus" : "Octopus Rogue" };
    }
}
