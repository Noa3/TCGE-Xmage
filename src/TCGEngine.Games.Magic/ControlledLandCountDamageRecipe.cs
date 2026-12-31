// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

internal static class ControlledLandCountDamageRecipe
{
    private static readonly DamageTargetEffect MountainDamage = new(new CountBattlefieldLands(MagicBasicLands.Mountain));
    private static readonly DamageTargetEffect LandDamage = new(new CountBattlefieldLands());

    private sealed record Program(string Type, string PrintedCost, MagicMana.ManaCost Cost, bool CountMountains,
        params (string Set, string Number)[] Printings)
    {
        internal DamageTargetEffect Effect => CountMountains ? MountainDamage : LandDamage;
        internal string Instruction => $" deals damage to target creature equal to the number of {(CountMountains ? "Mountains" : "lands")} you control.";
    }

    private static readonly Dictionary<string, Program> Programs = new(StringComparer.Ordinal)
    {
        ["Rockslide Ambush"] = new(MagicCardTypes.Sorcery, "{1}{R}", new(1, [MagicColors.Red]), true,
            ("Masters Edition IV", "134"), ("Portal Three Kingdoms", "121")),
        ["Seismic Strike"] = new(MagicCardTypes.Instant, "{2}{R}", new(2, [MagicColors.Red]), true,
            ("Duel Decks: Knights vs. Dragons", "71"), ("Duel Decks: Venser vs. Koth", "70"),
            ("Magic 2010", "154"), ("Magic 2015", "280")),
        ["Spitting Earth"] = new(MagicCardTypes.Sorcery, "{1}{R}", new(1, [MagicColors.Red]), true,
            ("Classic Sixth Edition", "208"), ("Duel Decks Anthology: Elves vs. Goblins", "55"),
            ("Duel Decks: Elves vs. Goblins", "55"), ("Duel Decks: Knights vs. Dragons", "67"),
            ("Mirage", "193"), ("Portal", "156"), ("Portal Second Age", "116"), ("Seventh Edition", "220"),
            ("Starter 1999", "117"), ("Tenth Edition", "238"), ("Jumpstart", "364")),
        ["Ground Assault"] = new(MagicCardTypes.Sorcery, "{R}{G}", new(0, [MagicColors.Red, MagicColors.Green]), false,
            ("Gatecrash", "168"), ("Modern Masters 2017", "169"), ("Zendikar Rising Commander", "91")),
        ["Rumbling Rockslide"] = new(MagicCardTypes.Sorcery, "{3}{R}", new(3, [MagicColors.Red]), false,
            ("Ikoria: Lair of Behemoths", "134"), ("The Lost Caverns of Ixalan", "163")),
        ["Stonefury"] = new(MagicCardTypes.Instant, "{3}{R}{R}", new(3, [MagicColors.Red, MagicColors.Red]), false,
            ("Battle for Zendikar", "156"), ("Commander Legends", "203")),
    };

    internal static bool Knows(string? name) => name is not null && Programs.ContainsKey(name);

    internal static bool IsProgram(ICardAbility ability) => ability.Effects is [var effect]
        && (ReferenceEquals(effect, MountainDamage) || ReferenceEquals(effect, LandDamage));

    private static Program? Match(string name, string id, string? set, string? number,
        IReadOnlyList<string> types, string? cost, string text) =>
        Programs.TryGetValue(name, out var program) && cost == program.PrintedCost && text == name + program.Instruction
        && types is [var type] && type == program.Type && set is not null && number is not null
        && program.Printings.Contains((set, number)) && id == XmageCard.Slug(name) + "|" + XmageCard.Slug(set) ? program : null;

    internal static OracleInterpreter.Result Read(XmageCard card) =>
        card.Power.Length == 0 && card.Toughness.Length == 0 && card.Loyalty is null
        && Match(card.Name, card.Id, card.SetName, card.CollectorNumber, card.Types, card.ManaCost, card.OracleText) is not null
            ? new([], [], []) : new([], [card.OracleText], []);

    private static Program? Match(CardDefinition card) => card.RulesText == card.OracleText
        && card.Keywords.Count == 0 && card.Abilities.Count == 0 && card.Stats is { Power: 0, Toughness: 0, Extra.Count: 0 }
            ? Match(card.Name, card.Id, card.SetCode, card.CollectorNumber, card.Types, card.PrintedManaCost, card.OracleText) : null;

    internal static ICardAbility? ReadSpell(CardDefinition card) => Match(card) is { } program
        ? new ActivatedAbility(card.Id + ":spell", "Cast " + card.Name, [new MagicManaCost(program.Cost)],
            [MagicTargets.Creature], [program.Effect], card.OracleText)
        : null;

    internal static bool Accept(MagicCardPool pool, CardDefinition card) => Match(card) is { } program
        && card.ManaValue == program.Cost.Value && pool.GetAbilities(card).Count == 0
        && MagicCardPool.StaticEffectsOf(card).Count == 0
        && pool.SpellEntryOf(card.Id) is ActivatedAbility { IsManaAbility: false, CanActivateOnSelf: true, Activation.Count: 0,
            Targets: [var target], Costs: [MagicManaCost price], Effects: [var effect] } spell
        && spell.Id == card.Id + ":spell" && spell.Text == card.OracleText
        && ReferenceEquals(target, MagicTargets.Creature) && ReferenceEquals(effect, program.Effect)
        && pool.GetTargetSpecs(card) is [var registeredTarget] && ReferenceEquals(registeredTarget, target)
        && SameCost(price.Cost, program.Cost) && SameCost(pool.GetManaCost(card), program.Cost);

    private static bool SameCost(MagicMana.ManaCost left, MagicMana.ManaCost right) =>
        left.Value == right.Value && left.Colors.SequenceEqual(right.Colors);
}
