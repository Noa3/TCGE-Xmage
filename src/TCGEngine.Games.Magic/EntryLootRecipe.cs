// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using System.Globalization;
using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>Complete target-free creature programs that draw one card, then discard one card on entry.</summary>
internal static class EntryLootRecipe
{
    private const string Suffix = ":entry_loot";
    private sealed record Printing(string Set, string Number, bool ShortEntry = false);
    private sealed record Program(string Subtype, int Power, int Toughness, int Generic, Printing[] Printings,
        int BlueCount = 1, bool Flying = false)
    {
        internal string Cost => FormattableString.Invariant($"{{{Generic}}}") + string.Concat(Enumerable.Repeat("{U}", BlueCount));
        internal IReadOnlyList<MagicColors> Colors { get; } = Enumerable.Repeat(MagicColors.Blue, BlueCount).ToArray();
        internal IReadOnlyList<string> Keywords { get; } = Flying ? [MagicKeywords.Flying] : [];
        internal string Text(string name, Printing printing) => (Flying ? "Flying$" : "")
            + $"When {name} enters{(printing.ShortEntry ? "" : " the battlefield")}, draw a card, then discard a card.";
        internal bool Matches(string name, string id, string set, string number, string? cost, IReadOnlyList<string> types, string text) =>
            id == XmageCard.Slug(name) + "|" + XmageCard.Slug(set)
            && cost == Cost && types is [MagicCardTypes.Creature, var subtype] && subtype == Subtype
            && Printings.Any(printing => printing.Set == set && printing.Number == number && text == Text(name, printing));
    }

    private static readonly IReadOnlyDictionary<string, Program> Programs = new Dictionary<string, Program>(StringComparer.Ordinal)
    {
        ["Bellowing Crier"] = new("Frog Advisor", 2, 1, 1, [new("Bloomburrow", "42", ShortEntry: true)]),
        ["Elite Instructor"] = new("Human Wizard", 2, 2, 2, [new("Theros Beyond Death", "49"), new("Jumpstart 2022", "290")]),
        ["Merfolk Traders"] = new("Merfolk", 1, 2, 1, [new("Weatherlight", "43")]),
        ["Vodalian Merchant"] = new("Merfolk", 1, 2, 1, [new("Invasion", "85")]),
        ["Owl Familiar"] = new("Bird", 1, 1, 1, [new("Masters Edition IV", "54"), new("Portal", "64"),
            new("Starter 1999", "43"), new("Vintage Masters", "85"), new("Foundations Jumpstart", "342", ShortEntry: true)], Flying: true),
        ["Screeching Drake"] = new("Drake", 2, 2, 3, [new("Masters Edition II", "63"), new("Portal Second Age", "44")], Flying: true),
        ["Sky-Eel School"] = new("Fish", 3, 3, 3, [new("Scars of Mirrodin", "44"), new("Foundations Jumpstart", "359", ShortEntry: true)],
            BlueCount: 2, Flying: true),
        ["Quicksilver Fisher"] = new("Phyrexian Drake", 4, 3, 3, [new("Phyrexia: All Will Be One", "66")], BlueCount: 2, Flying: true),
    };

    internal static bool Knows(string name) => Programs.ContainsKey(name);

    internal static OracleInterpreter.Result Read(XmageCard card)
    {
        if (!Programs.TryGetValue(card.Name, out var program) || card.Loyalty is not null
            || card.Power != program.Power.ToString(CultureInfo.InvariantCulture)
            || card.Toughness != program.Toughness.ToString(CultureInfo.InvariantCulture)
            || !program.Matches(card.Name, card.Id, card.SetName, card.CollectorNumber, card.ManaCost, card.Types, card.OracleText))
            return new([], [card.OracleText], []);
        return new([new TriggeredAbility(card.Id + Suffix, card.Name, TriggerType.OnEnterBattlefield, [], [],
            [new DrawCardsEffect(1), new DiscardEffect(1)], card.OracleText)], [], program.Keywords);
    }

    private static Program? Match(CardDefinition card) => Programs.TryGetValue(card.Name, out var program)
        && card.OracleText == card.RulesText && card.Keywords.SequenceEqual(program.Keywords) && card.ManaValue == program.Generic
        && card.Stats is { Power: var power, Toughness: var toughness, Extra.Count: 0 }
        && power == program.Power && toughness == program.Toughness
        && program.Matches(card.Name, card.Id, card.SetCode, card.CollectorNumber, card.PrintedManaCost, card.Types, card.OracleText)
        ? program : null;

    internal static string? Source(ICardAbility? ability)
    {
        if (ability is not TriggeredAbility { Trigger: TriggerType.OnEnterBattlefield, NeedsOnBattlefield: true,
                Step: "", Costs.Count: 0, Targets.Count: 0, Conditions.Count: 0 }
            || !Programs.TryGetValue(ability.Name, out var program)
            || ability.Effects is not [DrawCardsEffect { Value: StaticValue { Value: 1 }, Who: null }, DiscardEffect { Count: 1, Whom: null }])
            return null;
        var prefix = XmageCard.Slug(ability.Name) + "|";
        return program.Printings.Any(p => ability.Id == prefix + XmageCard.Slug(p.Set) + Suffix && ability.Text == program.Text(ability.Name, p))
            ? ability.Id[..^Suffix.Length] : null;
    }

    internal static bool Supports(CardDefinition card, TriggeredAbility ability) => Source(ability) == card.Id
        && Match(card) is not null && ability.Text == card.OracleText && ability.Name == card.Name;

    internal static bool Accept(MagicCardPool pool, CardDefinition card) => Match(card) is { } program
        && pool.GetManaCost(card) is { Value: var generic, Colors: var colors } && generic == program.Generic && colors.SequenceEqual(program.Colors)
        && pool.CostsEntryOf(card.Id) is [MagicManaCost legacy] && legacy.Cost.Colors.SequenceEqual(program.Colors)
        && legacy.Cost.Value == Math.Max(0, program.Generic - program.BlueCount)
        && pool.GetTargetSpecs(card).Count == 0 && pool.TargetsEntryOf(card.Id).Count == 0
        && MagicCardPool.StaticEffectsOf(card).Count == 0 && pool.SpellEntryOf(card.Id) is null
        && pool.GetAbilities(card) is [TriggeredAbility entry] && Supports(card, entry);
}
