// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

internal static class UpToTwoGraveyardReturnRecipe
{
    private const string Text = "Return up to two target creature cards from your graveyard to your hand.";
    private const string RestockText = "Return two target cards from your graveyard to your hand. Exile Restock.";
    private const string EchoingText = "Return target creature card and all other cards with the same name as that card from your graveyard to your hand.";
    private static readonly GraveyardHandReturnTargets CreatureTargets = new(CreaturesOnly: true, MinimumTargets: 0);
    private static readonly GraveyardHandReturnTargets RestockTargets = new(CreaturesOnly: false, MinimumTargets: 2);
    private static readonly GraveyardHandReturnTargets EchoingTargets = new(CreaturesOnly: true, MinimumTargets: 1, MaximumTargets: 1);
    private static readonly UpToTwoGraveyardReturnInstruction ReturnCreatures = new();
    private static readonly UpToTwoGraveyardReturnInstruction ReturnCardsAndExile = new(ExileSource: true);
    private static readonly UpToTwoGraveyardReturnInstruction EchoingReturn = new(IncludeSameName: true);

    private sealed record Printing(string Set, string Number, string? Rarity = null);
    private sealed record Program(string Type, string PrintedCost, int Generic, int Colored, MagicColors Color, params Printing[] Printings)
    {
        internal string Oracle { get; init; } = Text;
        internal GraveyardHandReturnTargets Targets { get; init; } = CreatureTargets;
        internal UpToTwoGraveyardReturnInstruction Effect { get; init; } = ReturnCreatures;
        internal MagicMana.ManaCost Cost { get; } = new(Generic, Enumerable.Repeat(Color, Colored).ToArray());
    }

    private static readonly Dictionary<string, Program> Programs = new(StringComparer.Ordinal)
    {
        ["Dutiful Return"] = new(MagicCardTypes.Sorcery, "{3}{B}", 3, 1, MagicColors.Black, new("Khans of Tarkir", "71"), new("Battle for Zendikar", "110")),
        ["Fight On!"] = new(MagicCardTypes.Instant, "{2}{B}", 2, 1, MagicColors.Black, new Printing("Final Fantasy", "100")),
        ["March of the Returned"] = new(MagicCardTypes.Sorcery, "{3}{B}", 3, 1, MagicColors.Black, new Printing("Theros", "96")),
        ["Morbid Plunder"] = new(MagicCardTypes.Sorcery, "{1}{B}{B}", 1, 2, MagicColors.Black, new Printing("Mirrodin Besieged", "47")),
        ["Soul Salvage"] = new(MagicCardTypes.Sorcery, "{2}{B}", 2, 1, MagicColors.Black, new("Dominaria", "104"), new("Core Set 2020", "116"), new("Jumpstart", "280")),
        ["Restock"] = new(MagicCardTypes.Sorcery, "{3}{G}{G}", 3, 2, MagicColors.Green, new("Invasion", "206", "R"), new("Magic 2015", "195", "U"))
        {
            Oracle = RestockText, Targets = RestockTargets, Effect = ReturnCardsAndExile,
        },
        ["Echoing Return"] = new(MagicCardTypes.Sorcery, "{B}", 0, 1, MagicColors.Black,
            new("Modern Horizons 2", "83", "C"), new("Jumpstart: Historic Horizons", "320", "C"))
        {
            Oracle = EchoingText, Targets = EchoingTargets, Effect = EchoingReturn,
        },
    };

    internal static bool Knows(string? name) => name is not null && Programs.ContainsKey(name);

    private static Program? Match(string name, string id, string? set, string? number, string? rarity,
        IReadOnlyList<string> types, string? cost, string text) => Programs.TryGetValue(name, out var program) && text == program.Oracle
        && cost == program.PrintedCost && types is [var type] && type == program.Type
        && set is not null && program.Printings.Any(p => p.Set == set && p.Number == number && (p.Rarity is null || p.Rarity == rarity))
        && id == XmageCard.Slug(name) + "|" + XmageCard.Slug(set) ? program : null;

    private static Program? Match(CardDefinition card) =>
        card.OracleText == card.RulesText && card.Keywords.Count == 0 && card.Abilities.Count == 0
        && card.Stats is { Power: 0, Toughness: 0, Extra.Count: 0 }
            ? Match(card.Name, card.Id, card.SetCode, card.CollectorNumber, card.Rarity, card.Types, card.PrintedManaCost, card.OracleText) : null;

    internal static OracleInterpreter.Result Read(XmageCard card) =>
        card.Power.Length == 0 && card.Toughness.Length == 0 && card.Loyalty is null
        && Match(card.Name, card.Id, card.SetName, card.CollectorNumber, card.Rarity, card.Types, card.ManaCost, card.OracleText) is not null
            ? new([], [], []) : new([], [card.OracleText], []);

    internal static ICardAbility? ReadSpell(CardDefinition card) => Match(card) is { } program
        ? new ActivatedAbility(card.Id + ":spell", "Cast " + card.Name, [new MagicManaCost(program.Cost)], [program.Targets], [program.Effect], program.Oracle)
        : null;

