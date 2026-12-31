// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>Corrects the destination for these already-admitted, whole imported programs.</summary>
internal static class LibrarySearchDestinationRecipe
{
    internal const string ClericId = "moon-blessed-cleric|adventures-in-the-forgotten-realms";
    internal const string ClericTriggerId = ClericId + ":trigger0";
    private const string ClericText = "Divine Intervention — When Moon-Blessed Cleric enters the battlefield, you may search your library for an enchantment card, reveal it, then shuffle and put that card on top.";
    private static readonly EntryLibrarySearchEffect ClericSearch = new("enchantment", toLibraryTop: true);
    private static readonly EntryLibrarySearchEffect EntombSearch = new("card", optionalSearch: false, forSpell: true, revealSelected: false, toGraveyard: true);

    private static bool EntombPrinting(string id, string? edition, string? slot) => (id, edition, slot) is
        ("entomb|judge-promo", "Judge Promo", "56") or
        ("entomb|odyssey", "Odyssey", "132") or
        ("entomb|premium-deck-series-graveborn", "Premium Deck Series: Graveborn", "14") or
        ("entomb|eternal-masters", "Eternal Masters", "87") or
        ("entomb|masterpiece-series-amonkhet", "Masterpiece Series Amonkhet", "23") or
        ("entomb|avatar-the-last-airbender-eternal", "Avatar: The Last Airbender Eternal", "310");

    private static bool IsEntomb(string id, string? edition, string? slot, string name, string? cost, string text, IReadOnlyList<string> types) =>
        EntombPrinting(id, edition, slot) && name == "Entomb" && cost == "{B}" && types is [MagicCardTypes.Instant]
        && text is "Search your library for a card and put that card into your graveyard. Then shuffle your library."
            or "Search your library for a card, put that card into your graveyard, then shuffle.";

    internal static bool IsEntomb(CardDefinition card) => IsEntomb(card.Id, card.SetCode, card.CollectorNumber, card.Name, card.PrintedManaCost, card.OracleText, card.Types)
        && card.ManaValue == 0 && card.ManaColors is ["Black"] && card.Keywords.Count == 0
        && card.Stats is { Power: 0, Toughness: 0, Extra.Count: 0 };

    private static bool IsCleric(string id, string? edition, string? slot, string name, string? cost, string text, IReadOnlyList<string> types) =>
        (id, edition, slot, name, cost, text) == (ClericId, "Adventures in the Forgotten Realms", "26", "Moon-Blessed Cleric", "{2}{W}", ClericText)
        && types is [MagicCardTypes.Creature, "Human Elf Cleric"];

    internal static bool IsCleric(CardDefinition card) => IsCleric(card.Id, card.SetCode, card.CollectorNumber, card.Name, card.PrintedManaCost, card.OracleText, card.Types)
        && card.ManaValue == 2 && card.ManaColors is ["White"] && card.Keywords.Count == 0
        && card.Stats is { Power: 3, Toughness: 2, Extra.Count: 0 };

    internal static OracleInterpreter.Result? ReadOracle(XmageCard card)
    {
        // ReadSpell owns Entomb's single spell program. Do not leave a duplicate legacy :spell ability.
        if (IsEntomb(card.Id, card.SetName, card.CollectorNumber, card.Name, card.ManaCost, card.OracleText, card.Types)
            && card.Power.Length == 0 && card.Toughness.Length == 0 && card.Loyalty is null)
            return new([], [], []);
        if (IsCleric(card.Id, card.SetName, card.CollectorNumber, card.Name, card.ManaCost, card.OracleText, card.Types)
            && card.Power == "3" && card.Toughness == "2" && card.Loyalty is null)
            return new([new TriggeredAbility(ClericTriggerId, "Triggered ability", TriggerType.OnEnterBattlefield, [], [], [ClericSearch], ClericText)], [], []);
        return null;
    }

    internal static ActivatedAbility? ReadSpell(CardDefinition card, MagicMana.ManaCost? price)
    {
        if (IsEntomb(card))
            return new(card.Id + ":spell", "Cast Entomb", [new MagicManaCost(price ?? new(0, [MagicColors.Black]))], [], [EntombSearch], card.OracleText);
        if (IsCleric(card))
            return new(card.Id + ":spell", "Cast Moon-Blessed Cleric", [new MagicManaCost(price ?? new(2, [MagicColors.White]))], [], [], ClericText);
        return null;
    }

    internal static bool IsRepairedSearch(IEffect effect) =>
        ReferenceEquals(effect, EntombSearch) || ReferenceEquals(effect, ClericSearch);

    internal static bool SupportsEntomb(CardDefinition card, ICardAbility ability) => IsEntomb(card)
        && ability is ActivatedAbility { IsManaAbility: false, Activation.Count: 0, Targets.Count: 0, Costs: [MagicManaCost price], Effects: [var effect] }
        && ability.Id == card.Id + ":spell" && ability.Text == card.OracleText
        && price.Cost is { Value: 0, Colors: [MagicColors.Black] } && ReferenceEquals(effect, EntombSearch);

    internal static bool SupportsCleric(CardDefinition card, TriggeredAbility ability) => IsCleric(card)
        && ability.Id == ClericTriggerId && ability.Text == ClericText && ability.Trigger == TriggerType.OnEnterBattlefield
        && ability.NeedsOnBattlefield && ability.Step.Length == 0 && ability.Conditions.Count == 0
        && ability.Costs.Count == 0 && ability.Targets.Count == 0
        && ability.Effects is [var effect] && ReferenceEquals(effect, ClericSearch);
}
