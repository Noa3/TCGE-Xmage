// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using System.Globalization;
using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>Whole creatures whose sole ability mills their controller on entry.</summary>
internal static class EntrySelfMillRecipe
{
    private const string Suffix = ":entry_self_mill";
    private const string Skullkeeper = "Sultai Skullkeeper";
    private enum Wording { Legacy, Mill, ShortMill }
    private sealed record Printing(string Set, string Number, Wording Wording = Wording.Legacy);
    private sealed record Program(string Subtype, int Power, int Toughness, int Generic, MagicColors Color, int Count,
        Printing[] Printings, string? PrintedSubtype = null)
    {
        internal string Cost => "{" + Generic.ToString(CultureInfo.InvariantCulture) + "}" + (Color == MagicColors.Blue ? "{U}" : "{B}");
        private string Quantity => Count switch { 2 => "two", 3 => "three", 4 => "four", _ => throw new InvalidOperationException() };

        private string Text(string name, Wording wording) => wording switch
        {
            Wording.Legacy => $"When {name} enters the battlefield, put the top {Quantity} cards of your library into your graveyard.",
            Wording.Mill => $"When {name} enters the battlefield, mill {Quantity} cards.",
            _ => $"When {name} enters, mill {Quantity} cards.",
        };

        internal bool MatchesText(string name, string text) => Printings.Any(printing => text == Text(name, printing.Wording));

        internal bool Matches(string name, string id, string set, string number, string? cost, IReadOnlyList<string> types,
            string text, bool raw) => id == XmageCard.Slug(name) + "|" + XmageCard.Slug(set)
            && cost == Cost && types is [MagicCardTypes.Creature, var subtype] && subtype == (raw ? PrintedSubtype ?? Subtype : Subtype)
            && Printings.Any(printing => printing.Set == set && printing.Number == number && text == Text(name, printing.Wording));
    }

    private static readonly IReadOnlyDictionary<string, Program> Programs = new Dictionary<string, Program>(StringComparer.Ordinal)
    {
        ["Armored Skaab"] = new("Zombie Warrior", 1, 4, 2, MagicColors.Blue, 4, [new("Innistrad", "43")]),
        ["Laboratory Brute"] = new("Zombie Horror", 3, 3, 3, MagicColors.Blue, 4, [new("Eldritch Moon", "67")]),
        ["Necromancer's Assistant"] = new("Zombie", 3, 1, 2, MagicColors.Black, 3, [new("Magic 2015", "107")]),
        ["Screeching Skaab"] = new("Zombie", 2, 1, 1, MagicColors.Blue, 2,
            [new("Dark Ascension", "47"), new("Magic Origins", "70"), new("Duel Decks: Blessed vs. Cursed", "48"), new("Eternal Masters", "69")]),
        [Skullkeeper] = new("Snake Shaman", 2, 1, 1, MagicColors.Blue, 2, [new("Fate Reforged", "53")], PrintedSubtype: "Naga Shaman"),
        ["Wailing Ghoul"] = new("Zombie", 1, 3, 1, MagicColors.Black, 2,
            [new("Eldritch Moon", "112"), new("Jumpstart", "286", Wording.Mill), new("Jumpstart 2022", "488", Wording.Mill),
                new("Foundations Jumpstart", "511", Wording.ShortMill)]),
    };

    internal static bool Knows(string name) => Programs.ContainsKey(name);

    private static Program? Match(XmageCard card) => Programs.TryGetValue(card.Name, out var program) && card.Loyalty is null
        && card.Power == program.Power.ToString(CultureInfo.InvariantCulture)
        && card.Toughness == program.Toughness.ToString(CultureInfo.InvariantCulture)
        && program.Matches(card.Name, card.Id, card.SetName, card.CollectorNumber, card.ManaCost, card.Types, card.OracleText, raw: true)
        ? program : null;

    internal static IReadOnlyList<string> ReadTypes(XmageCard card, IReadOnlyList<string> types) =>
        card.Name == Skullkeeper && Match(card) is { } program ? [MagicCardTypes.Creature, program.Subtype] : types;

    internal static OracleInterpreter.Result Read(XmageCard card) => Match(card) is { } program
        ? new([new TriggeredAbility(card.Id + Suffix, card.Name, TriggerType.OnEnterBattlefield, [], [],
            [new EntrySelfMillEffect(program.Count)], card.OracleText)], [], [])
        : new([], [card.OracleText], []);

    private static Program? Match(CardDefinition card) => Programs.TryGetValue(card.Name, out var program)
        && card.OracleText == card.RulesText && card.Keywords.Count == 0
        && card.Stats is { Power: var power, Toughness: var toughness, Extra.Count: 0 }
        && power == program.Power && toughness == program.Toughness
        && program.Matches(card.Name, card.Id, card.SetCode, card.CollectorNumber, card.PrintedManaCost, card.Types, card.OracleText, raw: false)
        ? program : null;

    internal static string? Source(ICardAbility? ability) => ability is TriggeredAbility
        { Trigger: TriggerType.OnEnterBattlefield, NeedsOnBattlefield: true, Step: "", Costs.Count: 0, Conditions.Count: 0, Targets.Count: 0,
            Effects: [EntrySelfMillEffect effect] }
        && ability.Id.EndsWith(Suffix, StringComparison.Ordinal) && Programs.TryGetValue(ability.Name, out var program)
        && effect.Count == program.Count && program.MatchesText(ability.Name, ability.Text) ? ability.Id[..^Suffix.Length] : null;

    internal static bool Supports(CardDefinition card, TriggeredAbility ability) => Source(ability) == card.Id
        && Match(card) is not null && ability.Name == card.Name && ability.Text == card.OracleText;

    internal static bool Accept(MagicCardPool pool, CardDefinition card) => Match(card) is { } program
        && pool.GetManaCost(card) is { Value: var generic, Colors: [var color] } && generic == program.Generic && color == program.Color
        && pool.CostsEntryOf(card.Id) is [MagicManaCost { Cost: { Value: var legacyGeneric, Colors: [var legacyColor] } }]
        && legacyGeneric == program.Generic - 1 && legacyColor == program.Color
        && pool.GetTargetSpecs(card).Count == 0 && pool.TargetsEntryOf(card.Id).Count == 0
        && MagicCardPool.StaticEffectsOf(card).Count == 0 && pool.SpellEntryOf(card.Id) is null
        && pool.GetAbilities(card) is [TriggeredAbility entry] && Supports(card, entry);
}

internal sealed class EntrySelfMillEffect(int count) : EffectComponent
{
    internal int Count { get; } = count;
    public override string Id => FormattableString.Invariant($"entry-self-mill:{Count}");
    public override string Describe() => FormattableString.Invariant($"Mill {Count} cards.");
    public override void Resolve(EffectContext ctx) => Mill(ctx);

    internal CardInstanceId[] Mill(EffectContext ctx) => MillCards(ctx, ctx.Controller, Count);

    internal static CardInstanceId[] MillCards(EffectContext ctx, PlayerId player, int count)
    {
        var cards = ctx.State.Zone(ZoneId.Of(ZoneKind.Library, player)).Order
            .Where(id => !ctx.State.Cards.Get(id).IsToken).Take(count).ToArray();
        ctx.Runtime.MillCardsTogether(player, cards);
        ctx.Log($"{player} mills {cards.Length} cards.");
        return cards;
    }
}
