// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using System.Globalization;
using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>Verified target-free creature entry programs with fixed life changes.</summary>
internal static class EntryLifeChangeRecipe
{
    private const string Spawn = "Vampire Spawn", LegacySpawnHeader = "When Vampire Spawn enters the battlefield";
    private const string LegacySuffix = ":event0", Suffix = ":entry_life_change";
    private enum Scope { Controller, All, Opponents }
    private sealed record Printing(string Set, string Number, bool ShortEntry = false);
    private sealed record Program(string Subtype, int Power, int Toughness, string Cost, int Generic, MagicColors[] Colors,
        string Instruction, Scope Recipients, int Amount, Printing[] Printings)
    {
        internal string Text(string name, Printing printing) => $"When {name} enters{(printing.ShortEntry ? "" : " the battlefield")}, {Instruction}.";
        internal bool Matches(string name, string id, string set, string number, string? cost, IReadOnlyList<string> types, string text) =>
            id == XmageCard.Slug(name) + "|" + XmageCard.Slug(set) && cost == Cost
            && types is [MagicCardTypes.Creature, var subtype] && subtype == Subtype
            && Printings.Any(p => p.Set == set && p.Number == number && text == Text(name, p));

        internal IEffect[] Effects() => Recipients switch
        {
            Scope.Controller => [new ChangeLifeEffect(Amount)],
            Scope.Opponents => [new ChangeLifeForEachEffect(Amount, opponentsOnly: true), new ChangeLifeEffect(2)],
            Scope.All when Amount < 0 => [new LoseLifeEachPlayerEffect(-Amount)],
            _ => [new ChangeLifeForEachEffect(Amount, opponentsOnly: false)],
        };

        internal bool MatchesEffects(IReadOnlyList<IEffect> effects) => Recipients switch
        {
            Scope.Controller => effects is [ChangeLifeEffect { Who: null, Value: StaticValue { Value: var delta } }] && delta == Amount,
            Scope.Opponents => effects is [ChangeLifeForEachEffect { OpponentsOnly: true, Amount: var loss },
                ChangeLifeEffect { Who: null, Value: StaticValue { Value: 2 } }] && loss == Amount,
            Scope.All when Amount < 0 => effects is [LoseLifeEachPlayerEffect all] && all.Amount == -Amount,
            _ => effects is [ChangeLifeForEachEffect { OpponentsOnly: false, Amount: var gain }] && gain == Amount,
        };
    }

    private static readonly IReadOnlyDictionary<string, Program> Programs = new Dictionary<string, Program>(StringComparer.Ordinal)
    {
        ["Centaur Peacemaker"] = new("Centaur Cleric", 3, 3, "{1}{G}{W}", 1, [MagicColors.Green, MagicColors.White],
            "each player gains 4 life", Scope.All, 4, [new("Guilds of Ravnica", "158")]),
        ["Maggot Carrier"] = new("Zombie", 1, 1, "{B}", 0, [MagicColors.Black],
            "each player loses 1 life", Scope.All, -1, [new("Planeshift", "45"), new("Eighth Edition", "142")]),
        ["Serpent Warrior"] = new("Snake Warrior", 3, 3, "{2}{B}", 2, [MagicColors.Black],
            "you lose 3 life", Scope.Controller, -3,
            // The pinned Portal and Stronghold rows use the legacy per-color numbers, not modern collector numbers.
            [new("Portal", "32"), new("Stronghold", "19"), new("Starter 1999", "88"), new("Seventh Edition", "162"),
                new("Eighth Edition", "161"), new("Ninth Edition", "162"), new("Tempest Remastered", "117")]),
        ["Toxic Abomination"] = new("Phyrexian Zombie", 3, 2, "{1}{B}", 1, [MagicColors.Black],
            "you lose 2 life", Scope.Controller, -2, [new("Dominaria United", "112")]),
        [Spawn] = new("Vampire", 2, 3, "{2}{B}", 2, [MagicColors.Black],
            "each opponent loses 2 life and you gain 2 life", Scope.Opponents, -2,
            [new("Adventures in the Forgotten Realms", "123"), new("Foundations", "532", true),
                new("Alchemy Horizons: Baldur's Gate", "172", true)]),
    };

    internal static bool Knows(string name) => Programs.ContainsKey(name);

    private static string AbilityName(string name, string text) => name == Spawn && text.StartsWith(LegacySpawnHeader + ",", StringComparison.Ordinal)
        ? LegacySpawnHeader : name;

