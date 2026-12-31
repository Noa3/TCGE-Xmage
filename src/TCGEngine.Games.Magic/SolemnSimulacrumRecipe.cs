// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

internal static class SolemnSimulacrumRecipe
{
    internal const string Name = "Solemn Simulacrum";
    private const string Cost = "{4}", SearchSuffix = ":trigger0", DrawSuffix = ":optional-death-draw";
    private const string SearchBody = ", you may search your library for a basic land card, put that card onto the battlefield tapped, then shuffle";
    private const string DrawBody = ", you may draw a card.";
    private static readonly MagicMana.ManaCost Price = new(4, []);
    private static readonly EntryLibrarySearchEffect Search = new("basic land", optionalSearch: true, toBattlefield: true, tapOnArrival: true);
    private static readonly DrawCardsEffect Draw = new(1);

    private enum Wording { Legacy, ShortShuffle, ShortEntry, ThisCreature }

    private sealed record Printing(string Set, string Number, Wording Text = Wording.Legacy, string IdSuffix = "", string Rarity = "R")
    {
        internal string Id => "solemn-simulacrum|" + XmageCard.Slug(Set) + IdSuffix;
        internal string Entry => (Text switch
        {
            Wording.ShortEntry => "When Solemn Simulacrum enters",
            Wording.ThisCreature => "When this creature enters",
            _ => "When Solemn Simulacrum enters the battlefield",
        }) + SearchBody + (Text == Wording.Legacy ? " your library." : ".");
        internal string Death => (Text == Wording.ThisCreature ? "When this creature dies" : "When Solemn Simulacrum dies") + DrawBody;
        internal string Oracle => Entry + "$" + Death;
    }

    private static readonly IReadOnlyDictionary<string, Printing> Printings = new Printing[]
    {
        new("Commander 2014", "271"), new("Magic 2012", "217"), new("Commander 2011", "262"), new("Mirrodin", "245"),
        new("Commander 2015", "269"), new("Masterpiece Series", "25", Rarity: "M"), new("Commander 2016", "273"),
        new("Commander 2019", "222"), new("Commander 2020", "253"), new("Core Set 2021", "239"),
        new("Core Set 2021", "319", IdSuffix: "#1"), new("Commander 2021", "264"),
        new("Forgotten Realms Commander", "216", Wording.ShortShuffle),
        new("Commander Legends: Battle for Baldur's Gate", "872", Wording.ShortShuffle),
        new("New Capenna Commander", "380", Wording.ShortShuffle), new("Dominaria United Commander", "191", Wording.ShortShuffle),
        new("The Brothers' War Commander", "161", Wording.ShortShuffle), new("Jumpstart 2022", "797", Wording.ShortShuffle),
        new("Phyrexia: All Will Be One Commander", "141", Wording.ShortShuffle), new("Commander Masters", "973", Wording.ShortShuffle),
        new("Doctor Who", "246", Wording.ShortShuffle), new("Fallout", "240", Wording.ShortShuffle),
        new("Modern Horizons 3 Commander", "306", Wording.ShortShuffle), new("Bloomburrow Commander", "284", Wording.ShortShuffle),
        new("Foundations", "257", Wording.ShortEntry),
        new("Duskmourn: House of Horror Commander", "253", Wording.ThisCreature), new("Aetherdrift Commander", "138", Wording.ThisCreature),
        new("Final Fantasy Commander", "360", Wording.ThisCreature), new("Tarkir: Dragonstorm Commander", "325", Wording.ThisCreature),
        new("Marvel Super Heroes Commander", "215", Wording.ThisCreature), new("Marvel Super Heroes Commander", "453", Wording.ThisCreature, "#1"),
        new("Secrets of Strixhaven Commander", "355", Wording.ThisCreature),
    }.ToDictionary(printing => printing.Id, StringComparer.Ordinal);

    private static Printing? Find(string id, string name, string? set, string? number, string? rarity,
        string? cost, IReadOnlyList<string> types, string text) => name == Name && Printings.TryGetValue(id, out var printing)
        && (set, number, rarity, cost, text) == (printing.Set, printing.Number, printing.Rarity, Cost, printing.Oracle)
        && types is [MagicCardTypes.Artifact, MagicCardTypes.Creature, "Golem"] ? printing : null;

