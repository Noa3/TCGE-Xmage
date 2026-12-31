// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>One printed destruction instruction with a live creature restriction.</summary>
internal static class FilteredCreatureSweepRecipe
{
    private sealed record Program(string Text, string PrintedMana, MagicMana.ManaCost Price,
        CreatureSweepRestriction Restriction, IReadOnlyList<(string Set, string Number)> Printings);

    private static readonly Dictionary<string, Program> Programs = new(StringComparer.Ordinal)
    {
        ["Cleanse"] = Create("black creatures", "{2}{W}{W}", 2, MagicColors.White, 2, CreatureSweepRestriction.Black,
            ("Legends", "174"), ("Masters Edition III", "5")),
        ["Extinguish All Hope"] = Create("nonenchantment creatures", "{4}{B}{B}", 4, MagicColors.Black, 2, CreatureSweepRestriction.Nonenchantment,
            ("Journey into Nyx", "68"), ("Commander Masters", "157")),
        ["Mass Calcify"] = Create("nonwhite creatures", "{5}{W}{W}", 5, MagicColors.White, 2, CreatureSweepRestriction.Nonwhite,
            ("Magic 2015", "18"), ("Shadowmoor", "12")),
        ["Nature's Ruin"] = Create("green creatures", "{2}{B}", 2, MagicColors.Black, 1, CreatureSweepRestriction.Green,
            ("Portal", "26"), ("Vintage Masters", "129")),
        ["Their Name Is Death"] = Create("nonartifact creatures", "{3}{B}{B}{B}", 3, MagicColors.Black, 3, CreatureSweepRestriction.Nonartifact,
            ("Warhammer 40,000 Commander", "62")),
        ["Virtue's Ruin"] = Create("white creatures", "{2}{B}", 2, MagicColors.Black, 1, CreatureSweepRestriction.White,
            ("From the Vault: Annihilation", "14"), ("Portal", "39")),
        ["Whirlwind"] = Create("creatures with flying", "{2}{G}{G}", 2, MagicColors.Green, 2, CreatureSweepRestriction.Flying,
            ("Commander 2014", "224"), ("Starter 1999", "150"), ("Urza's Saga", "283"), ("Commander Anthology", "167")),
    };

    private static Program Create(string description, string printedMana, int generic, MagicColors color, int symbols,
        CreatureSweepRestriction restriction, params (string Set, string Number)[] printings) => new(
            $"Destroy all {description}.", printedMana,
            new MagicMana.ManaCost(generic, Array.AsReadOnly(Enumerable.Repeat(color, symbols).ToArray())),
            restriction, Array.AsReadOnly(printings));

    internal static bool Knows(string name) => Programs.ContainsKey(name);

    private static Program? Match(CardDefinition definition) => Programs.TryGetValue(definition.Name, out var program)
        && definition.Types is [MagicCardTypes.Sorcery] && definition.Keywords.Count == 0
        && definition.PrintedManaCost == program.PrintedMana && definition.ManaValue == program.Price.Value
        && definition.ManaColors.Count == program.Price.Colors.Count
        && definition.ManaColors.All(color => color == program.Price.Colors[0].ToString() || color == program.Price.Colors[0].Letter().ToString())
        && definition.Stats is { Power: 0, Toughness: 0, Extra.Count: 0 }
        && definition.OracleText == program.Text && definition.RulesText == program.Text
        && program.Printings.Contains((definition.SetCode, definition.CollectorNumber))
        && definition.Id == XmageCard.Slug(definition.Name) + "|" + XmageCard.Slug(definition.SetCode)
        ? program : null;

    internal static ICardAbility? ReadSpell(CardDefinition definition) => Match(definition) is { } program
        ? new ActivatedAbility(definition.Id + ":spell", "Cast " + definition.Name,
            [new MagicManaCost(program.Price)], [],
            [new SweepCreaturesEffect(BoardSweepMode.Destroy) { Restriction = program.Restriction }], program.Text)
        : null;

    internal static bool Accept(MagicCardPool pool, CardDefinition definition) => Match(definition) is { } program
        && pool.SpellEntryOf(definition.Id) is ActivatedAbility { IsManaAbility: false, Activation.Count: 0 } spell
        && spell.Id == definition.Id + ":spell" && spell.Text == program.Text
        && spell.Targets.Count == 0 && pool.GetTargetSpecs(definition).Count == 0
        && spell.Costs is [MagicManaCost cost] && MatchesPrice(cost.Cost, program.Price)
        && MatchesPrice(pool.GetManaCost(definition), program.Price)
        && pool.GetAbilities(definition).Count == 0 && MagicCardPool.StaticEffectsOf(definition).Count == 0
        && spell.Effects is [SweepCreaturesEffect { Mode: BoardSweepMode.Destroy, ManaValueAtMost: null,
            ToughnessAtLeast: null, NoRegeneration: false } sweep] && sweep.Restriction == program.Restriction;

    private static bool MatchesPrice(MagicMana.ManaCost actual, MagicMana.ManaCost expected) =>
        actual.Value == expected.Value && actual.Colors.SequenceEqual(expected.Colors);
}
