// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

internal static class PhyrexianFurnaceRecipe
{
    internal const string Name = "Phyrexian Furnace";
    private const string PrintingId = "phyrexian-furnace|weatherlight";
    private const string TapSuffix = ":tap_exile_bottom_graveyard_card";
    private const string ExileDrawSuffix = ":sacrifice_exile_graveyard_card_draw";
    private const string TapText = ": Exile the bottom card of target player's graveyard.";
    private const string ExileDrawText = ": Exile target card from a graveyard. Draw a card.";

    private static bool Printing(string id, string? set, string? number) =>
        (id, set, number) is (PrintingId, "Weatherlight", "155");

    private static bool Text(string text, out string[] fields)
    {
        fields = text.Split('$');
        return fields is ["{T}" + TapText or "{tap}" + TapText, "{1}, Sacrifice Phyrexian Furnace" + ExileDrawText];
    }

    internal static OracleInterpreter.Result Read(XmageCard card) => card.Name == Name
        && Printing(card.Id, card.SetName, card.CollectorNumber) && card.Types is [MagicCardTypes.Artifact]
        && card.ManaCost == "{1}" && card.Power.Length == 0 && card.Toughness.Length == 0 && card.Loyalty is null
        && Text(card.OracleText, out var fields)
        ? new([
            new ActivatedAbility(card.Id + TapSuffix, "Exile the bottom card of target player's graveyard",
                [new TapCost()], [new PlayerTargetSpec()], [new ExileBottomGraveyardCardEffect()], fields[0]),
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

    private static bool IsTap(ICardAbility ability) => ability.Id == PrintingId + TapSuffix
        && ability is ActivatedAbility { CanActivateOnSelf: true, IsManaAbility: false, Activation.Count: 0,
            Costs: [TapCost], Targets: [PlayerTargetSpec { OpponentsOnly: false }], Effects: [ExileBottomGraveyardCardEffect] };

    internal static bool IsExileDraw(ICardAbility? ability) => ability is ActivatedAbility
        { CanActivateOnSelf: true, IsManaAbility: false, Activation.Count: 0,
            Costs: [MagicManaCost { Cost: { Value: 1, Colors.Count: 0 } }, SacrificeCost { Count: 1 }],
            Targets: [var target], Effects: [ExileEffect, DrawCardsEffect { Count: 1, Who: null }] }
        && ability.Id == PrintingId + ExileDrawSuffix && ReferenceEquals(target, MagicTargets.CardInAnyGraveyard);

    internal static bool SupportsTap(CardDefinition card, ICardAbility ability) => Matches(card, out var fields)
        && ability.Text == fields[0] && IsTap(ability);

    internal static bool SupportsExileDraw(CardDefinition card, ICardAbility ability) => Matches(card, out var fields)
        && ability.Text == fields[1] && IsExileDraw(ability);

    internal static bool Accept(MagicCardPool pool, CardDefinition card) => Matches(card, out _)
        && pool.GetManaCost(card) is { Value: 1, Colors.Count: 0 }
        && card.Costs is [MagicManaCost { Cost: { Value: 1, Colors.Count: 0 } }]
        && pool.CostsEntryOf(card.Id) is [MagicManaCost { Cost: { Value: 1, Colors.Count: 0 } }]
        && pool.GetTargetSpecs(card).Count == 0 && pool.TargetsEntryOf(card.Id).Count == 0
        && pool.SpellEntryOf(card.Id) is null && MagicCardPool.StaticEffectsOf(card).Count == 0
        && pool.GetAbilities(card) is [ActivatedAbility tap, ActivatedAbility exileDraw]
        && SupportsTap(card, tap) && SupportsExileDraw(card, exileDraw);
}

internal sealed class ExileBottomGraveyardCardEffect : EffectComponent
{
    public override string Id => "exile-bottom-target-player-graveyard-card";
    public override string Describe() => "exile the bottom card of target player's graveyard";

    public override void Resolve(EffectContext context)
    {
        if (context.PlayerTargetOrNull(0) is not { HasLost: false } target) return;
        var graveyard = ZoneId.Of(ZoneKind.Graveyard, target.Id);
        if (!context.State.TryGetZone(graveyard, out var pile) || pile.Count == 0
            || context.State.Cards.TryGet(pile.Order[^1]) is not { IsToken: false } card || card.Zone != graveyard)
            return;

        // The player is the target. The card is determined from the current pile on resolution.
        context.Runtime.MoveCard(card.Id, ZoneId.Of(ZoneKind.Exile, card.Owner));
        context.Log($"Exile {MagicCardNames.Name(context, card)}.");
    }
}
