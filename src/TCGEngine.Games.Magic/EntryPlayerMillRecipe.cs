// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using System.Globalization;
using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>Complete creature-entry programs that mill one chosen player.</summary>
internal static class EntryPlayerMillRecipe
{
    private const string Suffix = ":entry_player_mill";
    private enum Wording { Legacy, Mill, ShortMill }
    private sealed record Printing(string Set, string Number, Wording Wording = Wording.Legacy);
    private sealed record Program(string Name, string Subtype, int Power, int Toughness, int Generic, MagicColors Color,
        int Count, Printing[] Printings, string[] Keywords, bool OpponentsOnly = false)
    {
        internal string Id(string set) => XmageCard.Slug(Name) + "|" + XmageCard.Slug(set);
        internal string Cost => (Generic == 0 ? "" : FormattableString.Invariant($"{{{Generic}}}"))
            + (Color == MagicColors.Blue ? "{U}" : "{B}");
        internal string Text(Wording wording)
        {
            var entry = wording == Wording.ShortMill ? $"When {Name} enters, " : $"When {Name} enters the battlefield, ";
            var target = OpponentsOnly ? "target opponent" : "target player";
            var cards = Count switch { 1 => "card", 2 => "two cards", 4 => "four cards", _ => throw new InvalidOperationException() };
            return entry + target + (wording == Wording.Legacy
                ? $" puts the top {cards} of their library into their graveyard."
                : $" mills {(Count == 1 ? "a card" : cards)}.");
        }
        internal string WholeText(Wording wording) => string.Concat(Keywords.Select(keyword =>
            char.ToUpperInvariant(keyword[0]) + keyword[1..] + "$")) + Text(wording);
        internal Printing? Match(string id, string set, string number, string? cost, IReadOnlyList<string> types, string text) =>
            Id(set) == id && Cost == cost && types is [MagicCardTypes.Creature, var subtype] && subtype == Subtype
                ? Printings.SingleOrDefault(printing => printing.Set == set && printing.Number == number && text == WholeText(printing.Wording))
                : null;
    }

    private static readonly Program[] Programs =
    [
        new("Homarid Explorer", "Homarid Scout", 3, 3, 3, MagicColors.Blue, 4, [new("Dominaria", "53")], []),
        new("Returned Centaur", "Zombie Centaur", 2, 4, 3, MagicColors.Black, 4,
            [new("Magic Origins", "116"), new("Theros", "103")], []),
        new("Merrow Witsniper", "Merfolk Rogue", 1, 1, 0, MagicColors.Blue, 1, [new("Morningtide", "40")], []),
        new("Wall of Lost Thoughts", "Wall", 0, 4, 1, MagicColors.Blue, 4,
            [new("Ravnica Allegiance", "59"), new("Jumpstart", "190", Wording.Mill), new("Foundations Jumpstart", "384", Wording.ShortMill)],
            [MagicKeywords.Defender]),
        new("Nimana Skydancer", "Human Rogue", 2, 1, 2, MagicColors.Black, 2, [new("Zendikar Rising", "117", Wording.Mill)],
            [MagicKeywords.Flash, MagicKeywords.Flying], OpponentsOnly: true),
        new("Desperate Bloodseeker", "Vampire", 2, 2, 1, MagicColors.Black, 2,
            [new("Outlaws of Thunder Junction", "86", Wording.Mill)], [MagicKeywords.Lifelink]),
    ];
    private static readonly IReadOnlyDictionary<string, Program> Names = Programs.ToDictionary(program => program.Name, StringComparer.Ordinal);
    private static readonly IReadOnlyDictionary<string, (Program Program, Printing Printing)> Sources = Programs.SelectMany(program =>
        program.Printings.Select(printing => (program, printing))).ToDictionary(pair => pair.program.Id(pair.printing.Set), StringComparer.Ordinal);

    internal static bool Knows(string name) => Names.ContainsKey(name);

    internal static OracleInterpreter.Result Read(XmageCard card)
    {
        if (!Names.TryGetValue(card.Name, out var program) || card.Loyalty is not null
            || card.Power != program.Power.ToString(CultureInfo.InvariantCulture)
            || card.Toughness != program.Toughness.ToString(CultureInfo.InvariantCulture)
            || program.Match(card.Id, card.SetName, card.CollectorNumber, card.ManaCost, card.Types, card.OracleText) is not { } printing)
            return new([], [card.OracleText], []);
        var trigger = new TriggeredAbility(card.Id + Suffix, card.Name, TriggerType.OnEnterBattlefield, [],
            [new PlayerTargetSpec(opponentsOnly: program.OpponentsOnly)], [new EntryPlayerMillEffect(program.Count)], program.Text(printing.Wording));
        return new([trigger], [], program.Keywords);
    }

    private static Program? Match(CardDefinition card) => Names.TryGetValue(card.Name, out var program)
        && card.OracleText == card.RulesText && card.Keywords.Count == program.Keywords.Length && program.Keywords.All(card.HasKeyword)
        && card.Stats is { Power: var power, Toughness: var toughness, Extra.Count: 0 }
        && power == program.Power && toughness == program.Toughness
        && program.Match(card.Id, card.SetCode, card.CollectorNumber, card.PrintedManaCost, card.Types, card.OracleText) is not null
        ? program : null;

    internal static string? Source(ICardAbility? ability) => ability is TriggeredAbility
        { Trigger: TriggerType.OnEnterBattlefield, NeedsOnBattlefield: true, Step: "", Costs.Count: 0, Conditions.Count: 0,
            Targets: [PlayerTargetSpec target], Effects: [EntryPlayerMillEffect effect] }
        && ability.Id.EndsWith(Suffix, StringComparison.Ordinal) && Sources.TryGetValue(ability.Id[..^Suffix.Length], out var entry)
        && ability.Name == entry.Program.Name && ability.Text == entry.Program.Text(entry.Printing.Wording)
        && target.OpponentsOnly == entry.Program.OpponentsOnly && effect.Count == entry.Program.Count ? ability.Id[..^Suffix.Length] : null;

    internal static bool Supports(CardDefinition card, TriggeredAbility ability) => Source(ability) == card.Id && Match(card) is not null;

    internal static bool Accept(MagicCardPool pool, CardDefinition card) => Match(card) is { } program
        && pool.GetManaCost(card) is { Value: var generic, Colors: [var color] } && generic == program.Generic && color == program.Color
        && pool.CostsEntryOf(card.Id) is [MagicManaCost { Cost: { Value: var legacyGeneric, Colors: [var legacyColor] } }]
        && legacyGeneric == Math.Max(0, program.Generic - 1) && legacyColor == program.Color
        && pool.GetTargetSpecs(card).Count == 0 && pool.TargetsEntryOf(card.Id).Count == 0
        && MagicCardPool.StaticEffectsOf(card).Count == 0 && pool.SpellEntryOf(card.Id) is null
        && pool.GetAbilities(card) is [TriggeredAbility trigger] && Supports(card, trigger);
}

internal sealed class EntryPlayerMillEffect(int count) : EffectComponent
{
    internal int Count { get; } = count;
    public override string Id => FormattableString.Invariant($"entry-player-mill:{Count}");
    public override string Describe() => FormattableString.Invariant($"The targeted player mills {Count} cards.");
    public override void Resolve(EffectContext context)
    {
        if (context.PlayerTargetOrNull(0) is { } target) Mill(context, target.Id);
    }

    internal CardInstanceId[] Mill(EffectContext context, PlayerId target) => EntrySelfMillEffect.MillCards(context, target, Count);
}
