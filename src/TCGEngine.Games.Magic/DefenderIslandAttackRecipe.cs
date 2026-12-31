// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using System.Globalization;
using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>Verified creatures whose sole printed ability restricts whom they can attack.</summary>
internal static class DefenderIslandAttackRecipe
{
    private const string Restriction = " can't attack unless defending player controls an Island.";

    private sealed record Program(string Cost, int Generic, int Blue, int Power, int Toughness, string TypeLine,
        params (string Set, string Number)[] Printings)
    {
        internal IReadOnlyList<string> Types { get; } = XmageCardText.SplitTypes(TypeLine);
        internal MagicColors[] Colors { get; } = Enumerable.Repeat(MagicColors.Blue, Blue).ToArray();
    }

    private static readonly IReadOnlyDictionary<string, Program> Programs = new Dictionary<string, Program>(StringComparer.Ordinal)
    {
        ["Armored Galleon"] = new("{4}{U}", 4, 1, 5, 4, "Creature - Human Pirate", ("Portal Second Age", "33")),
        // XMage identifies this Portal row as 52; the physical printing is POR 51.
        ["Deep-Sea Serpent"] = new("{4}{U}{U}", 4, 2, 5, 5, "Creature - Serpent", ("Portal", "52")),
        ["Hammerhead Shark"] = new("{1}{U}", 1, 1, 2, 3, "Creature - Shark", ("Stronghold", "32"), ("Tempest Remastered", "52")),
        ["Red Cliffs Armada"] = new("{4}{U}", 4, 1, 5, 4, "Creature - Human Soldier", ("Masters Edition II", "62"), ("Portal Three Kingdoms", "51")),
        ["Sea Monster"] = new("{4}{U}{U}", 4, 2, 6, 6, "Creature - Serpent", ("Tempest", "85"), ("Classic Sixth Edition", "96"),
            ("Seventh Edition", "97"), ("Eighth Edition", "99"), ("Ninth Edition", "96"), ("Tenth Edition", "106"), ("Tempest Remastered", "65")),
        ["Steam Frigate"] = new("{2}{U}", 2, 1, 3, 3, "Creature - Human Pirate", ("Portal Second Age", "47")),
        ["Wu Warship"] = new("{2}{U}", 2, 1, 3, 3, "Creature - Human Soldier", ("Portal Three Kingdoms", "64"), ("Masters Edition III", "56")),
        ["Zhou Yu, Chief Commander"] = new("{5}{U}{U}", 5, 2, 8, 8, "Legendary Creature - Human Soldier", ("Portal Three Kingdoms", "65")),
    };

    internal static bool Knows(string name) => Programs.ContainsKey(name);

    private static Program? Match(string name, string id, string set, string collectorNumber, string? price, string text) =>
        Programs.TryGetValue(name, out var program) && program.Cost == price
        && program.Printings.Contains((set, collectorNumber)) && id == XmageCard.Slug(name) + "|" + XmageCard.Slug(set)
        && (text == name + Restriction || text == "This creature" + Restriction
            || name == "Zhou Yu, Chief Commander" && text == "Zhou Yu" + Restriction) ? program : null;

    private static Program? Match(XmageCard card) =>
        Match(card.Name, card.Id, card.SetName, card.CollectorNumber, card.ManaCost, card.OracleText) is { } program
        && card.Power == program.Power.ToString(CultureInfo.InvariantCulture) && card.Toughness == program.Toughness.ToString(CultureInfo.InvariantCulture)
        && card.Loyalty is null && (card.Types.SequenceEqual(program.Types)
            || card.Name == "Hammerhead Shark" && card.Types.SequenceEqual(new[] { MagicCardTypes.Creature, "Fish" })) ? program : null;

    private static Program? Match(CardDefinition card) =>
        Match(card.Name, card.Id, card.SetCode, card.CollectorNumber, card.PrintedManaCost, card.OracleText) is { } program
        && card.RulesText == card.OracleText && card.Stats.Power == program.Power && card.Stats.Toughness == program.Toughness
        && card.Stats.Extra.Count == 0 && card.Types.SequenceEqual(program.Types) && card.Keywords.Count == 0 ? program : null;

    internal static OracleInterpreter.Result Read(XmageCard card) => Match(card) is null ? new([], [card.OracleText], []) : new([], [], []);

    internal static IReadOnlyList<string> ReadTypes(XmageCard card, IReadOnlyList<string> fallback) =>
        card.Name == "Hammerhead Shark" && Match(card) is { } shark ? shark.Types : fallback;

    internal static ICardAbility? ReadSpell(CardDefinition card, MagicMana.ManaCost? price) => Match(card) is { } program
        ? new ActivatedAbility(card.Id + ":spell", "Cast " + card.Name,
            [new MagicManaCost(price ?? new MagicMana.ManaCost(program.Generic, program.Colors))], [], [], card.OracleText) : null;

    internal static bool NeedsIsland(CardDefinition card) => Match(card) is not null;

    internal static bool TryGetPrice(CardDefinition card, out int generic, out IReadOnlyList<MagicColors> colors)
    {
        var program = Match(card);
        generic = program?.Generic ?? 0;
        colors = program?.Colors ?? [];
        return program is not null;
    }
}

internal static partial class ImportedTextCoverage
{
    private static bool AcceptDefenderIslandAttack(MagicCardPool pool, CardDefinition card) =>
        DefenderIslandAttackRecipe.TryGetPrice(card, out var generic, out var colors)
        && card.ManaValue == generic && card.Abilities.Count == 0 && pool.GetAbilities(card).Count == 0
        && pool.GetTargetSpecs(card).Count == 0 && MagicCardPool.StaticEffectsOf(card).Count == 0
        && pool.SpellEntryOf(card.Id) is ActivatedAbility { IsManaAbility: false, CanActivateOnSelf: true, Activation.Count: 0,
            Targets.Count: 0, Effects.Count: 0 } spell
        && spell.Id == card.Id + ":spell" && spell.Text == card.OracleText && PriceMatches(pool, card, spell, generic, colors);
}
