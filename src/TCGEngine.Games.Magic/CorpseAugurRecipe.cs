// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using System.Globalization;
using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>
/// "When Corpse Augur dies, you draw X cards and you lose X life, where X is the number
/// of creature cards in target player's graveyard." (Corpse Augur): a targeted dies
/// trigger (the death-counter-draw recipe shape) whose X reads the chosen player's
/// graveyard at resolution.
/// </summary>
internal static class CorpseAugurRecipe
{
    internal const string Name = "Corpse Augur";
    // The ":event" prefix is what TargetedTriggerBody.IsGeneric keys its placement on.
    internal const string Death = ":event-augur";
    internal const string Text = "When Corpse Augur dies, you draw X cards and you lose X life, where X is the number of creature cards in target player's graveyard.";
    private static readonly MagicMana.ManaCost Price = new(3, [MagicColors.Black]);

    internal static bool Knows(string name) => name == "Corpse Augur";

    private static bool MatchesShape(string name, string id, string set, string number, IReadOnlyList<string> types, string? price, string text) =>
        name == "Corpse Augur" && id == XmageCard.Slug(name) + "|" + XmageCard.Slug(set)
        && types is [MagicCardTypes.Creature, "Zombie Wizard"] && price == Price.Describe() && text == Text;

    internal static bool Matches(CardDefinition definition) =>
        MatchesShape(definition.Name, definition.Id, definition.SetCode, definition.CollectorNumber, definition.Types, definition.PrintedManaCost, definition.OracleText)
        && definition.OracleText == definition.RulesText
        && definition.Stats is { Power: 4, Toughness: 2, Extra.Count: 0 }
        && definition.Keywords.Count == 0;

    internal static bool Matches(XmageCard card) =>
        MatchesShape(card.Name, card.Id, card.SetName, card.CollectorNumber, card.Types, card.ManaCost, card.OracleText)
        && card.Loyalty is null && card.Power == "4" && card.Toughness == "2";

    internal static OracleInterpreter.Result ReadOracle(XmageCard card)
    {
        if (!Matches(card)) return new([], [card.OracleText], []);
        var death = new TriggeredAbility(card.Id + Death, card.Name + " dies", TriggerType.OnDestroyed, [],
            [new PlayerTargetSpec()],
            [new DrawCardsEffect(new TargetGraveyardCreatureCount()),
             new ChangeLifeEffect(new ScaledValue(new TargetGraveyardCreatureCount(), -1))],
            Text, [new DiesAsItselfCondition()], needsOnBattlefield: true, step: "");
        return new([death], [], []);
    }

    internal static bool SupportsDeath(CardDefinition definition, TriggeredAbility ability) =>
        Matches(definition)
        && ability is { Trigger: TriggerType.OnDestroyed, Costs.Count: 0, NeedsOnBattlefield: true, Step.Length: 0,
            Conditions: [DiesAsItselfCondition], Targets: [PlayerTargetSpec],
            Effects: [DrawCardsEffect { Value: TargetGraveyardCreatureCount, Who: null },
                      ChangeLifeEffect { Value: ScaledValue { Factor: -1, Base: TargetGraveyardCreatureCount }, Who: null }] }
        && ability.Id == definition.Id + Death && ability.Text == Text
        && definition.OracleText.Split('$').Any(field => field.Trim() == ability.Text);

    internal static ICardAbility? ReadSpell(CardDefinition definition) => Matches(definition)
        ? new ActivatedAbility(definition.Id + ":spell", "Cast " + definition.Name, [new MagicManaCost(Price)], [], [], definition.OracleText)
        : null;

    private static bool PriceMatches(MagicMana.ManaCost actual) =>
        actual.Value == Price.Value && actual.Colors.SequenceEqual(Price.Colors);

    internal static bool Accept(MagicCardPool pool, CardDefinition definition) => Matches(definition)
        && pool.GetAbilities(definition) is [TriggeredAbility death] && SupportsDeath(definition, death)
        && PriceMatches(pool.GetManaCost(definition)) && pool.GetTargetSpecs(definition).Count == 0
        && pool.TargetsEntryOf(definition.Id).Count == 0 && MagicCardPool.StaticEffectsOf(definition).Count == 0
        && pool.SpellEntryOf(definition.Id) is ActivatedAbility { IsManaAbility: false, CanActivateOnSelf: true, Activation.Count: 0,
            Targets.Count: 0, Effects.Count: 0, Costs: [MagicManaCost cost] } spell
        && spell.Id == definition.Id + ":spell" && spell.Text == definition.OracleText && PriceMatches(cost.Cost);
}

/// <summary>Creature cards in the targeted player's graveyard, read at resolution.</summary>
internal sealed record TargetGraveyardCreatureCount : IDynamicValue
{
    public string Describe() => "the number of creature cards in target player's graveyard";

    public int Amount(MatchState state, AbilityResolution resolution) =>
        resolution.PlayerTargets.FirstOrDefault() is { } player
        ? state.Zone(ZoneId.Of(ZoneKind.Graveyard, player)).Order
            .Count(id => state.Cards.GetDefinition(id).HasType(MagicCardTypes.Creature))
        : 0;
}
