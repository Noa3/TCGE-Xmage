// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using System.Globalization;
using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>Whole self-entry life-gain and draw programs for the Foundations printings.</summary>
internal static class EntryLifeDrawRecipe
{
    private const string Overseer = "Inspiring Overseer", Cloudblazer = "Cloudblazer";
    private const string Suffix = ":entry_life_draw";

    private sealed record Printing(string Name, string Set, string Number, string Rarity, string Cost,
        int Generic, MagicColors[] Colors, string Subtype, int Toughness, int DrawCount)
    {
        internal string Id => XmageCard.Slug(Name) + "|" + XmageCard.Slug(Set);
        internal string Entry => $"When {Name} enters, you gain {DrawCount} life and draw "
            + (DrawCount == 1 ? "a card." : "two cards.");
        internal string Text => "Flying$" + Entry;
        internal bool Matches(string name, string set, string number, string rarity, string? cost, IReadOnlyList<string> types,
            string text) => name == Name && set == Set && number == Number && rarity == Rarity && cost == Cost
            && types is [MagicCardTypes.Creature, var subtype] && subtype == Subtype && text == Text;
    }

    // Legacy printings already have a life-only program. Do not change that replay boundary here.
    private static readonly IReadOnlyDictionary<string, Printing> Printings = new Printing[]
    {
        new(Overseer, "Foundations", "496", "C", "{2}{W}", 2, [MagicColors.White], "Angel Cleric", 1, 1),
        new(Overseer, "Foundations Jumpstart", "212", "C", "{2}{W}", 2, [MagicColors.White], "Angel Cleric", 1, 1),
        new(Cloudblazer, "Foundations", "653", "U", "{3}{W}{U}", 3, [MagicColors.White, MagicColors.Blue], "Human Scout", 2, 2),
    }.ToDictionary(printing => printing.Id, StringComparer.Ordinal);

    internal static bool IsCandidate(string name, string set) => name == Overseer && set is "Foundations" or "Foundations Jumpstart"
        || name == Cloudblazer && set == "Foundations";

    internal static OracleInterpreter.Result Read(XmageCard card) => Printings.TryGetValue(card.Id, out var printing)
        && card.Loyalty is null && card.Power == "2" && card.Toughness == printing.Toughness.ToString(CultureInfo.InvariantCulture)
        && printing.Matches(card.Name, card.SetName, card.CollectorNumber, card.Rarity, card.ManaCost, card.Types, card.OracleText)
        ? new([new TriggeredAbility(card.Id + Suffix, "Triggered ability", TriggerType.OnEnterBattlefield, [], [],
            [new ChangeLifeEffect(printing.DrawCount), new DrawCardsEffect(printing.DrawCount)], printing.Entry)], [], [MagicKeywords.Flying])
        : new([], [card.OracleText], []);

    private static Printing? Match(CardDefinition card) => Printings.TryGetValue(card.Id, out var printing)
        && card.RulesText == card.OracleText && card.Keywords is [MagicKeywords.Flying] && card.ManaValue == printing.Generic
        && card.Stats is { Power: 2, Toughness: var toughness, Extra.Count: 0 } && toughness == printing.Toughness
        && printing.Matches(card.Name, card.SetCode, card.CollectorNumber, card.Rarity, card.PrintedManaCost, card.Types, card.OracleText)
        ? printing : null;

    internal static string? Source(ICardAbility? ability) => ability is TriggeredAbility
        { Trigger: TriggerType.OnEnterBattlefield, NeedsOnBattlefield: true, Step: "", Costs.Count: 0, Targets.Count: 0,
            Conditions.Count: 0, Effects: [ChangeLifeEffect { Value: StaticValue life, Who: null }, DrawCardsEffect { Value: StaticValue draw, Who: null }] }
        && ability.Id.EndsWith(Suffix, StringComparison.Ordinal) && Printings.TryGetValue(ability.Id[..^Suffix.Length], out var printing)
        && ability.Text == printing.Entry && life.Value == printing.DrawCount && draw.Value == printing.DrawCount ? printing.Id : null;

    internal static bool Supports(CardDefinition card, TriggeredAbility ability) => Source(ability) == card.Id && Match(card) is not null;

    internal static int DrawCount(ICardAbility? ability) => Source(ability) is { } id ? Printings[id].DrawCount : 0;

    internal static bool Accept(MagicCardPool pool, CardDefinition card) => Match(card) is { } printing
        && pool.GetAbilities(card) is [TriggeredAbility entry] && Supports(card, entry)
        && pool.GetManaCost(card) is { } mana && mana.Value == printing.Generic && mana.Colors.SequenceEqual(printing.Colors)
        && pool.GetTargetSpecs(card).Count == 0 && pool.TargetsEntryOf(card.Id).Count == 0
        && MagicCardPool.StaticEffectsOf(card).Count == 0 && pool.SpellEntryOf(card.Id) is null;
}
