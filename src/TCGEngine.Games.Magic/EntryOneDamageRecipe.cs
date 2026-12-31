// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using System.Globalization;
using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>Complete creatures with one mandatory, one-damage, any-target entry trigger.</summary>
internal static class EntryOneDamageRecipe
{
    private const string Suffix = ":entry_one_damage";
    internal const string TargetPrompt = "Choose a target for this triggered ability to deal 1 damage to.";
    private sealed record Printing(string Set, string Number, bool ShortEntry = false);
    private sealed record Program(string Subtype, int Power, int Toughness, int Generic, MagicColors Color,
        Printing[] Printings, int Colored = 1)
    {
        internal string Cost => "{" + Generic.ToString(CultureInfo.InvariantCulture) + "}"
            + string.Concat(Enumerable.Repeat(Color == MagicColors.Red ? "{R}" : "{B}", Colored));
        private static string Text(string name, bool shortEntry) => $"When {name} enters"
            + (shortEntry ? "" : " the battlefield") + ", it deals 1 damage to any target.";
        internal bool MatchesText(string name, string text) => Printings.Any(print => text == Text(name, print.ShortEntry));
        internal bool Matches(string name, string id, string set, string number, string? cost,
            IReadOnlyList<string> types, string text) => id == XmageCard.Slug(name) + "|" + XmageCard.Slug(set)
            && cost == Cost && types is [MagicCardTypes.Creature, var subtype] && subtype == Subtype
            && Printings.Any(print => print.Set == set && print.Number == number && text == Text(name, print.ShortEntry));
    }

    private static readonly IReadOnlyDictionary<string, Program> Programs = new Dictionary<string, Program>(StringComparer.Ordinal)
    {
        ["Akoum Boulderfoot"] = new("Giant Warrior", 4, 5, 4, MagicColors.Red, [new("Rise of the Eldrazi", "134")], Colored: 2),
        ["Blisterstick Shaman"] = new("Goblin Shaman", 2, 1, 2, MagicColors.Red,
            [new("Mirrodin Besieged", "58"), new("Jumpstart: Historic Horizons", "419")]),
        ["Skeleton Archer"] = new("Skeleton Archer", 3, 3, 3, MagicColors.Black,
            [new("Core Set 2019", "118"), new("Core Set 2020", "324"), new("Core Set 2021", "123"),
                new("Arena Beginner Set", "61"), new("Foundations", "526", ShortEntry: true)]),
        ["Sparkmage Apprentice"] = new("Human Wizard", 1, 1, 1, MagicColors.Red,
            [new("Duel Decks: Speed vs. Cunning", "48"), new("Magic 2010", "158"), new("Ravnica: City of Guilds", "144"),
                new("Jumpstart 2022", "603")]),
    };

    internal static bool Knows(string name) => Programs.ContainsKey(name);

    internal static OracleInterpreter.Result Read(XmageCard card)
    {
        if (!Programs.TryGetValue(card.Name, out var program) || card.Loyalty is not null
            || card.Power != program.Power.ToString(CultureInfo.InvariantCulture)
            || card.Toughness != program.Toughness.ToString(CultureInfo.InvariantCulture)
            || !program.Matches(card.Name, card.Id, card.SetName, card.CollectorNumber, card.ManaCost, card.Types, card.OracleText))
            return new([], [card.OracleText], []);
        return new([new TriggeredAbility(card.Id + Suffix, card.Name, TriggerType.OnEnterBattlefield,
            [], [new DamageTargetSpec()], [new DamageTargetEffect(1)], card.OracleText)], [], []);
    }

    private static Program? Match(CardDefinition card) => Programs.TryGetValue(card.Name, out var program)
        && card.OracleText == card.RulesText && card.Keywords.Count == 0
        && card.Stats is { Power: var power, Toughness: var toughness, Extra.Count: 0 } && power == program.Power && toughness == program.Toughness
        && program.Matches(card.Name, card.Id, card.SetCode, card.CollectorNumber, card.PrintedManaCost, card.Types, card.OracleText)
        ? program : null;

    internal static string? Source(ICardAbility? ability) => ability is TriggeredAbility
        { Trigger: TriggerType.OnEnterBattlefield, NeedsOnBattlefield: true, Step: "", Costs.Count: 0, Conditions.Count: 0,
            Targets: [DamageTargetSpec { CreaturesOnly: false, PlaneswalkersOnly: false }], Effects:
            [DamageTargetEffect { Amount: StaticValue { Value: 1 }, Preventable: true, SourceName: "{this}",
                UnpreventableAtX: null, BoundSourceColors: null }] }
        && ability.Id.EndsWith(Suffix, StringComparison.Ordinal) && Programs.TryGetValue(ability.Name, out var program)
        && program.MatchesText(ability.Name, ability.Text) ? ability.Id[..^Suffix.Length] : null;

    internal static bool Supports(CardDefinition card, TriggeredAbility ability) => Source(ability) == card.Id
        && Match(card) is not null && ability.Name == card.Name && ability.Text == card.OracleText;

    internal static bool Accept(MagicCardPool pool, CardDefinition card) => Match(card) is { } program
        && pool.GetManaCost(card) is { Value: var generic, Colors: var colors } && generic == program.Generic
        && colors.Count == program.Colored && colors.All(color => color == program.Color)
        && pool.CostsEntryOf(card.Id) is [MagicManaCost legacy] && legacy.Cost.Colors.SequenceEqual(colors)
        && legacy.Cost.Value == program.Generic - program.Colored
        && pool.GetTargetSpecs(card).Count == 0 && pool.TargetsEntryOf(card.Id).Count == 0
        && MagicCardPool.StaticEffectsOf(card).Count == 0 && pool.SpellEntryOf(card.Id) is null
        && pool.GetAbilities(card) is [TriggeredAbility entry] && Supports(card, entry);
}
