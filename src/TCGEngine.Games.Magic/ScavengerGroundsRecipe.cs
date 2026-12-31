// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

internal static class ScavengerGroundsRecipe
{
    internal const string Name = "Scavenger Grounds";
    private const string ManaSuffix = ":tap_mana";
    private const string SweepSuffix = ":sacrifice_desert_sweep_graveyards";
    private const string OldSweep = "Exile all cards from all graveyards.";
    private const string Sweep = "Exile all graveyards.";

    private static bool Printing(string id, string? set, string? number) => (id, set, number) is
        (("scavenger-grounds|hour-of-devastation", "Hour of Devastation", "182")
        or ("scavenger-grounds|commander-2020", "Commander 2020", "306")
        or ("scavenger-grounds|commander-2021", "Commander 2021", "314")
        or ("scavenger-grounds|commander-masters", "Commander Masters", "1027")
        or ("scavenger-grounds|fallout", "Fallout", "287")
        or ("scavenger-grounds|final-fantasy-commander", "Final Fantasy Commander", "419")
        or ("scavenger-grounds|marvel-super-heroes-commander", "Marvel Super Heroes Commander", "263")
        or ("scavenger-grounds|marvel-super-heroes-commander#1", "Marvel Super Heroes Commander", "491"));

    private static bool Text(string text, out string[] fields)
    {
        fields = text.Split('$');
        return fields is ["{T}: Add {C}.", "{2}, {T}, Sacrifice a Desert: " + OldSweep or "{2}, {T}, Sacrifice a Desert: " + Sweep]
            or ["{t}: Add {C}.", "{2}, {t}, Sacrifice a Desert: " + OldSweep];
    }

    internal static OracleInterpreter.Result Read(XmageCard card) => card.Name == Name
        && Printing(card.Id, card.SetName, card.CollectorNumber) && card.Types is [MagicCardTypes.Land, "Desert"]
        && card.ManaCost.Length == 0 && card.Power.Length == 0 && card.Toughness.Length == 0 && card.Loyalty is null
        && Text(card.OracleText, out var fields)
        ? new([
            new ActivatedAbility(card.Id + ManaSuffix, "Add {C}", [new TapCost()], [],
                [new AddManaEffect(MagicColors.Colorless)], fields[0], isManaAbility: true),
            new ActivatedAbility(card.Id + SweepSuffix, "Exile all graveyards",
                [new MagicManaCost(new MagicMana.ManaCost(2, [])), new TapCost(), new SacrificeDesertActivationCost()],
                [], [new ExileAllGraveyardsEffect()], fields[1]),
        ], [], [])
        : new([], [card.OracleText], []);

    private static bool Matches(CardDefinition card, out string[] fields) => Text(card.OracleText, out fields)
        && card.Name == Name && Printing(card.Id, card.SetCode, card.CollectorNumber)
        && card.Types is [MagicCardTypes.Land, "Desert"] && card.PrintedManaCost == string.Empty
        && card.ManaValue == 0 && card.Costs.Count == 0 && card.ManaColors.Count == 0 && card.Keywords.Count == 0
        && card.Stats is { Power: 0, Toughness: 0, Extra.Count: 0 } && card.RulesText == card.OracleText;

    internal static bool SupportsSelected(CardDefinition card, ActivatedAbility ability) => Matches(card, out var fields)
        && ability.Id == card.Id + SweepSuffix && ability.Text == fields[1]
        && ability is { IsManaAbility: false, CanActivateOnSelf: true, Activation.Count: 0, Targets.Count: 0,
            Costs: [MagicManaCost { Cost: { Value: 2, Colors.Count: 0 } }, TapCost, SacrificeDesertActivationCost],
            Effects: [ExileAllGraveyardsEffect] };

    internal static bool Accept(MagicCardPool pool, CardDefinition card) => Matches(card, out var fields)
        && pool.GetManaCost(card).TotalRequired == 0 && pool.CostsEntryOf(card.Id).Count == 0
        && pool.GetTargetSpecs(card).Count == 0 && pool.TargetsEntryOf(card.Id).Count == 0
        && MagicCardPool.StaticEffectsOf(card).Count == 0 && pool.SpellEntryOf(card.Id) is null
        && pool.GetAbilities(card) is [ActivatedAbility mana, ActivatedAbility sweep] && SupportsSelected(card, sweep)
        && mana.Id == card.Id + ManaSuffix && mana.Text == fields[0]
        && mana is { IsManaAbility: true, CanActivateOnSelf: true, Activation.Count: 0, Targets.Count: 0,
            Costs: [TapCost], Effects: [AddManaEffect { Color: MagicColors.Colorless, Amount: 1 }] };
}
