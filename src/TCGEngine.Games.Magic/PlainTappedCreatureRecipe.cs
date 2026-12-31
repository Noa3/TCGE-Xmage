// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using System.Globalization;
using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>Whole normal-layout creatures with only an unconditional tapped entry replacement.</summary>
internal static class PlainTappedCreatureRecipe
{
    private const string AnonymousEntry = "This creature enters tapped.";
    private const string Wolf = "Wolf Cove Villager";
    private const string AvatarEternal = "Avatar: The Last Airbender Eternal";

    private sealed record Printing(string Set, string Number, bool ShortEntry = false);
    private sealed record Program(string Subtypes, int Power, int Toughness, int Generic, MagicColors Color,
        Printing[] Printings, bool Artifact = false)
    {
        internal string Cost => (Generic == 0 ? "" : "{" + Generic.ToString(CultureInfo.InvariantCulture) + "}")
            + (Color switch
            {
                MagicColors.Black => "{B}", MagicColors.Green => "{G}", MagicColors.White => "{W}",
                MagicColors.Colorless => "", _ => throw new InvalidOperationException("Unknown tapped creature price."),
            });

        internal bool Matches(string name, string set, string number, string? cost, IReadOnlyList<string> types, string text) =>
            cost == Cost && (Artifact ? types is [MagicCardTypes.Artifact, MagicCardTypes.Creature, var subtype] && subtype == Subtypes
                : types is [MagicCardTypes.Creature, var creatureSubtype] && creatureSubtype == Subtypes)
            && Printings.Any(printing => printing.Set == set && printing.Number == number && text == (name == Wolf ? AnonymousEntry
                : name + (printing.ShortEntry ? " enters tapped." : " enters the battlefield tapped.")));
    }

    private static readonly IReadOnlyDictionary<string, Program> Programs = new Dictionary<string, Program>(StringComparer.Ordinal)
    {
        ["Crooked Custodian"] = new("Ogre Rogue", 3, 2, 1, MagicColors.Black,
            [new("Streets of New Capenna", "71"), new("Foundations Jumpstart", "416", ShortEntry: true)]),
        ["Diregraf Ghoul"] = new("Zombie", 2, 2, 0, MagicColors.Black,
            [new("Innistrad", "97"), new("Duel Decks: Blessed vs. Cursed", "54"), new("Game Day", "12"),
                new("Core Set 2019", "92"), new("Foundations", "171", ShortEntry: true)]),
        ["Forgotten Sentinel"] = new("Golem", 4, 3, 4, MagicColors.Colorless, [new("Core Set 2021", "231")], Artifact: true),
        ["Rotting Legion"] = new("Zombie", 4, 5, 4, MagicColors.Black, [new("Magic 2011", "115")]),
        ["Rusted Sentinel"] = new("Golem", 3, 4, 4, MagicColors.Colorless, [new("Magic 2012", "215")], Artifact: true),
        ["Scarwood Treefolk"] = new("Treefolk", 3, 5, 3, MagicColors.Green, [new("Time Spiral", "214")]),
        ["Shambling Ghoul"] = new("Zombie", 2, 3, 1, MagicColors.Black,
            [new("Magic Origins", "119"), new("Battlebond", "159"), new("Jumpstart 2022", "465")]),
        ["Unhallowed Phalanx"] = new("Zombie Soldier", 1, 13, 4, MagicColors.Black, [new("Innistrad: Crimson Vow", "135")]),
        [Wolf] = new("Human Peasant", 2, 2, 0, MagicColors.White, [new(AvatarEternal, "221"), new(AvatarEternal, "276")]),
    };

    internal static bool Knows(string name) => Programs.ContainsKey(name);

    private static Program? Match(CardDefinition definition) => Programs.TryGetValue(definition.Name, out var program)
        && definition.OracleText == definition.RulesText && definition.Keywords.Count == 0
        && definition.Stats is { Power: var power, Toughness: var toughness, Extra.Count: 0 }
        && power == program.Power && toughness == program.Toughness
        && program.Matches(definition.Name, definition.SetCode, definition.CollectorNumber, definition.PrintedManaCost,
            definition.Types, definition.OracleText) ? program : null;

    internal static OracleInterpreter.Result Read(XmageCard card) => Programs.TryGetValue(card.Name, out var program)
        && card.Loyalty is null && card.Power == program.Power.ToString(CultureInfo.InvariantCulture)
        && card.Toughness == program.Toughness.ToString(CultureInfo.InvariantCulture)
        && program.Matches(card.Name, card.SetName, card.CollectorNumber, card.ManaCost, card.Types, card.OracleText)
            ? new([], [], []) : new([], [card.OracleText], []);

    // The legacy named clauses already use the shared pre-entry hook. Accept the subject-free
    // wording there only for the verified whole card, not for unrelated compound programs.
    internal static bool HasAnonymousEntry(CardDefinition definition) =>
        definition.Name == Wolf && definition.OracleText == AnonymousEntry && Match(definition) is not null;

    internal static bool Accept(MagicCardPool pool, CardDefinition definition) => Match(definition) is { } program
        && pool.GetManaCost(definition) is { Value: var generic, Colors: var colors } && generic == program.Generic
        && (program.Color == MagicColors.Colorless ? colors.Count == 0 : colors is [var color] && color == program.Color)
        && pool.GetTargetSpecs(definition).Count == 0 && pool.TargetsEntryOf(definition.Id).Count == 0
        && pool.GetAbilities(definition).Count == 0 && MagicCardPool.StaticEffectsOf(definition).Count == 0
        && pool.SpellEntryOf(definition.Id) is null && LandEntryRules.EntersTapped(definition);
}
