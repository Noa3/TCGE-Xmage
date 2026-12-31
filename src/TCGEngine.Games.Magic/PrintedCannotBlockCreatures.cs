// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using System.Globalization;
using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>Verified normal-layout creature programs; a simple Adventure face is not a whole card.</summary>
internal static class PrintedCannotBlockCreatures
{
    internal sealed record Printing(string Set, string Number, string KeywordText);
    internal sealed record Recipe(string Cost, int Power, int Toughness, string? Keyword, IReadOnlyList<string> Types,
        Printing[]? Printings = null);

    private const string FearReminder = "Fear (This creature can't be blocked except by artifact creatures and/or black creatures.)";
    private const string HorsemanshipReminder = "Horsemanship (This creature can't be blocked except by creatures with horsemanship.)";

    // Complete normal-layout references and the two bounded Oracle type corrections are preserved in
    // docs/research/PRINTED_CANNOT_BLOCK_REFERENCES.json. Printing labels and raw catalogue rows stay unchanged.
    private static readonly IReadOnlyDictionary<string, Recipe> Verified = new Dictionary<string, Recipe>(StringComparer.Ordinal)
    {
        ["Aesthir Glider"] = Entry("{3}", 2, 1, true, "Artifact", "Creature", "Bird Construct"),
        ["Craven Giant"] = Entry("{2}{R}", 4, 1, false, "Creature", "Giant"),
        ["Craven Knight"] = Entry("{1}{B}", 2, 2, false, "Creature", "Human Knight"),
        ["Daggerclaw Imp"] = Entry("{2}{B}", 3, 1, true, "Creature", "Imp"),
        ["Goblin Glider"] = Entry("{1}{R}", 1, 1, true, "Creature", "Goblin"),
        ["Goblin Raider"] = Entry("{1}{R}", 2, 2, false, "Creature", "Goblin Warrior"),
        ["Hulking Cyclops"] = Entry("{3}{R}{R}", 5, 5, false, "Creature", "Cyclops"),
        ["Hulking Goblin"] = Entry("{1}{R}", 2, 2, false, "Creature", "Goblin"),
        ["Hulking Ogre"] = Entry("{2}{R}", 3, 3, false, "Creature", "Ogre"),
        ["Jungle Lion"] = Entry("{G}", 2, 1, false, "Creature", "Cat"),
        ["Kyren Glider"] = Entry("{1}{R}", 1, 1, true, "Creature", "Goblin"),
        ["Nightshade Stinger"] = Entry("{B}", 1, 1, true, "Creature", "Faerie Rogue"),
        ["Ogre Taskmaster"] = Entry("{3}{R}", 4, 3, false, "Creature", "Ogre"),
        ["Scavenging Scarab"] = Entry("{3}{B}", 3, 3, false, "Creature", "Insect"),
        ["Spineless Thug"] = Entry("{1}{B}", 2, 2, false, "Creature", "Phyrexian Zombie Mercenary"),
        ["Vampire Interloper"] = Entry("{1}{B}", 2, 1, true, "Creature", "Vampire Scout"),
        ["Yellow Scarves Troops"] = Entry("{1}{R}", 2, 2, false, "Creature", "Human Soldier"),
        ["Young Wei Recruits"] = Entry("{1}{B}", 2, 2, false, "Creature", "Human Soldier"),
        // Exact keyword combinations are documented in docs/research/KEYWORD_CANNOT_BLOCK.md.
        ["Iron-Barb Hellion"] = new("{5}{R}", 5, 4, MagicKeywords.Haste, ["Creature", "Hellion Beast"],
            [new("Fifth Dawn", "69", "Haste")]),
        ["Nezumi Cutthroat"] = new("{1}{B}", 2, 1, MagicKeywords.Fear, ["Creature", "Rat Warrior"],
            [new("Champions of Kamigawa", "128", FearReminder), new("Jumpstart: Historic Horizons", "367", "Fear")]),
        ["Yellow Scarves Cavalry"] = new("{1}{R}", 1, 1, MagicKeywords.Horsemanship, ["Creature", "Human Soldier"],
            [new("Portal Three Kingdoms", "125", HorsemanshipReminder)]),
        ["Yellow Scarves General"] = new("{3}{R}", 2, 2, MagicKeywords.Horsemanship, ["Creature", "Human Soldier"],
            [new("Portal Three Kingdoms", "126", HorsemanshipReminder)]),
    };