    private static Printing? Match(CardDefinition card) => card.Stats is { Power: 2, Toughness: 2, Extra.Count: 0 }
        && card.Keywords.Count == 0 && card.ManaValue == 4 && card.ManaColors.Count == 0 && card.RulesText == card.OracleText
        ? Find(card.Id, card.Name, card.SetCode, card.CollectorNumber, card.Rarity, card.PrintedManaCost, card.Types, card.OracleText) : null;

    internal static OracleInterpreter.Result Read(XmageCard card)
    {
        if (card is not { Power: "2", Toughness: "2", Loyalty: null, ManaValue: 4, ManaColors.Count: 0 }
            || Find(card.Id, card.Name, card.SetName, card.CollectorNumber, card.Rarity, card.ManaCost, card.Types, card.OracleText) is not { } printing
            || card.Variant != printing.IdSuffix)
            return new([], [card.OracleText], []);
        return new([
            new TriggeredAbility(card.Id + SearchSuffix, printing.Entry[..printing.Entry.IndexOf(',')], TriggerType.OnEnterBattlefield,
                [], [], [Search], printing.Entry),
            new TriggeredAbility(card.Id + DrawSuffix, "Solemn Simulacrum dies", TriggerType.OnDestroyed,
                [], [], [Draw], printing.Death, [new DiesAsItselfCondition()]),
        ], [], []);
    }

    internal static ActivatedAbility? ReadSpell(CardDefinition card) => Match(card) is null ? null
        : new(card.Id + ":spell", Name, [new MagicManaCost(Price)], [], [], card.OracleText);

    internal static string? SearchSource(ICardAbility? ability) => ability is TriggeredAbility
    {
        Trigger: TriggerType.OnEnterBattlefield, Step: "", NeedsOnBattlefield: true,
        Conditions.Count: 0, Targets.Count: 0, Costs.Count: 0,
        Effects: [EntryLibrarySearchEffect { Subject: "basic land", OptionalSearch: true, ForSpell: false, ForActivation: false,
            MaximumCards: 1, SplitToHand: false, RevealSelected: true, ToLibraryTop: false, ExileTargetController: false,
            ToBattlefield: true, TapOnArrival: true, ToGraveyard: false }],
    } && SourcePrinting(ability, SearchSuffix) is { } source && ability.Text == source.Entry ? source.Id : null;

    internal static string? DeathSource(ICardAbility? ability) => ability is TriggeredAbility
    {
        Trigger: TriggerType.OnDestroyed, Step: "", NeedsOnBattlefield: true,
        Targets.Count: 0, Costs.Count: 0, Conditions: [DiesAsItselfCondition],
        Effects: [DrawCardsEffect { Count: 1, Who: null }],
    } && SourcePrinting(ability, DrawSuffix) is { } source && ability.Text == source.Death ? source.Id : null;

    private static Printing? SourcePrinting(ICardAbility ability, string suffix) => ability.Id.EndsWith(suffix, StringComparison.Ordinal)
        ? Printings.GetValueOrDefault(ability.Id[..^suffix.Length]) : null;

    internal static bool SupportsSearch(CardDefinition card, TriggeredAbility trigger) => SearchSource(trigger) == card.Id && Match(card) is not null;
    internal static bool SupportsDeath(CardDefinition card, TriggeredAbility trigger) => DeathSource(trigger) == card.Id && Match(card) is not null;

    internal static bool Accept(MagicCardPool pool, CardDefinition card) => Match(card) is not null
        && pool.GetAbilities(card) is [TriggeredAbility entry, TriggeredAbility death]
        && SupportsSearch(card, entry) && SupportsDeath(card, death)
        && card.Costs is [MagicManaCost printed] && IsPrice(printed.Cost)
        && pool.CostsEntryOf(card.Id) is [MagicManaCost registered] && IsPrice(registered.Cost) && IsPrice(pool.GetManaCost(card))
        && pool.GetTargetSpecs(card).Count == 0 && pool.TargetsEntryOf(card.Id).Count == 0 && MagicCardPool.StaticEffectsOf(card).Count == 0
        && pool.SpellEntryOf(card.Id) is ActivatedAbility { IsManaAbility: false, CanActivateOnSelf: true,
            Activation.Count: 0, Targets.Count: 0, Effects.Count: 0, Costs: [MagicManaCost { Cost: var cost }] } spell
        && spell.Id == card.Id + ":spell" && spell.Text == card.OracleText && IsPrice(cost);

    private static bool IsPrice(MagicMana.ManaCost cost) => cost.Value == 4 && cost.Colors.Count == 0;
}
