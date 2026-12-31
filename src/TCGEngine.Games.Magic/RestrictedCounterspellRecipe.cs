// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>Whole instant programs that counter a spell with one of the observed target restrictions.</summary>
internal static class RestrictedCounterspellRecipe
{
    private enum Restriction { CreatureOrAura, SpiritOrArcane, RedOrGreen, Multicolored, Nonblue, Blue, CreatureOrSorcery, Colorless }

    private sealed record Program(string Text, string PrintedMana, MagicMana.ManaCost Cost, StackTargetSpec Target,
        IReadOnlyList<(string Set, string Number)> Printings);

    private static readonly string[] Colors = ["white", "blue", "black", "red", "green"];

    private static readonly Dictionary<string, Program> Programs = new(StringComparer.Ordinal)
    {
        ["Nullify"] = Create("creature or Aura", "{U}{U}", 0, 2, Restriction.CreatureOrAura, ("Born of the Gods", "45")),
        ["Hisoka's Defiance"] = Create("Spirit or Arcane", "{1}{U}", 1, 1, Restriction.SpiritOrArcane, ("Champions of Kamigawa", "67")),
        ["Flashfreeze"] = Create("red or green", "{1}{U}", 1, 1, Restriction.RedOrGreen, ("Coldsnap", "33"),
            ("Magic 2010", "53"), ("Magic 2011", "53"), ("Magic 2012", "52"), ("Modern Masters 2015", "45"),
            ("Tenth Edition", "84"), ("Foundations", "590")),
        ["Neutralizing Blast"] = Create("multicolored", "{1}{U}", 1, 1, Restriction.Multicolored, ("Fate Reforged", "44")),
        ["Frazzle"] = Create("nonblue", "{3}{U}", 3, 1, Restriction.Nonblue, ("Guildpact", "25")),
        ["Gainsay"] = Create("blue", "{1}{U}", 1, 1, Restriction.Blue, ("Planeshift", "26"), ("Theros", "49")),
        ["Mystic Denial"] = Create("creature or sorcery", "{1}{U}{U}", 1, 2, Restriction.CreatureOrSorcery,
            ("Portal", "62"), ("Portal Second Age", "41"), ("Portal Three Kingdoms", "49")),
        ["Ceremonious Rejection"] = Create("colorless", "{U}", 0, 1, Restriction.Colorless, ("Kaladesh", "40")),
    };

    private static Program Create(string qualifier, string printedMana, int generic, int blue, Restriction restriction,
        params (string Set, string Number)[] printings) => new($"Counter target {qualifier} spell.", printedMana,
            new MagicMana.ManaCost(generic, Array.AsReadOnly(Enumerable.Repeat(MagicColors.Blue, blue).ToArray())),
            new StackTargetSpec($"target {qualifier} spell", (state, entry) => MatchesTarget(state, entry, restriction)),
            Array.AsReadOnly(printings));

    internal static bool Knows(string name) => Programs.ContainsKey(name);

    private static bool MatchesTarget(MatchState state, StackEntry entry, Restriction restriction)
    {
        if (MagicRules.StackSpellTypes(state, entry) is not { } types)
            return false;

        bool Type(string type) => types.Contains(type, StringComparer.OrdinalIgnoreCase);
        bool Color(string color) => MagicRules.StackSpellHasColor(state, entry, color);
        return restriction switch
        {
            Restriction.CreatureOrAura => Type(MagicCardTypes.Creature) || Type("Aura"),
            Restriction.SpiritOrArcane => Type("Spirit") || Type("Arcane"),
            Restriction.RedOrGreen => Color("red") || Color("green"),
            Restriction.Multicolored => Colors.Where(Color).Skip(1).Any(),
            Restriction.Nonblue => !Color("blue"),
            Restriction.Blue => Color("blue"),
            Restriction.CreatureOrSorcery => Type(MagicCardTypes.Creature) || Type(MagicCardTypes.Sorcery),
            Restriction.Colorless => !Colors.Any(Color),
            _ => false,
        };
    }

    private static Program? Match(CardDefinition definition) => Programs.TryGetValue(definition.Name, out var program)
        && definition.Types is [MagicCardTypes.Instant] && definition.Keywords.Count == 0
        && definition.PrintedManaCost == program.PrintedMana && definition.ManaValue == program.Cost.Value
        && definition.ManaColors.Count == program.Cost.Colors.Count
        && definition.ManaColors.All(color => color is "Blue" or "U")
        && definition.Stats is { Power: 0, Toughness: 0, Extra.Count: 0 }
        && definition.OracleText == program.Text && definition.RulesText == program.Text
        && program.Printings.Contains((definition.SetCode, definition.CollectorNumber))
        && definition.Id == XmageCard.Slug(definition.Name) + "|" + XmageCard.Slug(definition.SetCode)
        ? program : null;

    internal static ICardAbility? ReadSpell(CardDefinition definition) => Match(definition) is { } program
        ? new ActivatedAbility(definition.Id + ":spell", "Cast " + definition.Name,
            [new MagicManaCost(program.Cost)], [program.Target], [new CounterTargetSpellEffect()], program.Text)
        : null;

    internal static bool Accept(MagicCardPool pool, CardDefinition definition) => Match(definition) is { } program
        && pool.SpellEntryOf(definition.Id) is ActivatedAbility { IsManaAbility: false, Activation.Count: 0 } spell
        && spell.Id == definition.Id + ":spell" && spell.Text == program.Text
        && spell.Targets is [var target] && ReferenceEquals(target, program.Target)
        && pool.GetTargetSpecs(definition) is [var registered] && ReferenceEquals(registered, target)
        && spell.Costs is [MagicManaCost cost] && MatchesPrice(cost.Cost, program.Cost)
        && MatchesPrice(pool.GetManaCost(definition), program.Cost)
        && pool.GetAbilities(definition).Count == 0 && MagicCardPool.StaticEffectsOf(definition).Count == 0
        && spell.Effects is [CounterTargetSpellEffect { Slot: 0 }];

    private static bool MatchesPrice(MagicMana.ManaCost actual, MagicMana.ManaCost expected) =>
        actual.Value == expected.Value && actual.Colors.SequenceEqual(expected.Colors);
}
