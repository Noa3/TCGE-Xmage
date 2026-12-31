// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>Single-target, no-regeneration removal with a verified complete program and printing.</summary>
internal static class NoRegenerationDestructionRecipe
{
    private sealed record Program(string Type, string PrintedCost, MagicMana.ManaCost Mana, string Text,
        TargetSpec Target, IReadOnlyList<(string Set, string Number)> Printings, bool DrawsCard = false);

    private static readonly Dictionary<string, Program> Programs = new(StringComparer.Ordinal)
    {
        ["Dark Banishing"] = Build(MagicCardTypes.Instant, "{2}{B}", new(2, [MagicColors.Black]), "nonblack creature",
            (creature, artifact, land, black) => creature && !black,
            ("Duel Decks Anthology: Divine vs. Demonic", "50"), ("Duel Decks: Divine vs. Demonic", "50"),
            ("Eighth Edition", "123"), ("Masters Edition II", "84"), ("Ninth Edition", "122"),
            ("Seventh Edition", "127"), ("Tempest Remastered", "92"),
            ("Ice Age", "7"), ("Mirage", "13"), ("Tempest", "11")),
        ["Putrefy"] = Build(MagicCardTypes.Instant, "{1}{B}{G}", new(1, [MagicColors.Black, MagicColors.Green]), "artifact or creature",
            (creature, artifact, land, black) => artifact || creature,
            ("Dragon's Maze", "93"), ("Duel Decks: Izzet vs. Golgari", "71"), ("Ravnica: City of Guilds", "221"),
            ("Commander 2015", "232"), ("Commander 2016", "217"), ("Modern Masters 2017", "179"),
            ("Commander Anthology", "189"), ("Commander 2018", "187"), ("Commander 2019", "197"), ("Commander 2020", "228"),
            ("Kaldheim Commander", "91"), ("Phyrexia: All Will Be One Commander", "123"), ("Fallout", "219"),
            ("Bloomburrow Commander", "257"), ("Duskmourn: House of Horror Commander", "90"),
            ("Tarkir: Dragonstorm Commander", "300"), ("Edge of Eternities Commander", "124"), ("Lorwyn Eclipsed Commander", "131"),
            ("Magic Player Rewards", "14")),
        ["Pillage"] = Build(MagicCardTypes.Sorcery, "{1}{R}{R}", new(1, [MagicColors.Red, MagicColors.Red]), "artifact or land",
            (creature, artifact, land, black) => artifact || land,
            ("Classic Sixth Edition", "198"), ("Masters Edition II", "146"), ("Premium Deck Series: Fire & Lightning", "24"),
            ("Seventh Edition", "207"), ("Modern Horizons", "139"), ("Alliances", "113"), ("Arena League", "20")),
        ["Befoul"] = Build(MagicCardTypes.Sorcery, "{2}{B}{B}", new(2, [MagicColors.Black, MagicColors.Black]), "land or nonblack creature",
            (creature, artifact, land, black) => land || (creature && !black),
            ("Champions of Kamigawa", "102"), ("Seventh Edition", "118"), ("Urza's Saga", "116")),
        ["Fissure"] = Build(MagicCardTypes.Instant, "{3}{R}{R}", new(3, [MagicColors.Red, MagicColors.Red]), "creature or land",
            (creature, artifact, land, black) => creature || land,
            ("Masters Edition", "93"), ("Fourth Edition", "212"), ("The Dark", "62")),
        ["Purge"] = Build(MagicCardTypes.Instant, "{1}{W}", new(1, [MagicColors.White]), "artifact creature or black creature",
            (creature, artifact, land, black) => creature && (artifact || black),
            ("Darksteel", "12")),
        ["Annihilate"] = BuildCantrip("{3}{B}{B}", new(3, [MagicColors.Black, MagicColors.Black]), "nonblack creature", "black", false,
            ("Commander 2013", "68"), ("Commander 2014", "134"), ("Invasion", "94"), ("Eternal Masters", "79")),
        ["Slay"] = BuildCantrip("{2}{B}", new(2, [MagicColors.Black]), "green creature", "green", true,
            ("Duel Decks: Phyrexia vs. the Coalition", "25"), ("Eighth Edition", "164"), ("Ninth Edition", "163"), ("Planeshift", "55")),
        ["Execute"] = BuildCantrip("{2}{B}", new(2, [MagicColors.Black]), "white creature", "white", true,
            ("Eighth Edition", "132"), ("Ninth Edition", "128"), ("Odyssey", "133")),
    };

