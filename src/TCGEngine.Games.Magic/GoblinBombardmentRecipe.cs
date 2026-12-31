// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>The complete enchantment: its only target belongs to its activated ability, not its cast.</summary>
internal static class GoblinBombardmentRecipe
{
    internal const string Name = "Goblin Bombardment";
    private const string Suffix = ":sacrifice_damage";
    private const string NamedText = "Sacrifice a creature: Goblin Bombardment deals 1 damage to any target.";
    private const string CurrentText = "Sacrifice a creature: This enchantment deals 1 damage to any target.";

    internal static bool HasPrintedProgram(XmageCard card) => card.Name == Name
        && card.Types is [MagicCardTypes.Enchantment] && card.ManaCost == "{1}{R}"
        && card.OracleText is (NamedText or CurrentText) && card.Power.Length == 0 && card.Toughness.Length == 0
        && card.Loyalty is null;

    internal static OracleInterpreter.Result Read(XmageCard card)
    {
        if (!HasPrintedProgram(card))
            return new([], [card.OracleText], []);
        return new([new ActivatedAbility(card.Id + Suffix, "Deal 1 damage", [new SacrificeCreatureActivationCost()],
            [new DamageTargetSpec()], [new DamageTargetEffect(1)], card.OracleText)], [], []);
    }

    internal static bool SupportsSelected(CardDefinition card, ICardAbility ability) => card.Name == Name
        && card.Types is [MagicCardTypes.Enchantment] && card.PrintedManaCost == "{1}{R}"
        && card.OracleText is (NamedText or CurrentText) && card.RulesText == card.OracleText && card.Keywords.Count == 0
        && card.Stats is { Power: 0, Toughness: 0, Extra.Count: 0 }
        && ability.Id == card.Id + Suffix && ability.Text == card.OracleText
        && ability is ActivatedAbility
        {
            IsManaAbility: false, CanActivateOnSelf: true, Activation.Count: 0,
            Costs: [SacrificeCreatureActivationCost], Targets: [DamageTargetSpec { CreaturesOnly: false }],
            Effects: [DamageTargetEffect { Amount: StaticValue { Value: 1 }, Preventable: true, SourceName: "{this}" }],
        };

    internal static bool Accept(MagicCardPool pool, CardDefinition card) => card.ManaValue == 1
        && pool.GetManaCost(card) is { Value: 1, Colors: [MagicColors.Red] }
        && ExactCastCost(card.Costs) && ExactCastCost(pool.CostsEntryOf(card.Id))
        && MagicCardPool.StaticEffectsOf(card).Count == 0 && pool.GetTargetSpecs(card).Count == 0
        && pool.TargetsEntryOf(card.Id).Count == 0 && pool.SpellEntryOf(card.Id) is null
        && pool.GetAbilities(card) is [ActivatedAbility activation] && SupportsSelected(card, activation);

    private static bool ExactCastCost(IReadOnlyList<ICost> costs) =>
        costs is [MagicManaCost { Cost: { Value: 1, Colors: [MagicColors.Red] } }];
}