    private static Recipe Entry(string cost, int power, int toughness, bool flying, params string[] types) =>
        new(cost, power, toughness, flying ? MagicKeywords.Flying : null, Array.AsReadOnly(types));

    internal static bool Knows(string name) => Verified.ContainsKey(name);
    internal static bool KnowsCompanion(string name) => Verified.TryGetValue(name, out var recipe) && recipe.Printings is not null;

    private static bool WholeText(Recipe recipe, string text, string name, string id, string set, string number)
    {
        if (recipe.Printings is { } printings)
            return id == XmageCard.Slug(name) + "|" + XmageCard.Slug(set)
                && printings.Any(printing => printing.Set == set && printing.Number == number
                    && text == $"{printing.KeywordText}${name} can't block.");
        var fields = text.Trim().Split('$', StringSplitOptions.TrimEntries);
        return recipe.Keyword == MagicKeywords.Flying
            ? fields is [var keyword, var restriction] && keyword.Equals("Flying", StringComparison.OrdinalIgnoreCase)
                && PrintedRestrictions.IsCannotBlockLine(restriction, name)
            : fields is [var onlyRestriction] && PrintedRestrictions.IsCannotBlockLine(onlyRestriction, name);
    }

    internal static OracleInterpreter.Result ReadCompanion(XmageCard card) =>
        Verified.TryGetValue(card.Name, out var recipe) && recipe.Printings is not null && recipe.Keyword is { } keyword
        && card.ManaCost == recipe.Cost && card.Loyalty is null
        && card.Power == recipe.Power.ToString(CultureInfo.InvariantCulture)
        && card.Toughness == recipe.Toughness.ToString(CultureInfo.InvariantCulture)
        && card.Types.SequenceEqual(recipe.Types, StringComparer.Ordinal)
        && WholeText(recipe, card.OracleText, card.Name, card.Id, card.SetName, card.CollectorNumber)
        && card.Rules.SequenceEqual(XmageCardText.SplitAbilities(card.OracleText), StringComparer.Ordinal)
            ? new([], [], [keyword]) : new([], [card.OracleText], []);

    internal static Recipe? Read(CardDefinition definition) =>
        Verified.TryGetValue(definition.Name, out var recipe)
        && definition.PrintedManaCost == recipe.Cost && definition.Stats.Power == recipe.Power
        && definition.Stats.Toughness == recipe.Toughness && definition.Types.SequenceEqual(recipe.Types, StringComparer.Ordinal)
        && WholeText(recipe, definition.OracleText, definition.Name, definition.Id, definition.SetCode, definition.CollectorNumber)
            ? recipe : null;

    internal static IReadOnlyList<string> ReadTypes(XmageCard card, IReadOnlyList<string> fallback)
    {
        if (!Verified.TryGetValue(card.Name, out var recipe) || card.ManaCost != recipe.Cost
            || card.Power != recipe.Power.ToString(CultureInfo.InvariantCulture)
            || card.Toughness != recipe.Toughness.ToString(CultureInfo.InvariantCulture)
            || !WholeText(recipe, card.OracleText, card.Name, card.Id, card.SetName, card.CollectorNumber)
            || !card.Rules.SequenceEqual(XmageCardText.SplitAbilities(card.OracleText), StringComparer.Ordinal)) return fallback;
        if (card.Name == "Aesthir Glider" && card.Types.SequenceEqual(new[] { "Artifact", "Creature", "Bird" }, StringComparer.Ordinal)
            || card.Name == "Spineless Thug" && card.Types.SequenceEqual(new[] { "Creature", "Zombie Mercenary" }, StringComparer.Ordinal))
            return recipe.Types;
        return fallback;
    }

    internal static ICardAbility? ReadSpell(CardDefinition definition, MagicMana.ManaCost? cost)
    {
        if (Read(definition) is null || definition.Costs is not [MagicManaCost printed]) return null;
        return new ActivatedAbility(definition.Id + ":spell", "Cast " + definition.Name,
            new ICost[] { new MagicManaCost(cost ?? new MagicMana.ManaCost(definition.ManaValue, printed.Cost.Colors)) }, Array.Empty<ITargetSpec>(),
            new IEffect[] { new CannotBlockEffect() }, definition.OracleText);
    }
}
