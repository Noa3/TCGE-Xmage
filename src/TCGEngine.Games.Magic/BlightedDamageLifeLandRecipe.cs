// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>Blighted lands with a paid self-sacrifice for damage or live creature-count life gain.</summary>
internal static class BlightedDamageLifeLandRecipe
{
    private const string Gorge = "Blighted Gorge", Steppe = "Blighted Steppe";
    private const string Damage = "deals 2 damage to any target.";
    private const string Life = "You gain 2 life for each creature you control.";
    private const string ManaSuffix = ":tap_mana", UtilitySuffix = ":sacrifice_utility";
    private static readonly string[] TapSymbols = ["{T}", "{tap}"];

    internal static bool Knows(string name) => name is Gorge or Steppe;

    private static string[]? ReadFields(string name, string text)
    {
        if (!Knows(name)) return null;
        var fields = text.Split('$', StringSplitOptions.TrimEntries);
        if (fields.Length != 2 || !TapSymbols.Any(tap => fields[0] == $"{tap}: Add {{C}}.")) return null;
        var price = name == Gorge ? "{4}{R}" : "{3}{W}";
        foreach (var tap in TapSymbols)
            foreach (var subject in new[] { name, "this land" })
            {
                var header = $"{price}, {tap}, Sacrifice {subject}: ";
                if (!fields[1].StartsWith(header, StringComparison.Ordinal)) continue;
                var body = fields[1][header.Length..];
                if (name == Gorge ? body == $"{name} {Damage}" || body == $"It {Damage}" : body == Life)
                    return fields;
            }
        return null;
    }

    internal static OracleInterpreter.Result Read(XmageCard card)
    {
        if (card.Types is not [MagicCardTypes.Land] || card.ManaCost.Length != 0 || card.Power.Length != 0
            || card.Toughness.Length != 0 || card.Loyalty is not null || ReadFields(card.Name, card.OracleText) is not { } fields)
            return new([], [card.OracleText], []);
        var gorge = card.Name == Gorge;
        var cost = gorge ? new MagicMana.ManaCost(4, [MagicColors.Red]) : new MagicMana.ManaCost(3, [MagicColors.White]);
        return new([
            new ActivatedAbility(card.Id + ManaSuffix, "Tap for mana", [new TapCost()], [],
                [new AddManaEffect(MagicColors.Colorless)], fields[0], isManaAbility: true),
            new ActivatedAbility(card.Id + UtilitySuffix, gorge ? "Deal 2 damage" : "Gain life",
                [new MagicManaCost(cost), new TapCost(), new SacrificeCost(1)], gorge ? [new DamageTargetSpec()] : [],
                gorge ? [new DamageTargetEffect(2)] : [new ChangeLifeEffect(new ScaledValue(new CountCreaturesYouControl(), 2))], fields[1]),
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
            || pool.GetAbilities(card) is not [ActivatedAbility mana, ActivatedAbility utility]) return false;
        return mana.Id == card.Id + ManaSuffix && mana.Text == fields[0]
            && mana is { IsManaAbility: true, CanActivateOnSelf: true, Activation.Count: 0, Targets.Count: 0, Costs: [TapCost],
                Effects: [AddManaEffect { Color: MagicColors.Colorless, Amount: 1 }] }
            && utility.Id == card.Id + UtilitySuffix && utility.Text == fields[1]
            && utility is { IsManaAbility: false, CanActivateOnSelf: true, Activation.Count: 0,
                Costs: [MagicManaCost cost, TapCost, SacrificeCost { Count: 1 }] }
            && (card.Name == Gorge
                ? cost.Cost.Value == 4 && cost.Cost.Colors is [MagicColors.Red] && utility.Targets is [DamageTargetSpec { CreaturesOnly: false }]
                    && utility.Effects is [DamageTargetEffect { Amount: StaticValue { Value: 2 }, Preventable: true, SourceName: "{this}" }]
                : cost.Cost.Value == 3 && cost.Cost.Colors is [MagicColors.White] && utility.Targets.Count == 0
                    && utility.Effects is [ChangeLifeEffect { Who: null,
                        Value: ScaledValue { Factor: 2, Base: CountCreaturesYouControl { Kind: MagicFilter.PermanentKind.Creature } } }]);
    }
}
