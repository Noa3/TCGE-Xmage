// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

internal static class PublicLandAndGraveyardActivationRecipe
{
    private const string Excavation = "Excavation", Revel = "Endbringer's Revel";
    private const string ExcavationId = "excavation|prophecy", RevelId = "endbringer-s-revel|prophecy";
    private const string Suffix = ":public-land-or-graveyard";
    private const string ExcavationText = "{1}, Sacrifice a land: Draw a card. Any player may activate this ability.";
    private const string RevelPrefix = "{4}: Return target creature card from a graveyard to its owner's hand. Any player may activate this ability but only ";
    private const string RevelText = RevelPrefix + "any time they could cast a sorcery.";
    private const string ModernRevelText = RevelPrefix + "as a sorcery.";

    internal static bool Knows(string name) => name is Excavation or Revel;

    private static bool Matches(string name, string id, string set, string number, string? cost, IReadOnlyList<string> types, string text) =>
        set == "Prophecy" && types.SequenceEqual([MagicCardTypes.Enchantment]) && (name switch
        {
            Excavation => id == ExcavationId && number == "33" && cost == "{1}{U}" && text == ExcavationText,
            Revel => id == RevelId && number == "63" && cost == "{2}{B}" && text is RevelText or ModernRevelText,
            _ => false,
        });

    private static bool Matches(CardDefinition card) => Matches(card.Name, card.Id, card.SetCode, card.CollectorNumber,
        card.PrintedManaCost, card.Types, card.OracleText) && card.OracleText == card.RulesText
        && card.Stats is { Power: 0, Toughness: 0, Extra.Count: 0 } && card.Keywords.Count == 0
        && (card.Name == Excavation ? card.ManaValue == 1 && card.ManaColors is ["Blue" or "U"]
            : card.ManaValue == 2 && card.ManaColors is ["Black" or "B"]);

    internal static OracleInterpreter.Result Read(XmageCard card)
    {
        if (!Matches(card.Name, card.Id, card.SetName, card.CollectorNumber, card.ManaCost, card.Types, card.OracleText)
            || !string.IsNullOrEmpty(card.Power) || !string.IsNullOrEmpty(card.Toughness) || card.Loyalty is not null)
            return new([], [card.OracleText], []);
        var activation = card.Name == Excavation
            ? new ActivatedAbility(card.Id + Suffix, "Draw a card", [new MagicManaCost(new(1, [])), new SacrificeLandActivationCost()],
                [], [new DrawCardsEffect(1)], card.OracleText)
            : new ActivatedAbility(card.Id + Suffix, "Return creature card to its owner's hand", [new MagicManaCost(new(4, []))],
                [MagicTargets.CreatureCardInAnyGraveyard], [new ReturnToHandEffect()], card.OracleText);
        return new([activation], [], []);
    }

    internal static bool IsExcavation(ICardAbility? ability) => ability is ActivatedAbility
    {
        Id: ExcavationId + Suffix, Text: ExcavationText, IsManaAbility: false, CanActivateOnSelf: true, Activation.Count: 0,
        Costs: [MagicManaCost { Cost: { Value: 1, Colors.Count: 0 } }, SacrificeLandActivationCost],
        Targets.Count: 0, Effects: [DrawCardsEffect { Value: StaticValue { Value: 1 }, Who: null }],
    };

    internal static bool IsRevel(ICardAbility? ability) => ability is ActivatedAbility
    {
        Id: RevelId + Suffix, Text: RevelText or ModernRevelText, IsManaAbility: false, CanActivateOnSelf: true, Activation.Count: 0,
        Costs: [MagicManaCost { Cost: { Value: 4, Colors.Count: 0 } }],
        Targets: [var target], Effects: [ReturnToHandEffect { ToController: false }],
    } && ReferenceEquals(target, MagicTargets.CreatureCardInAnyGraveyard);

    internal static bool Supports(CardDefinition card, ICardAbility ability) => Matches(card) && ability.Text == card.OracleText
        && (card.Name == Excavation ? IsExcavation(ability) : IsRevel(ability));

    private static MagicMana.ManaCost CastCost(CardDefinition card) => card.Name == Excavation
        ? new(1, [MagicColors.Blue]) : new(2, [MagicColors.Black]);

    private static bool MatchesCost(MagicMana.ManaCost cost, MagicMana.ManaCost expected) =>
        cost.Value == expected.Value && cost.Colors.SequenceEqual(expected.Colors);

    internal static ICardAbility? ReadSpell(CardDefinition card) => Matches(card)
        ? new ActivatedAbility(card.Id + ":spell", "Cast " + card.Name, [new MagicManaCost(CastCost(card))], [], [], card.OracleText) : null;

    internal static bool Accept(MagicCardPool pool, CardDefinition card) => Matches(card) && MatchesCost(pool.GetManaCost(card), CastCost(card))
        && pool.GetTargetSpecs(card).Count == 0 && pool.TargetsEntryOf(card.Id).Count == 0 && MagicCardPool.StaticEffectsOf(card).Count == 0
        && pool.SpellEntryOf(card.Id) is ActivatedAbility { IsManaAbility: false, CanActivateOnSelf: true, Activation.Count: 0,
            Targets.Count: 0, Effects.Count: 0, Costs: [MagicManaCost cast] } spell
        && spell.Id == card.Id + ":spell" && spell.Text == card.OracleText && MatchesCost(cast.Cost, CastCost(card))
        && pool.GetAbilities(card) is [ActivatedAbility activation] && Supports(card, activation);
}
