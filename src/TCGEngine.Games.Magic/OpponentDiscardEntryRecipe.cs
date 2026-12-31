// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>Complete creature-entry programs that make one chosen opponent discard one card.</summary>
internal static class OpponentDiscardEntryRecipe
{
    private const string Suffix = ":entry-opponent-discard";
    private const string Rats = "Ravenous Rats", Official = "Corrupt Court Official", Skullhunter = "Mardu Skullhunter", Tormentor = "Deadeye Tormentor";
    private const string Payoff = "target opponent discards a card.";
    private static readonly PlayerTargetSpec Opponent = new(opponentsOnly: true);

    private sealed record Program(string Name, string Subtype, int Generic, int Power, int Toughness, bool Raid, string Prefix,
        (string Set, string Number)[] Printings, string? EntryReplacement = null)
    {
        internal string Cost => FormattableString.Invariant($"{{{Generic}}}{{B}}");
        internal string Sentence => Prefix + Payoff;
        internal string Text => EntryReplacement is null ? Sentence : EntryReplacement + "$" + Sentence;
        internal string Id(string set) => XmageCard.Slug(Name) + "|" + XmageCard.Slug(set);
        internal bool Matches(string id, string set, string number, string? cost, IReadOnlyList<string> types, string text) =>
            Printings.Contains((set, number)) && Id(set) == id && Cost == cost
            && types.SequenceEqual([MagicCardTypes.Creature, Subtype]) && Text == text;
    }

    private static string NamedEntry(string name) => $"When {name} enters the battlefield, ";
    private static readonly Program[] Programs =
    [
        new(Rats, "Rat", 1, 1, 1, false, NamedEntry(Rats),
            [("Duel Decks Anthology: Garruk vs. Liliana", "37"), ("Duel Decks: Garruk vs. Liliana", "37"),
             ("Duel Decks: Izzet vs. Golgari", "49"), ("Eighth Edition", "158"), ("Invasion", "120"),
             ("Magic 2013", "106"), ("Ninth Edition", "157"), ("Portal Second Age", "27"),
             ("Starter 1999", "86"), ("Tenth Edition", "171"), ("Urza's Destiny", "68")]),
        new(Official, "Human Advisor", 1, 1, 1, false, NamedEntry(Official),
            [("Portal Three Kingdoms", "71"), ("Streets of New Capenna", "70")]),
        new(Official, "Human Advisor", 1, 1, 1, false, "When this creature enters, ", [("Avatar: The Last Airbender", "92")]),
        new(Skullhunter, "Human Warrior", 1, 2, 1, true,
            "Raid - " + NamedEntry(Skullhunter) + "if you attacked with a creature this turn, ",
            [("Khans of Tarkir", "78")], Skullhunter + " enters the battlefield tapped."),
        new(Tormentor, "Human Pirate", 2, 2, 2, true,
            "Raid &mdash; " + NamedEntry(Tormentor) + "if you attacked with a creature this turn, ", [("Ixalan", "98")]),
    ];
    private static readonly IReadOnlyDictionary<string, Program> Sources = Programs.SelectMany(program =>
        program.Printings.Select(printing => (Id: program.Id(printing.Set), program))).ToDictionary(pair => pair.Id, pair => pair.program, StringComparer.Ordinal);

    internal static bool Knows(string name) => name is Rats or Official or Skullhunter or Tormentor;
    private static Program? Match(CardDefinition card) => Sources.TryGetValue(card.Id, out var program) && card.Name == program.Name
        && card.OracleText == card.RulesText && card.Keywords.Count == 0 && card.Stats.Extra.Count == 0
        && card.Stats.Power == program.Power && card.Stats.Toughness == program.Toughness && card.ManaValue == program.Generic
        && program.Matches(card.Id, card.SetCode, card.CollectorNumber, card.PrintedManaCost, card.Types, card.OracleText) ? program : null;

    internal static OracleInterpreter.Result Read(XmageCard card)
    {
        if (!Sources.TryGetValue(card.Id, out var program) || card.Name != program.Name || card.Loyalty is not null
            || !program.Matches(card.Id, card.SetName, card.CollectorNumber, card.ManaCost, card.Types, card.OracleText)
            || card.Power != program.Power.ToString(System.Globalization.CultureInfo.InvariantCulture)
            || card.Toughness != program.Toughness.ToString(System.Globalization.CultureInfo.InvariantCulture))
            return new([], [card.OracleText], []);
        return new([new TriggeredAbility(card.Id + Suffix, card.Name + " — discard", TriggerType.OnEnterBattlefield,
            [], [Opponent], [new DiscardEffect(1, "target player")], program.Sentence)], [], []);
    }

    internal static string? Source(ICardAbility? ability) => ability is TriggeredAbility
        { Trigger: TriggerType.OnEnterBattlefield, NeedsOnBattlefield: true, Step: "", Costs.Count: 0, Conditions.Count: 0,
            Targets: [var target], Effects: [DiscardEffect { Count: 1, Whom: "target player" }] }
        && target is PlayerTargetSpec { OpponentsOnly: true } && ability.Id.EndsWith(Suffix, StringComparison.Ordinal)
        && Sources.TryGetValue(ability.Id[..^Suffix.Length], out var program) && ability.Text == program.Sentence
        ? ability.Id[..^Suffix.Length] : null;
    internal static bool RequiresRaid(ICardAbility ability) => Source(ability) is { } id && Sources[id].Raid;
    internal static bool Supports(CardDefinition definition, TriggeredAbility ability) => Source(ability) == definition.Id && Match(definition) is not null;
    internal static bool Accept(MagicCardPool pool, CardDefinition definition) => Match(definition) is { } program
        && pool.GetAbilities(definition) is [TriggeredAbility trigger] && Supports(definition, trigger)
        && pool.GetManaCost(definition) is { } mana && mana.Value == program.Generic && mana.Colors is [MagicColors.Black]
        && pool.GetTargetSpecs(definition).Count == 0 && pool.TargetsEntryOf(definition.Id).Count == 0
        && MagicCardPool.StaticEffectsOf(definition).Count == 0 && pool.SpellEntryOf(definition.Id) is null;
}
