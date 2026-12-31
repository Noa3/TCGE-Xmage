// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using System.Globalization;
using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

internal static class EntryRummageRecipe
{
    private const string Suffix = ":entry_rummage";
    private const string Racketeer = "Viashino Racketeer";
    private sealed record Printing(string Set, string Number, bool ShortEntry = false);
    private sealed record Program(string Subtype, int Power, int Toughness, string Cost, int Generic, int Red, Printing[] Printings)
    {
        internal string Text(string name, Printing printing) =>
            $"When {name} enters{(printing.ShortEntry ? "" : " the battlefield")}, you may discard a card. If you do, draw a card.";
        internal bool MatchesPrinting(string name, string id, string set, string number, string? cost, string text) =>
            id == Id(name, set) && cost == Cost && Printings.Any(p => p.Set == set && p.Number == number && text == Text(name, p));
    }

    private static readonly IReadOnlyDictionary<string, Program> Programs = new Dictionary<string, Program>(StringComparer.Ordinal)
    {
        ["Discerning Peddler"] = new("Human Rogue", 2, 2, "{1}{R}", 1, 1, [new("Outlaws of Thunder Junction", "121")]),
        ["Fissure Wizard"] = new("Goblin Wizard", 2, 1, "{1}{R}", 1, 1,
            [new("Zendikar Rising", "140"), new("Foundations Jumpstart", "549", true)]),
        ["Immersturm Raider"] = new("Demon Berserker", 2, 1, "{1}{R}", 1, 1,
            [new("Kaldheim", "141"), new("Jumpstart 2022", "556")]),
        ["Keldon Raider"] = new("Human Warrior", 4, 3, "{2}{R}{R}", 2, 2,
            [new("Dominaria", "135"), new("Core Set 2020", "146"), new("Jumpstart 2022", "563"),
                new("Foundations Jumpstart", "570", true)]),
        [Racketeer] = new("Lizard Rogue", 2, 1, "{2}{R}", 2, 1, [new("Return to Ravnica", "112")]),
    };

    internal static bool Knows(string name) => Programs.ContainsKey(name);
    private static string Id(string name, string set) => XmageCard.Slug(name) + "|" + XmageCard.Slug(set);
    private static Program? MatchRow(XmageCard card) => Programs.TryGetValue(card.Name, out var program) && card.Loyalty is null
        && card.Power == program.Power.ToString(CultureInfo.InvariantCulture)
        && card.Toughness == program.Toughness.ToString(CultureInfo.InvariantCulture)
        && card.Types is [MagicCardTypes.Creature, var subtype]
        && (subtype == program.Subtype || card.Name == Racketeer && subtype == "Viashino Rogue")
        && program.MatchesPrinting(card.Name, card.Id, card.SetName, card.CollectorNumber, card.ManaCost, card.OracleText) ? program : null;

    // The complete pinned Racketeer printing uses the old Viashino subtype. Keep the raw row unchanged.
    internal static IReadOnlyList<string> ReadTypes(XmageCard card, IReadOnlyList<string> types) =>
        card.Name == Racketeer && MatchRow(card) is { } program ? [MagicCardTypes.Creature, program.Subtype] : types;

    internal static OracleInterpreter.Result Read(XmageCard card) => MatchRow(card) is not null
        ? new([new TriggeredAbility(card.Id + Suffix, card.Name, TriggerType.OnEnterBattlefield, [], [],
            [new EntryRummageEffect(), new DrawCardsEffect(1)], card.OracleText)], [], []) : new([], [card.OracleText], []);

    private static Program? Match(CardDefinition card) => Programs.TryGetValue(card.Name, out var program)
        && card.OracleText == card.RulesText && card.Keywords.Count == 0 && card.ManaValue == program.Generic
        && card.Stats is { Power: var power, Toughness: var toughness, Extra.Count: 0 }
        && power == program.Power && toughness == program.Toughness
        && card.Types is [MagicCardTypes.Creature, var subtype] && subtype == program.Subtype
        && program.MatchesPrinting(card.Name, card.Id, card.SetCode, card.CollectorNumber, card.PrintedManaCost, card.OracleText)
        ? program : null;

    internal static string? Source(ICardAbility? ability) => ability is TriggeredAbility
        { Trigger: TriggerType.OnEnterBattlefield, NeedsOnBattlefield: true, Step: "", Costs.Count: 0,
            Targets.Count: 0, Conditions.Count: 0, Effects: [EntryRummageEffect, DrawCardsEffect { Value: StaticValue { Value: 1 }, Who: null }] }
        && Programs.TryGetValue(ability.Name, out var program)
        && program.Printings.Any(p => ability.Id == Id(ability.Name, p.Set) + Suffix && ability.Text == program.Text(ability.Name, p))
        ? ability.Id[..^Suffix.Length] : null;

