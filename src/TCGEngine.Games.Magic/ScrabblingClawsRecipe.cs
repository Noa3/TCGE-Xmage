// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

internal static class ScrabblingClawsRecipe
{
    internal const string Name = "Scrabbling Claws";
    private const string ChoiceSuffix = ":tap_target_exiles_from_graveyard";
    private const string ExileDrawSuffix = ":sacrifice_exile_graveyard_card_draw";
    private const string ChoiceText = ": Target player exiles a card from their graveyard.";
    private const string ExileDrawText = ": Exile target card from a graveyard. Draw a card.";

    private static bool Printing(string id, string? set, string? number) => (id, set, number) is
        (("scrabbling-claws|mirrodin", "Mirrodin", "237")
        or ("scrabbling-claws|commander-2018", "Commander 2018", "218")
        or ("scrabbling-claws|ravnica-allegiance", "Ravnica Allegiance", "238"));

    private static bool Text(string text, out string[] fields)
    {
        fields = text.Split('$');
        return fields is ["{T}" + ChoiceText or "{tap}" + ChoiceText,
            "{1}, Sacrifice Scrabbling Claws" + ExileDrawText or "{1}, Sacrifice this artifact" + ExileDrawText];
    }

    internal static OracleInterpreter.Result Read(XmageCard card) => card.Name == Name
        && Printing(card.Id, card.SetName, card.CollectorNumber) && card.Types is [MagicCardTypes.Artifact]
        && card.ManaCost == "{1}" && card.Power.Length == 0 && card.Toughness.Length == 0 && card.Loyalty is null
        && Text(card.OracleText, out var fields)
        ? new([
            new ActivatedAbility(card.Id + ChoiceSuffix, "Target player exiles a card from their graveyard",
                [new TapCost()], [new PlayerTargetSpec()], [new RelicGraveyardChoiceEffect()], fields[0]),
            new ActivatedAbility(card.Id + ExileDrawSuffix, "Exile target card from a graveyard and draw a card",
                [new MagicManaCost(new MagicMana.ManaCost(1, [])), new SacrificeCost(1)],
                [MagicTargets.CardInAnyGraveyard], [new ExileEffect(), new DrawCardsEffect(1)], fields[1]),
        ], [], [])
        : new([], [card.OracleText], []);

    private static bool Matches(CardDefinition card, out string[] fields) => Text(card.OracleText, out fields)
        && card.Name == Name && Printing(card.Id, card.SetCode, card.CollectorNumber)
        && card.Types is [MagicCardTypes.Artifact] && card.PrintedManaCost == "{1}" && card.ManaValue == 1
        && card.ManaColors.Count == 0 && card.RulesText == card.OracleText && card.Keywords.Count == 0
        && card.Stats is { Power: 0, Toughness: 0, Extra.Count: 0 };

    internal static bool IsChoice(ICardAbility ability) => ability.Id.StartsWith("scrabbling-claws|", StringComparison.Ordinal)
        && ability.Id.EndsWith(ChoiceSuffix, StringComparison.Ordinal)
        && ability is ActivatedAbility { CanActivateOnSelf: true, IsManaAbility: false, Activation.Count: 0,
            Costs: [TapCost], Targets: [PlayerTargetSpec { OpponentsOnly: false }], Effects: [RelicGraveyardChoiceEffect] };

    internal static bool IsExileDraw(ICardAbility? ability) => ability is ActivatedAbility
        { CanActivateOnSelf: true, IsManaAbility: false, Activation.Count: 0,
            Costs: [MagicManaCost { Cost: { Value: 1, Colors.Count: 0 } }, SacrificeCost { Count: 1 }],
            Targets: [var target], Effects: [ExileEffect, DrawCardsEffect { Count: 1, Who: null }] }
        && ability.Id.StartsWith("scrabbling-claws|", StringComparison.Ordinal)
        && ability.Id.EndsWith(ExileDrawSuffix, StringComparison.Ordinal) && ReferenceEquals(target, MagicTargets.CardInAnyGraveyard);

    internal static bool SupportsChoice(CardDefinition card, ICardAbility ability) => Matches(card, out var fields)
        && ability.Id == card.Id + ChoiceSuffix && ability.Text == fields[0] && IsChoice(ability);

    internal static bool SupportsExileDraw(CardDefinition card, ICardAbility ability) => Matches(card, out var fields)
        && ability.Id == card.Id + ExileDrawSuffix && ability.Text == fields[1] && IsExileDraw(ability);

    internal static string? ChoiceDefinitionId(ICardAbility ability) => IsChoice(ability) ? ability.Id[..^ChoiceSuffix.Length] : null;

    internal static bool Accept(MagicCardPool pool, CardDefinition card) => Matches(card, out _)
        && pool.GetManaCost(card) is { Value: 1, Colors.Count: 0 }
        && card.Costs is [MagicManaCost { Cost: { Value: 1, Colors.Count: 0 } }]
        && pool.CostsEntryOf(card.Id) is [MagicManaCost { Cost: { Value: 1, Colors.Count: 0 } }]
        && pool.GetTargetSpecs(card).Count == 0 && pool.TargetsEntryOf(card.Id).Count == 0
        && pool.SpellEntryOf(card.Id) is null && MagicCardPool.StaticEffectsOf(card).Count == 0
        && pool.GetAbilities(card) is [ActivatedAbility choice, ActivatedAbility exileDraw]
        && SupportsChoice(card, choice) && SupportsExileDraw(card, exileDraw);
}
