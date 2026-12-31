// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

internal static class FixedDamageSweepRecipe
{
    private static readonly VariableDamageSweepInstruction All = new(VariableDamageCreatureFilter.All);
    private static readonly VariableDamageSweepInstruction Ground = new(VariableDamageCreatureFilter.WithoutFlying, VariableDamageSweepTail.None);
    private static readonly VariableDamageSweepInstruction Attacking = new(VariableDamageCreatureFilter.Attacking, VariableDamageSweepTail.None);
    private static readonly VariableDamageSweepInstruction Opposing = new(VariableDamageCreatureFilter.OpponentControlled, VariableDamageSweepTail.None);

    private sealed record Program(string Type, string PrintedCost, int Generic, MagicColors Color, int Symbols, int Damage,
        VariableDamageSweepInstruction Recipients,
        params (string Set, string Number)[] Printings)
    {
        internal MagicMana.ManaCost Cost { get; } = new(Generic, Enumerable.Repeat(Color, Symbols).ToArray());
        internal FixedDamageSweepInstruction Effect { get; } = new(Damage, Recipients);
    }

    private static readonly IReadOnlyDictionary<string, Program> Programs = new Dictionary<string, Program>(StringComparer.Ordinal)
    {
        ["Dakmor Plague"] = new(MagicCardTypes.Sorcery, "{3}{B}{B}", 3, MagicColors.Black, 2, 3, All,
            ("Masters Edition IV", "73"), ("Portal Second Age", "9"), ("Starter 1999", "72")),
        ["Dry Spell"] = new(MagicCardTypes.Sorcery, "{1}{B}", 1, MagicColors.Black, 1, 1, All,
            ("Classic Sixth Edition", "124"), ("Homelands", "7"), ("Homelands", "8"), ("Masters Edition II", "87"), ("Portal", "12")),
        ["Famine"] = new(MagicCardTypes.Sorcery, "{3}{B}{B}", 3, MagicColors.Black, 2, 3, All,
            ("Commander 2013", "77"), ("Masters Edition III", "65"), ("Portal Three Kingdoms", "75"), ("Vintage Masters", "120")),
        ["Fire Tempest"] = new(MagicCardTypes.Sorcery, "{5}{R}{R}", 5, MagicColors.Red, 2, 6, All,
            ("Masters Edition IV", "114"), ("Portal", "133"), ("Starter 1999", "97")),
        ["Inferno"] = new(MagicCardTypes.Instant, "{5}{R}{R}", 5, MagicColors.Red, 2, 6, All,
            ("Classic Sixth Edition", "191"), ("Eighth Edition", "196"), ("Fifth Edition", "243"), ("Fourth Edition", "223"),
            ("Seventh Edition", "198"), ("The Dark", "70")),
        ["Rain of Embers"] = new(MagicCardTypes.Sorcery, "{1}{R}", 1, MagicColors.Red, 1, 1, All, ("Ravnica: City of Guilds", "138")),
        ["Steam Blast"] = new(MagicCardTypes.Sorcery, "{2}{R}", 2, MagicColors.Red, 1, 2, All,
            ("Battle Royale Box Set", "81"), ("Urza's Saga", "219")),
        ["Tremor"] = new(MagicCardTypes.Sorcery, "{R}", 0, MagicColors.Red, 1, 1, Ground,
            ("Classic Sixth Edition", "211"), ("Eighth Edition", "228"), ("Mercadian Masques", "220"),
            ("Portal Second Age", "118"), ("Seventh Edition", "225"), ("Starter 1999", "121"), ("Visions", "99")),
        ["Seismic Shudder"] = new(MagicCardTypes.Instant, "{1}{R}", 1, MagicColors.Red, 1, 1, Ground, ("Zendikar", "147")),
        ["Sandstorm"] = new(MagicCardTypes.Instant, "{G}", 0, MagicColors.Green, 1, 1, Attacking,
            ("Arabian Nights", "38"), ("Battle Royale Box Set", "107"), ("Fourth Edition", "153"),
            ("Masters Edition IV", "164"), ("Mirage", "137")),
        ["Rain of Blades"] = new(MagicCardTypes.Instant, "{W}", 0, MagicColors.White, 1, 1, Attacking,
            ("Eighth Edition", "35"), ("Magic 2013", "28"), ("Scourge", "20")),
        ["Blazing Volley"] = new(MagicCardTypes.Sorcery, "{R}", 0, MagicColors.Red, 1, 1, Opposing,
            ("Amonkhet", "119"), ("Ikoria: Lair of Behemoths", "107")),
    };

