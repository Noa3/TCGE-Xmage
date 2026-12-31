// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;
using static TCGEngine.Games.Magic.PermanentSweepRestriction;

namespace TCGEngine.Games.Magic;

/// <summary>Exact whole-card admission for filtered single-instruction destruction spells.</summary>
internal static class FilteredPermanentSweepRecipe
{
    private sealed record Program(string Text, string PrintedMana, MagicMana.ManaCost Price,
        string[] Types, FilteredPermanentSweepEffect Effect, (string Set, string Number)[] Printings);

    private static readonly Dictionary<string, Program> Programs = new(StringComparer.Ordinal)
    {
        ["Anarchy"] = Create(White, "{2}{R}{R}", 2, "RR", [MagicCardTypes.Sorcery],
            ("Ice Age", "170"), ("Masters Edition II", "116")),
        ["Cleanfall"] = Create(Enchantment, "{2}{W}", 2, "W", [MagicCardTypes.Sorcery, "Arcane"],
            ("Champions of Kamigawa", "6")),
        ["Damning Verdict"] = Create(CreaturesWithoutCounters, "{3}{W}{W}", 3, "WW", [MagicCardTypes.Sorcery],
            ("New Capenna Commander", "15"), ("Final Fantasy Commander", "239")),
        ["Devastation"] = Create(CreatureOrLand, "{5}{R}{R}", 5, "RR", [MagicCardTypes.Sorcery],
            ("Masters Edition IV", "112"), ("Portal", "128"), ("Starter 1999", "94")),
        ["End Hostilities"] = Create(CreaturesAndTheirAttachments, "{3}{W}{W}", 3, "WW", [MagicCardTypes.Sorcery],
            ("Khans of Tarkir", "8")),
        ["Guan Yu's 1,000-Li March"] = Create(TappedCreatures, "{4}{W}{W}", 4, "WW", [MagicCardTypes.Sorcery],
            ("Masters Edition III", "13"), ("Portal Three Kingdoms", "7")),
        ["In Garruk's Wake"] = Create(UncontrolledCreatureOrPlaneswalker, "{7}{B}{B}", 7, "BB", [MagicCardTypes.Sorcery],
            ("Launch Party", "28"), ("Magic 2015", "100"), ("Commander 2016", "113"), ("Commander 2019", "121"),
            ("Zendikar Rising Commander", "45"), ("Commander Legends: Battle for Baldur's Gate", "759")),
        ["Planar Cleansing"] = Create(Nonland, "{3}{W}{W}{W}", 3, "WWW", [MagicCardTypes.Sorcery],
            ("Magic 2010", "24"), ("Magic 2013", "26"), ("Magic 2014", "29"), ("Core Set 2020", "33")),
        ["Ruinous Ultimatum"] = Create(OpponentsNonland, "{R}{R}{W}{W}{W}{B}{B}", 0, "RRWWWBB", [MagicCardTypes.Sorcery],
            ("Ikoria: Lair of Behemoths", "204"), ("Ikoria: Lair of Behemoths", "343"), ("Fallout", "220"), ("Final Fantasy Commander", "329")),
        ["Ruination"] = Create(NonbasicLand, "{3}{R}", 3, "R", [MagicCardTypes.Sorcery],
            ("Commander 2011", "134"), ("Stronghold", "95")),
        ["Serene Heart"] = Create(Aura, "{1}{G}", 1, "G", [MagicCardTypes.Instant], ("Mirage", "140")),
        ["Slash the Ranks"] = Create(NonCommanderCreaturesOrPlaneswalkers, "{3}{W}{W}", 3, "WW", [MagicCardTypes.Sorcery],
            ("Commander Legends", "47"), ("Commander Legends", "625")),
        ["Soulscour"] = Create(Nonartifact, "{7}{W}{W}{W}", 7, "WWW", [MagicCardTypes.Sorcery], ("Darksteel", "14")),
        ["Tranquil Domain"] = Create(NonAuraEnchantment, "{1}{G}", 1, "G", [MagicCardTypes.Instant], ("Mirage", "143")),
    };

    private static Program Create(PermanentSweepRestriction restriction, string printedMana, int generic,
        string colors, string[] types, params (string Set, string Number)[] printings)
    {
        var effect = new FilteredPermanentSweepEffect(restriction);
        var text = effect.Describe();
        return new Program(char.ToUpperInvariant(text[0]) + text[1..] + ".", printedMana,
            new MagicMana.ManaCost(generic, Array.AsReadOnly(colors.Select(color => color switch
            {
                'W' => MagicColors.White, 'B' => MagicColors.Black, 'R' => MagicColors.Red, 'G' => MagicColors.Green,
                _ => throw new InvalidOperationException("Unknown permanent sweep cost color."),
            }).ToArray())), types, effect, printings);
    }

    internal static bool Knows(string name) => Programs.ContainsKey(name);

    private static Program? Match(CardDefinition definition) => Programs.TryGetValue(definition.Name, out var program)
        && definition.Types.SequenceEqual(program.Types) && definition.Keywords.Count == 0
        && definition.PrintedManaCost == program.PrintedMana && definition.ManaValue == program.Price.Value
        && definition.ManaColors.Count == program.Price.Colors.Count
        && definition.ManaColors.Zip(program.Price.Colors).All(pair =>
            pair.First == pair.Second.ToString() || pair.First == pair.Second.Letter().ToString())
        && definition.Stats is { Power: 0, Toughness: 0, Extra.Count: 0 }
        && definition.OracleText == program.Text && definition.RulesText == program.Text
        && program.Printings.Contains((definition.SetCode, definition.CollectorNumber))
        && definition.Id == PrintingId(definition)
        ? program : null;

    private static string PrintingId(CardDefinition definition) =>
        XmageCard.Slug(definition.Name) + "|" + XmageCard.Slug(definition.SetCode)
        + (definition is { Name: "Ruinous Ultimatum", SetCode: "Ikoria: Lair of Behemoths", CollectorNumber: "343" }
            or { Name: "Slash the Ranks", SetCode: "Commander Legends", CollectorNumber: "625" }
            ? "#1" : "");

    internal static ICardAbility? ReadSpell(CardDefinition definition) => Match(definition) is { } program
        ? new ActivatedAbility(definition.Id + ":spell", "Cast " + definition.Name,
            [new MagicManaCost(program.Price)], [], [program.Effect], program.Text)
        : null;

    internal static bool Accept(MagicCardPool pool, CardDefinition definition) => Match(definition) is { } program
        && pool.SpellEntryOf(definition.Id) is ActivatedAbility { IsManaAbility: false, Activation.Count: 0 } spell
        && spell.Id == definition.Id + ":spell" && spell.Text == program.Text
        && spell.Targets.Count == 0 && pool.GetTargetSpecs(definition).Count == 0
        && spell.Costs is [MagicManaCost cost] && MatchesPrice(cost.Cost, program.Price)
        && MatchesPrice(pool.GetManaCost(definition), program.Price)
        && pool.GetAbilities(definition).Count == 0 && MagicCardPool.StaticEffectsOf(definition).Count == 0
        && spell.Effects is [FilteredPermanentSweepEffect sweep] && sweep.Id == program.Effect.Id;

    private static bool MatchesPrice(MagicMana.ManaCost actual, MagicMana.ManaCost expected) =>
        actual.Value == expected.Value && actual.Colors.SequenceEqual(expected.Colors);
}