    private static string AbilitySuffix(string displayName) => displayName == LegacySpawnHeader ? LegacySuffix : Suffix;

    internal static OracleInterpreter.Result Read(XmageCard card)
    {
        if (!Programs.TryGetValue(card.Name, out var program) || card.Loyalty is not null
            || card.Power != program.Power.ToString(CultureInfo.InvariantCulture)
            || card.Toughness != program.Toughness.ToString(CultureInfo.InvariantCulture)
            || !program.Matches(card.Name, card.Id, card.SetName, card.CollectorNumber, card.ManaCost, card.Types, card.OracleText))
            return new([], [card.OracleText], []);
        var displayName = AbilityName(card.Name, card.OracleText);
        return new([new TriggeredAbility(card.Id + AbilitySuffix(displayName), displayName, TriggerType.OnEnterBattlefield, [], [],
            program.Effects(), card.OracleText)], [], []);
    }

    private static Program? Match(CardDefinition card) => Programs.TryGetValue(card.Name, out var program)
        && card.OracleText == card.RulesText && card.Keywords.Count == 0
        && card.Stats is { Power: var power, Toughness: var toughness, Extra.Count: 0 }
        && power == program.Power && toughness == program.Toughness
        && program.Matches(card.Name, card.Id, card.SetCode, card.CollectorNumber, card.PrintedManaCost, card.Types, card.OracleText)
        ? program : null;

    internal static string? Source(ICardAbility? ability)
    {
        if (ability is not TriggeredAbility { Trigger: TriggerType.OnEnterBattlefield, NeedsOnBattlefield: true,
                Step: "", Costs.Count: 0, Conditions.Count: 0, Targets.Count: 0 }) return null;
        var name = ability.Name == LegacySpawnHeader ? Spawn : ability.Name;
        var suffix = AbilitySuffix(ability.Name);
        return ability.Id.EndsWith(suffix, StringComparison.Ordinal) && ability.Name == AbilityName(name, ability.Text)
            && Programs.TryGetValue(name, out var program) && program.MatchesEffects(ability.Effects)
            && program.Printings.Any(printing => ability.Text == program.Text(name, printing)) ? ability.Id[..^suffix.Length] : null;
    }

    internal static bool Supports(CardDefinition card, TriggeredAbility ability) => Source(ability) == card.Id
        && Match(card) is not null && ability.Text == card.OracleText && ability.Name == AbilityName(card.Name, card.OracleText);

    internal static bool Accept(MagicCardPool pool, CardDefinition card) => Match(card) is { } program
        && pool.GetManaCost(card) is { Value: var generic, Colors: var symbols } && generic == program.Generic
        && symbols.SequenceEqual(program.Colors)
        && pool.CostsEntryOf(card.Id) is [MagicManaCost legacy] && legacy.Cost.Colors.SequenceEqual(program.Colors)
        && legacy.Cost.Value == Math.Max(0, program.Generic - program.Colors.Length)
        && pool.GetTargetSpecs(card).Count == 0 && pool.TargetsEntryOf(card.Id).Count == 0
        && MagicCardPool.StaticEffectsOf(card).Count == 0 && pool.SpellEntryOf(card.Id) is null
        && pool.GetAbilities(card) is [TriggeredAbility entry] && Supports(card, entry);
}

internal sealed class ChangeLifeForEachEffect(int amount, bool opponentsOnly) : EffectComponent
{
    internal int Amount { get; } = amount;
    internal bool OpponentsOnly { get; } = opponentsOnly;
    public override string Id => FormattableString.Invariant($"life:{Amount}:{(OpponentsOnly ? "each-opponent" : "each-player")}");
    public override string Describe() => Amount < 0
        ? $"{(OpponentsOnly ? "each opponent" : "each player")} loses {-Amount} life"
        : $"{(OpponentsOnly ? "each opponent" : "each player")} gains {Amount} life";

    public override void Resolve(EffectContext context)
    {
        IReadOnlySet<PlayerId>? opponents = OpponentsOnly ? context.Runtime.OpponentsOf(context.Controller).ToHashSet() : null;
        var players = context.State.Players.Where(p => !p.HasLost && (opponents is null || opponents.Contains(p.Id)))
            .Select(p => p.Id).ToArray();
        foreach (var player in players)
        {
            if (Amount < 0) context.Runtime.LoseLife(player, -Amount);
            else context.Runtime.GainLife(player, Amount);
        }
    }
}