    internal static bool Knows(string? name) => name is not null && Programs.ContainsKey(name);

    private static Program? Match(string name, string id, string set, string number, IReadOnlyList<string> types, string? cost, string text)
    {
        if (!Programs.TryGetValue(name, out var program) || program.PrintedCost != cost
            || types is not [var type] || type != program.Type || !program.Printings.Contains((set, number))) return null;
        var baseId = XmageCard.Slug(name) + "|" + XmageCard.Slug(set);
        // Both real Homelands artworks have the same rule. XMage names the second row #1 after parsing together.
        if (id != baseId && !(name == "Dry Spell" && set == "Homelands" && number == "8" && id == baseId + "#1")) return null;
        var sentence = FormattableString.Invariant($" deals {program.Damage} damage to {program.Recipients.RecipientText}.");
        return text == name + sentence || (name != "Blazing Volley" && text == "This spell" + sentence) ? program : null;
    }

    internal static string DefinitionText(XmageCard card)
    {
        // Only this bundled printing is missing the damage amount. Keep the source row intact.
        const string complete = "Blazing Volley deals 1 damage to each creature your opponents control.";
        return card.Name == "Blazing Volley" && card.SetName == "Amonkhet" && card.CollectorNumber == "119"
            && card.OracleText == "Blazing Volley deals damage to each creature your opponents control."
            && card.Power.Length == 0 && card.Toughness.Length == 0 && card.Loyalty is null
            && Match(card.Name, card.Id, card.SetName, card.CollectorNumber, card.Types, card.ManaCost, complete) is not null
            ? complete : card.OracleText;
    }

    internal static OracleInterpreter.Result Read(XmageCard card) =>
        card.Power.Length == 0 && card.Toughness.Length == 0 && card.Loyalty is null
        && Match(card.Name, card.Id, card.SetName, card.CollectorNumber, card.Types, card.ManaCost, DefinitionText(card)) is not null
            ? new([], [], []) : new([], [card.OracleText], []);

    private static Program? Match(CardDefinition card) =>
        card.OracleText == card.RulesText && card.Keywords.Count == 0 && card.Abilities.Count == 0
        && card.Stats is { Power: 0, Toughness: 0, Extra.Count: 0 }
            ? Match(card.Name, card.Id, card.SetCode, card.CollectorNumber, card.Types, card.PrintedManaCost, card.OracleText) : null;

    internal static ICardAbility? ReadSpell(CardDefinition card) => Match(card) is { } program
        ? new ActivatedAbility(card.Id + ":spell", "Cast " + card.Name, [new MagicManaCost(program.Cost)], [], [program.Effect], card.OracleText)
        : null;

    internal static bool Accept(MagicCardPool pool, CardDefinition card) => Match(card) is { } program
        && card.ManaValue == program.Generic && pool.GetAbilities(card).Count == 0 && pool.GetTargetSpecs(card).Count == 0
        && MagicCardPool.StaticEffectsOf(card).Count == 0
        && pool.SpellEntryOf(card.Id) is ActivatedAbility { IsManaAbility: false, CanActivateOnSelf: true, Activation.Count: 0,
            Targets.Count: 0, Effects: [FixedDamageSweepInstruction effect], Costs: [MagicManaCost price] } spell
        && effect == program.Effect && spell.Id == card.Id + ":spell" && spell.Text == card.OracleText
        && SameCost(price.Cost, program.Cost) && SameCost(pool.GetManaCost(card), program.Cost);

    private static bool SameCost(MagicMana.ManaCost first, MagicMana.ManaCost second) =>
        first.Value == second.Value && first.Colors.SequenceEqual(second.Colors);
}

internal sealed record FixedDamageSweepInstruction(int Amount, VariableDamageSweepInstruction Recipients) : IEffect
{
    public string Id => FormattableString.Invariant($"damage:{Amount}:{Recipients.RecipientId}");
    public string Describe() => FormattableString.Invariant($"deal {Amount} damage to {Recipients.RecipientText}");
}