    private static Program Build(string type, string printedCost, MagicMana.ManaCost mana, string subject,
        Func<bool, bool, bool, bool, bool> matches,
        params (string Set, string Number)[] printings) => new(type, printedCost, mana,
            $"Destroy target {subject}. It can't be regenerated.",
            new TargetSpec("target " + subject, (state, id) =>
            {
                if (state.Cards.TryGet(id)?.Zone.Kind != ZoneKind.Battlefield) return false;
                return matches(MagicRules.HasCurrentType(state, id, MagicCardTypes.Creature),
                    MagicRules.HasCurrentType(state, id, MagicCardTypes.Artifact),
                    MagicRules.HasCurrentType(state, id, MagicCardTypes.Land),
                    MagicRules.HasCurrentColor(state, id, "black"));
            }), printings);

    private static Program BuildCantrip(string printedCost, MagicMana.ManaCost mana, string subject, string color, bool hasColor,
        params (string Set, string Number)[] printings) => new(MagicCardTypes.Instant, printedCost, mana,
            $"Destroy target {subject}. It can't be regenerated.$Draw a card.",
            new TargetSpec("target " + subject, (state, id) => state.Cards.TryGet(id)?.Zone.Kind == ZoneKind.Battlefield
                && MagicRules.HasCurrentType(state, id, MagicCardTypes.Creature)
                && MagicRules.HasCurrentColor(state, id, color) == hasColor), printings, DrawsCard: true);

    internal static bool Knows(string name) => Programs.ContainsKey(name);

    // Legacy promo rows use Special even where the physical printing is rare.
    private static bool MatchesRarity(CardDefinition definition) => definition.Name switch
    {
        "Dark Banishing" or "Fissure" => definition.Rarity == "C",
        "Pillage" => definition.Rarity == (definition.SetCode == "Arena League" ? "Special" : "U"),
        "Putrefy" when definition.SetCode == "Magic Player Rewards" => definition.Rarity == "Special",
        _ => true,
    };

    private static Program? Read(CardDefinition definition) => Programs.TryGetValue(definition.Name, out var program)
        && definition.Types.SequenceEqual([program.Type], StringComparer.Ordinal)
        && definition.OracleText == program.Text && definition.RulesText == program.Text
        && definition.PrintedManaCost == program.PrintedCost && definition.ManaValue == program.Mana.Value
        && definition.ManaColors.Count == program.Mana.Colors.Count
        && definition.ManaColors.Zip(program.Mana.Colors).All(pair => string.Equals(pair.First, pair.Second.ToString(), StringComparison.OrdinalIgnoreCase)
            || string.Equals(pair.First, pair.Second.Letter().ToString(), StringComparison.OrdinalIgnoreCase))
        && definition.Stats.Power == 0 && definition.Stats.Toughness == 0 && definition.Keywords.Count == 0
        && definition.SetCode is { } set && definition.CollectorNumber is { } number
        && program.Printings.Contains((set, number))
        && MatchesRarity(definition)
        && definition.Id == XmageCard.Slug(definition.Name) + "|" + XmageCard.Slug(set)
        ? program : null;

    internal static ICardAbility? ReadSpell(CardDefinition definition) => Read(definition) is { } program
        ? new ActivatedAbility(definition.Id + ":spell", "Cast " + definition.Name,
            [new MagicManaCost(program.Mana)], [program.Target], program.DrawsCard
                ? [new DestroyEffect(noRegeneration: true), new DrawCardsEffect(1)]
                : [new DestroyEffect(noRegeneration: true)], program.Text)
        : null;

    internal static bool Accept(MagicCardPool pool, CardDefinition definition) => Read(definition) is { } program
        && pool.SpellEntryOf(definition.Id) is ActivatedAbility { IsManaAbility: false, Activation.Count: 0 } spell
        && spell.Id == definition.Id + ":spell" && spell.Text == program.Text
        && spell.Targets is [var target] && ReferenceEquals(target, program.Target)
        && pool.GetTargetSpecs(definition) is [var registered] && ReferenceEquals(registered, target)
        && spell.Costs is [MagicManaCost cost] && cost.Cost.Value == program.Mana.Value
        && cost.Cost.Colors.SequenceEqual(program.Mana.Colors)
        && (program.DrawsCard
            ? spell.Effects is [DestroyEffect { NoRegeneration: true }, DrawCardsEffect { Count: 1, Who: null }]
            : spell.Effects is [DestroyEffect { NoRegeneration: true }]);
}
