// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>The enchantment's only target is chosen for its activated ability.</summary>
internal static class AttritionRecipe
{
    internal const string Name = "Attrition";
    private const string Suffix = ":sacrifice_destroy_nonblack";
    private const string Text = "{B}, Sacrifice a creature: Destroy target nonblack creature.";
    private static readonly TargetSpec NonblackCreature = new("target nonblack creature", (state, id) =>
        state.Cards.TryGet(id) is { Zone.Kind: ZoneKind.Battlefield }
        && MagicRules.HasCurrentType(state, id, MagicCardTypes.Creature)
        && !MagicRules.HasCurrentColor(state, id, "black"));

    internal static bool HasPrintedProgram(XmageCard card) => card.Name == Name
        && card.Types is [MagicCardTypes.Enchantment] && card.ManaCost == "{1}{B}{B}"
        && card.OracleText == Text && card.Power.Length == 0 && card.Toughness.Length == 0 && card.Loyalty is null;

    internal static OracleInterpreter.Result Read(XmageCard card) => HasPrintedProgram(card)
        ? new([new ActivatedAbility(card.Id + Suffix, "Destroy target nonblack creature",
            [new MagicManaCost(new MagicMana.ManaCost(0, [MagicColors.Black])), new SacrificeCreatureActivationCost()],
            [NonblackCreature], [new DestroyEffect()], Text)], [], [])
        : new([], [card.OracleText], []);

    internal static bool IsActivation(ICardAbility ability) => ability.Id.EndsWith(Suffix, StringComparison.Ordinal)
        && ability is ActivatedAbility
        {
            Text: Text, IsManaAbility: false, CanActivateOnSelf: true, Activation.Count: 0,
            Costs: [MagicManaCost { Cost: { Value: 0, Colors: [MagicColors.Black] } }, SacrificeCreatureActivationCost { AnotherCreature: false }],
            Targets: [var target], Effects: [DestroyEffect { NoRegeneration: false }],
        } && ReferenceEquals(target, NonblackCreature);

    internal static bool SupportsSelected(CardDefinition card, ICardAbility ability) => card.Name == Name
        && card.Types is [MagicCardTypes.Enchantment] && card.PrintedManaCost == "{1}{B}{B}"
        && card.OracleText == Text && card.RulesText == Text && card.Keywords.Count == 0
        && card.Stats is { Power: 0, Toughness: 0, Extra.Count: 0 }
        && ability.Id == card.Id + Suffix && IsActivation(ability);

    internal static bool Accept(MagicCardPool pool, CardDefinition card) => card.ManaValue == 1
        && pool.GetManaCost(card) is { Value: 1, Colors: [MagicColors.Black, MagicColors.Black] }
        && ExactCastCost(card.Costs) && ExactCastCost(pool.CostsEntryOf(card.Id))
        && MagicCardPool.StaticEffectsOf(card).Count == 0 && pool.GetTargetSpecs(card).Count == 0
        && pool.TargetsEntryOf(card.Id).Count == 0 && pool.SpellEntryOf(card.Id) is null
        && pool.GetAbilities(card) is [ActivatedAbility activation] && SupportsSelected(card, activation);

    private static bool ExactCastCost(IReadOnlyList<ICost> costs) => costs is
        [MagicManaCost { Cost: { Value: 1, Colors: [MagicColors.Black, MagicColors.Black] } }];
}
