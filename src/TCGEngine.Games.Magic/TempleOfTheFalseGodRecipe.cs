// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>The complete fixed-mana program, with the land threshold checked before tapping.</summary>
internal static class TempleOfTheFalseGodRecipe
{
    internal const string Name = "Temple of the False God";
    internal const string Suffix = ":tap_mana";
    private const int Minimum = 5;

    private static bool Matches(IReadOnlyList<string> types, string text) => types is [MagicCardTypes.Land]
        && text is "{T}: Add {C}{C}. Activate only if you control five or more lands."
            or "{T}: Add {C}{C}. Activate this ability only if you control five or more lands."
            or "{tap}: Add {C}{C}. Activate this ability only if you control five or more lands.";

    internal static OracleInterpreter.Result Read(XmageCard card)
    {
        if (card.Name != Name || card.ManaCost.Length != 0 || card.Power.Length != 0 || card.Toughness.Length != 0
            || card.Loyalty is not null || !Matches(card.Types, card.OracleText)) return new([], [card.OracleText], []);

        // Keep the existing ability ID and fixed production shape for the older printings.
        return new([new ActivatedAbility(card.Id + Suffix, "Tap for mana", [new TapCost()], [],
            [new CompositeEffect(new AddManaEffect(MagicColors.Colorless, 2))], card.OracleText,
            activation: [new LandCountActivation(Minimum)], isManaAbility: true)], [], []);
    }

    internal static bool Accept(MagicCardPool pool, CardDefinition card) => card.Name == Name
        && card.PrintedManaCost == string.Empty && card.ManaValue == 0 && card.Costs.Count == 0 && card.ManaColors.Count == 0
        && card.Keywords.Count == 0 && card.Stats.Power == 0 && card.Stats.Toughness == 0 && card.Stats.Extra.Count == 0
        && card.RulesText == card.OracleText && Matches(card.Types, card.OracleText)
        && pool.CostsEntryOf(card.Id).Count == 0 && pool.TargetsEntryOf(card.Id).Count == 0 && pool.GetTargetSpecs(card).Count == 0
        && pool.SpellEntryOf(card.Id) is null && MagicCardPool.StaticEffectsOf(card).Count == 0
        && pool.GetAbilities(card) is [ActivatedAbility mana] && mana.Id == card.Id + Suffix && mana.Text == card.OracleText
        && mana.IsManaAbility && mana.CanActivateOnSelf && mana.Costs is [TapCost] && mana.Targets.Count == 0
        && mana.Activation is [LandCountActivation { Minimum: Minimum }]
        && mana.Effects is [CompositeEffect { Effects: [AddManaEffect { Color: MagicColors.Colorless, Amount: 2 }] }];
}
