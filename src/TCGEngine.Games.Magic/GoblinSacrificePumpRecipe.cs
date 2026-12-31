// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>One controlled Goblin pays for one targeted creature's temporary +1/+1.</summary>
internal static class GoblinSacrificePumpRecipe
{
    private const string Text = "Sacrifice a Goblin: Target creature gets +1/+1 until end of turn.";
    private const string Suffix = ":sacrifice_goblin_pump";
    private const string UntilEndOfTurn = "until end of turn";

    internal static bool Knows(string name) => name is "Goblin Sledder" or "Mogg Raider";

    private static bool Matches(string name, IReadOnlyList<string> types, string? cost, string oracle) =>
        Knows(name) && types is [MagicCardTypes.Creature, "Goblin"] && cost == "{R}" && oracle == Text;

    internal static OracleInterpreter.Result Read(XmageCard card)
    {
        if (!Matches(card.Name, card.Types, card.ManaCost, card.OracleText)
            || card.Power != "1" || card.Toughness != "1" || card.Loyalty is not null)
            return new([], [card.OracleText], []);
        return new([new ActivatedAbility(card.Id + Suffix, "+1/+1", [new SacrificeSubtypeActivationCost("Goblin")],
            [MagicTargets.Creature], [new ModifyStatsEffect(1, 1, UntilEndOfTurn)], Text)], [], []);
    }

    internal static bool SupportsSelected(CardDefinition card, ActivatedAbility ability) =>
        Matches(card.Name, card.Types, card.PrintedManaCost, card.OracleText) && card.RulesText == Text
        && card.Stats is { Power: 1, Toughness: 1, Extra.Count: 0 } && card.Keywords.Count == 0
        && IsActivation(ability) && ability.Id == card.Id + Suffix;

    internal static bool IsActivation(ICardAbility ability) => ability is ActivatedAbility
        {
            IsManaAbility: false, CanActivateOnSelf: true, Targets.Count: 1, Activation.Count: 0, Text: Text,
            Costs: [SacrificeSubtypeActivationCost { Subtype: "Goblin" }],
            Effects: [ModifyStatsEffect { Power: 1, Toughness: 1, DurationText: UntilEndOfTurn }],
        }
        && ability.Id.EndsWith(Suffix, StringComparison.Ordinal) && ReferenceEquals(ability.Targets[0], MagicTargets.Creature);

    internal static bool Accept(MagicCardPool pool, CardDefinition card) => card.ManaValue == 0
        && pool.GetManaCost(card) is { Value: 0, Colors: [MagicColors.Red] }
        && ExactCastCost(card.Costs) && ExactCastCost(pool.CostsEntryOf(card.Id))
        && MagicCardPool.StaticEffectsOf(card).Count == 0 && pool.GetTargetSpecs(card).Count == 0
        && pool.TargetsEntryOf(card.Id).Count == 0 && pool.SpellEntryOf(card.Id) is null
        && pool.GetAbilities(card) is [ActivatedAbility ability] && SupportsSelected(card, ability);

    private static bool ExactCastCost(IReadOnlyList<ICost> costs) =>
        costs is [MagicManaCost { Cost: { Value: 0, Colors: [MagicColors.Red] } }];
}