    internal static bool Accept(MagicCardPool pool, CardDefinition card) => Match(card) is { } program
        && card.ManaValue == program.Generic && pool.GetAbilities(card).Count == 0 && MagicCardPool.StaticEffectsOf(card).Count == 0
        && pool.GetTargetSpecs(card) is [var offered] && ReferenceEquals(offered, program.Targets)
        && pool.SpellEntryOf(card.Id) is ActivatedAbility { IsManaAbility: false, CanActivateOnSelf: true, Activation.Count: 0,
            Costs: [MagicManaCost price], Targets: [var target], Effects: [var effect] } spell
        && ReferenceEquals(target, program.Targets) && ReferenceEquals(effect, program.Effect)
        && spell.Id == card.Id + ":spell" && spell.Text == program.Oracle
        && SameCost(price.Cost, program.Cost) && SameCost(pool.GetManaCost(card), program.Cost);

    internal static bool IsProgram(ICardAbility ability) => ability.Targets is [GraveyardHandReturnTargets]
        && ability.Effects is [UpToTwoGraveyardReturnInstruction];

    internal static bool IncludesSameName(ICardAbility ability) =>
        ability.Effects is [UpToTwoGraveyardReturnInstruction { IncludeSameName: true }];

    private static bool SameCost(MagicMana.ManaCost first, MagicMana.ManaCost second) =>
        first.Value == second.Value && first.Colors.SequenceEqual(second.Colors);
}

internal sealed record GraveyardHandReturnTargets(bool CreaturesOnly, int MinimumTargets, int MaximumTargets = 2,
    bool ShareCreatureType = false) : ITargetSpec
{
    internal bool HasTargetShape(IReadOnlyList<CardInstanceId>? cards, IReadOnlyList<StackItemId>? stack,
        IReadOnlyList<PlayerId>? players) => cards is not null && cards.Count >= MinimumTargets && cards.Count <= MaximumTargets
        && stack is { Count: 0 } && players is { Count: 0 } && cards.All(id => id.IsValid) && cards.Distinct().Count() == cards.Count;

    internal bool MatchesDefinition(CardDefinition? definition) => definition is not null
        && (!CreaturesOnly || definition.HasType(MagicCardTypes.Creature));

    internal bool IsLegalTarget(MatchState state, PlayerId chooser, CardInstanceId id) =>
        MatchesCard(state, chooser, id)
        && state.TryGetZone(ZoneId.Of(ZoneKind.Graveyard, chooser), out var pile) && pile.Order.Contains(id);

    /// <summary>"that share a creature type": every targeted creature card has a creature type in common
    /// with all the others (a changeling card has every creature type, CR 702.73a).</summary>
    internal bool TargetsShareCreatureType(MatchState state, IReadOnlyList<CardInstanceId> cards)
    {
        if (!ShareCreatureType || cards.Count < 2) return !ShareCreatureType || cards.Count <= 1;
        var definitions = cards.Select(id => state.Cards.GetDefinition(id)).ToArray();
        if (definitions.Any(definition => !definition.HasType(MagicCardTypes.Creature))) return false;
        if (definitions.Any(definition => definition.HasKeyword(MagicKeywords.Changeling)))
            return definitions.All(definition => definition.HasKeyword(MagicKeywords.Changeling)
                || CreatureTypes.Read(definition.Types).Count > 0);
        HashSet<string>? common = null;
        foreach (var definition in definitions)
        {
            var types = CreatureTypes.Read(definition.Types);
            if (types.Count == 0) return false;
            if (common is null) common = new HashSet<string>(types, StringComparer.OrdinalIgnoreCase);
            else common.IntersectWith(types);
            if (common.Count == 0) return false;
        }
        return common is { Count: > 0 };
    }

    private bool MatchesCard(MatchState state, PlayerId chooser, CardInstanceId id) =>
        MatchesDefinition(OwnedGraveyardDefinition(state, chooser, id));

    internal static CardDefinition? OwnedGraveyardDefinition(MatchState state, PlayerId chooser, CardInstanceId id) =>
        state.Cards.TryGet(id) is { IsToken: false } card && card.Owner == chooser
        && card.Zone == ZoneId.Of(ZoneKind.Graveyard, chooser) ? state.Cards.GetDefinition(id) : null;

    public IReadOnlyList<CardInstanceId> GetLegalTargets(MatchState state, PlayerId chooser) =>
        state.TryGetZone(ZoneId.Of(ZoneKind.Graveyard, chooser), out var pile)
            ? pile.Order.Where(id => MatchesCard(state, chooser, id)).ToArray() : [];

    public string Describe() => MaximumTargets == 1 ? "one target creature card in your graveyard"
        : ShareCreatureType ? "two target creature cards that share a creature type in your graveyard"
        : CreaturesOnly ? (MinimumTargets == 2 && MaximumTargets == 2 ? "two target creature cards in your graveyard" : "up to two target creature cards in your graveyard")
        : "two distinct target cards in your graveyard";
}

internal sealed record UpToTwoGraveyardReturnInstruction(bool ExileSource = false, bool IncludeSameName = false) : IEffect
{
    public string Id => IncludeSameName ? "return-graveyard-creature-and-same-name-cards"
        : ExileSource ? "return-two-graveyard-cards-and-exile-self" : "return-up-to-two-graveyard-creatures";
    public string Describe() => ExileSource ? "return the selected cards from your graveyard to your hand, then exile this spell"
        : IncludeSameName ? "return the selected creature card and cards sharing its name from your graveyard to your hand"
        : "return the selected creature cards from your graveyard to your hand";
}