    internal static bool Supports(CardDefinition card, TriggeredAbility ability) => Source(ability) == card.Id
        && Match(card) is not null && ability.Text == card.OracleText && ability.Name == card.Name;

    internal static bool Accept(MagicCardPool pool, CardDefinition card) => Match(card) is { } program
        && pool.GetManaCost(card) is { } cost && cost.Value == program.Generic && MatchesColors(cost, program.Red)
        && pool.CostsEntryOf(card.Id) is [MagicManaCost legacy] && MatchesColors(legacy.Cost, program.Red)
        && legacy.Cost.Value == Math.Max(0, program.Generic - program.Red)
        && pool.GetTargetSpecs(card).Count == 0 && pool.TargetsEntryOf(card.Id).Count == 0
        && MagicCardPool.StaticEffectsOf(card).Count == 0 && pool.SpellEntryOf(card.Id) is null
        && pool.GetAbilities(card) is [TriggeredAbility entry] && Supports(card, entry);

    private static bool MatchesColors(MagicMana.ManaCost mana, int count) =>
        mana.Colors.Count == count && mana.Colors.All(color => color == MagicColors.Red);
}

internal sealed class EntryRummageEffect : EffectComponent
{
    public override string Id => "entry-rummage-discard:1";
    public override string Describe() => "you may discard a card";

    public override void Resolve(EffectContext context)
    {
        var player = context.Controller;
        var options = EntryRummageRequest.Options(context.State, player);
        if (options.Length == 0) return;
        var id = context.Runtime.NewDecisionId();
        context.Resolution.SuspendForDecision(id);
        context.Runtime.CreateDecision(new DecisionRequest(id, player, DecisionKind.ChooseCard,
            EntryRummageRequest.Prompt, options, 0, 1, EntryRummageRequest.Key(context.Resolution.Id))
            { MoveToZone = ZoneId.Of(ZoneKind.Graveyard, player) });
    }
}

internal static class EntryRummageRequest
{
    private const string Prefix = "magic.entry-rummage:";
    internal const string Prompt = "You may discard a card. If you do, draw a card.";
    internal static string Key(AbilityInstanceId resolution) => FormattableString.Invariant($"{Prefix}{resolution.Value}");
    internal static bool IsChoice(string? key, string? prompt) => key?.StartsWith(Prefix, StringComparison.Ordinal) == true || prompt == Prompt;
    internal static DecisionOption Option(CardInstanceId id, string name) => new(id.Value.ToString(CultureInfo.InvariantCulture), name, id);
    internal static DecisionOption[] Options(MatchState state, PlayerId player)
    {
        var hand = ZoneId.Of(ZoneKind.Hand, player);
        return state.Zone(hand).Order.Where(id => state.Cards.TryGet(id) is { IsToken: false } card && card.Zone == hand && card.Owner == player)
            .Select(id => Option(id, state.Cards.GetDefinition(id).Name)).ToArray();
    }

    internal static bool IsContinuation(StackEntry entry, DecisionRequest request) => entry is { Kind: StackItemKind.TriggeredAbility, Countered: false }
        && EntryRummageRecipe.Source(entry.Resolution.Ability) is not null && entry.Controller == request.Player
        && entry.Resolution.SuspendedDecision == request.Id && request.AbilityId == Key(entry.Resolution.Id)
        && request.Kind == DecisionKind.ChooseCard && request.Prompt == Prompt && request.MinSelections == 0 && request.MaxSelections == 1
        && !request.RequiresOrdering && !request.TapOnArrival && request.MoveToZone == ZoneId.Of(ZoneKind.Graveyard, request.Player);

    internal static DecisionValidation Validate(MatchState state, DecisionRequest request, DecisionAnswer answer)
    {
        var validation = DecisionValidator.Validate(request, answer);
        if (!validation.Success) return validation;
        return state.Stack.LastOrDefault() is { } entry && IsContinuation(entry, request)
            && state.TryGetPlayer(request.Player, out var player) && !player.HasLost
            && request.Options.Count > 0 && request.Options.SequenceEqual(Options(state, request.Player))
            ? DecisionValidation.Ok : DecisionValidation.Fail("The optional discard is no longer bound to the resolving ability and hand.");
    }
}
