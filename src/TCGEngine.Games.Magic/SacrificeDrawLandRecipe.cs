// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>Colorless mana lands with a separate paid self-sacrifice to draw cards.</summary>
internal static class SacrificeDrawLandRecipe
{
    private const string Cataract = "Blighted Cataract";
    private const string Caves = "Cryptic Caves";
    private const int Minimum = 5;
    private const string Suffix = ":sacrifice_draw";
    private static readonly string[] TapSymbols = ["{T}", "{tap}"];

    internal static bool Knows(string name) => name is Cataract or Caves;

    private static string[]? ReadFields(string name, string text)
    {
        if (!Knows(name)) return null;
        var fields = text.Split('$', StringSplitOptions.TrimEntries);
        if (fields.Length != 2 || !TapSymbols.Any(tap => fields[0] == $"{tap}: Add {{C}}.")) return null;
        var price = name == Caves ? "{1}" : "{5}{U}";
        foreach (var tap in TapSymbols)
            foreach (var subject in new[] { name, "this land" })
            {
                var header = $"{price}, {tap}, Sacrifice {subject}: ";
                if (!fields[1].StartsWith(header, StringComparison.Ordinal)) continue;
                var body = fields[1][header.Length..];
                if (name == Caves
                    ? body is "Draw a card. Activate only if you control five or more lands."
                        or "Draw a card. Activate this ability only if you control five or more lands."
                    : body is "Draw two cards." or "Draw 2 cards.") return fields;
            }
        return null;
    }

    internal static OracleInterpreter.Result Read(XmageCard card)
    {
        if (card.Types is not [MagicCardTypes.Land] || card.ManaCost.Length != 0 || card.Power.Length != 0
            || card.Toughness.Length != 0 || card.Loyalty is not null || ReadFields(card.Name, card.OracleText) is not { } fields)
            return new([], [card.OracleText], []);
        var caves = card.Name == Caves;
        var cost = caves ? new MagicMana.ManaCost(1, []) : new MagicMana.ManaCost(5, [MagicColors.Blue]);
        // The restriction belongs to announcement, not to the independent stack effect. Caves itself counts before payment.
        return new([
            new ActivatedAbility(card.Id + ":tap_mana", "Tap for mana", [new TapCost()], [],
                [new AddManaEffect(MagicColors.Colorless)], fields[0], isManaAbility: true),
            new ActivatedAbility(card.Id + Suffix, caves ? "Draw a card" : "Draw two cards",
                [new MagicManaCost(cost), new TapCost(), new SacrificeCost(1)], [], [new DrawCardsEffect(caves ? 1 : 2)], fields[1],
                activation: caves ? [new LandCountActivation(Minimum)] : []),
        ], [], []);
    }

    internal static bool Accept(MagicCardPool pool, CardDefinition card)
    {
        if (card.Types is not [MagicCardTypes.Land] || card.PrintedManaCost != string.Empty || card.ManaValue != 0
            || card.Costs.Count != 0 || card.ManaColors.Count != 0 || card.Keywords.Count != 0
            || card.Stats is not { Power: 0, Toughness: 0, Extra.Count: 0 } || card.RulesText != card.OracleText
            || MagicCardPool.StaticEffectsOf(card).Count != 0 || pool.GetTargetSpecs(card).Count != 0
            || pool.CostsEntryOf(card.Id).Count != 0 || pool.TargetsEntryOf(card.Id).Count != 0 || pool.SpellEntryOf(card.Id) is not null
            || ReadFields(card.Name, card.OracleText) is not { } fields
            || pool.GetAbilities(card) is not [ActivatedAbility mana, ActivatedAbility draw]) return false;
        var caves = card.Name == Caves;
        return mana.Id == card.Id + ":tap_mana" && mana.Text == fields[0]
            && mana is { IsManaAbility: true, CanActivateOnSelf: true, Activation.Count: 0, Targets.Count: 0, Costs: [TapCost],
                Effects: [AddManaEffect { Color: MagicColors.Colorless, Amount: 1 }] }
            && draw.Id == card.Id + Suffix && draw.Text == fields[1] && !draw.IsManaAbility && draw.CanActivateOnSelf
            && draw.Targets.Count == 0 && draw.Costs is [MagicManaCost cost, TapCost, SacrificeCost { Count: 1 }]
            && (caves ? cost.Cost.Value == 1 && cost.Cost.Colors.Count == 0 && draw.Activation is [LandCountActivation { Minimum: Minimum }]
                : cost.Cost.Value == 5 && cost.Cost.Colors is [MagicColors.Blue] && draw.Activation.Count == 0)
            && draw.Effects is [DrawCardsEffect { Who: null } effect] && effect.Count == (caves ? 1 : 2);
    }
}
