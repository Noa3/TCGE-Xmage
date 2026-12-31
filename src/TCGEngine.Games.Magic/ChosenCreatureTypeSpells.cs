// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using System.Globalization;
using System.Text.RegularExpressions;
using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>
/// Spells whose players choose a creature type while they resolve (CR 608.2d), then act on that type:
/// Haunting Voyage ("Choose a creature type. Return up to two creature cards of that type from your graveyard to the
/// battlefield. If this spell was foretold, return all creature cards of that type from your graveyard to the battlefield
/// instead."), Patriarch's Bidding ("Each player chooses a creature type. Each player returns all creature cards of a type
/// chosen this way from their graveyard to the battlefield.") and Kindred Summons ("Choose a creature type. Reveal cards from
/// the top of your library until you reveal X creature cards of the chosen type, where X is the number of creatures you
/// control of the chosen type. Put those cards onto the battlefield, then shuffle the rest of the revealed cards into your
/// library."). Each choice is its own instruction of the printed program, so a restored match finds it again; the chosen type
/// is kept on the spell's card for this resolution only.
/// </summary>
internal static partial class ChosenCreatureTypeSpells
{
    internal const string MarkerPrefix = "magic.spell-chosen-type:";

    [GeneratedRegex(@"\AChoose a creature type\. Return up to two creature cards of that type from your graveyard to the battlefield\. If this spell was foretold, return all creature cards of that type from your graveyard to the battlefield instead\.\z", RegexOptions.CultureInvariant)]
    private static partial Regex HauntingVoyage();

    [GeneratedRegex(@"\AEach player chooses a creature type\. Each player returns all creature cards of a type chosen this way from their graveyard to the battlefield\.\z", RegexOptions.CultureInvariant)]
    private static partial Regex PatriarchsBidding();

    // The catalogue's Kindred Summons rows carry two misprints ("the top card card", "place them"); both wordings are read.
    [GeneratedRegex(@"\AChoose a creature type\. Reveal (?:cards from the top of your library|the top card card of your library) until you reveal X (?:creature cards of the chosen type, where X is the number of creatures you control of that type\. Put those cards onto the battlefield, then shuffle the rest of the revealed cards into your library|creatures of the chosen type, where X is the number of creatures you control of the chosen type, and place them onto the battlefield\. Shuffle the other revealed cards into your library)\.\z", RegexOptions.CultureInvariant)]
    private static partial Regex KindredSummons();

    /// <summary>The most seats a match holds; one choice instruction per possible seat (unused ones ask nobody).</summary>
    internal const int MaximumSeats = 8;

    internal static IEffect[]? Read(string text)
    {
        text = text.Trim();
        // "If this spell was foretold" is read from the cast (Foretell); the Foretell field itself may already be split off.
        if (HauntingVoyage().IsMatch(text))
            return [new ChooseSpellCreatureTypeEffect(0, TypeRanking.OwnGraveyardCreatures), new ReturnCreaturesOfChosenTypeEffect()];
        if (PatriarchsBidding().IsMatch(text))
            return [.. Enumerable.Range(0, MaximumSeats).Select(seat => new ChooseSpellCreatureTypeEffect(seat, TypeRanking.OwnGraveyardCreatures, eachPlayer: true)),
                new EachPlayerReturnsChosenTypesEffect()];
        if (KindredSummons().IsMatch(text))
            return [new ChooseSpellCreatureTypeEffect(0, TypeRanking.ControlledCreatures), new RevealUntilChosenTypeEffect()];
        return null;
    }

    internal static string MarkerKind(AbilityResolution resolution, PlayerId player) =>
        string.Create(CultureInfo.InvariantCulture, $"{MarkerPrefix}{resolution.Id.Value}:{player.Value}");

    /// <summary>The type <paramref name="player"/> chose for this resolution, if any.</summary>
    internal static string? ChosenBy(MatchState state, AbilityResolution resolution, PlayerId player) =>
        state.Cards.TryGet(resolution.Source) is { } card
            ? card.TurnBound.Where(effect => effect.Kind == MarkerKind(resolution, player)).Select(effect => effect.Keyword).FirstOrDefault() : null;

    internal static void Forget(MatchState state, AbilityResolution resolution)
    {
        if (state.Cards.TryGet(resolution.Source) is { } card)
            card.TurnBound.RemoveAll(effect => effect.Kind.StartsWith(
                string.Create(CultureInfo.InvariantCulture, $"{MarkerPrefix}{resolution.Id.Value}:"), StringComparison.Ordinal));
    }

    /// <summary>A card of the creature type, by its printed type line (in a graveyard or library, CR 109.3; changeling, CR 702.73a).</summary>
    internal static bool IsCreatureCardOf(CardDefinition definition, string type) =>
        definition.HasType(MagicCardTypes.Creature)
        && (definition.HasKeyword(MagicKeywords.Changeling)
            || definition.Types.Any(line => line.Split(' ', StringSplitOptions.RemoveEmptyEntries).Contains(type, StringComparer.OrdinalIgnoreCase)));

    /// <summary>Players in APNAP order from the active player (CR 101.4), lost players included so positions stay fixed.</summary>
    internal static IReadOnlyList<PlayerId> ApnapOrder(MatchState state)
    {
        var order = state.TurnOrder.ToList();
        var start = Math.Max(0, order.IndexOf(state.ActivePlayer));
        return [.. order.Skip(start), .. order.Take(start)];
    }

    /// <summary>Puts cards from graveyards onto the battlefield together, each under its owner's control.</summary>
    internal static void ReturnTogether(EffectContext context, IReadOnlyList<CardInstanceId> cards)
    {
        if (cards.Count == 0) return;
        foreach (var id in cards) context.State.Cards.Get(id).Controller = context.State.Cards.Get(id).Owner;
        context.Runtime.MoveCardsToBattlefieldTogether(cards);
    }
}

internal enum TypeRanking { OwnGraveyardCreatures, ControlledCreatures }

/// <summary>
/// "Choose a creature type." for one player of the resolving spell: seat 0 is the spell's controller for "Choose", and the
/// n-th player in APNAP order for "Each player chooses" (Patriarch's Bidding). Every creature type is offered (CR 205.3m);
/// the types that matter most to the chooser come first, so an answering bot takes the useful one.
/// </summary>
internal sealed class ChooseSpellCreatureTypeEffect(int seat, TypeRanking ranking, bool eachPlayer = false) : ResolutionChoiceEffect
{
    internal int Seat { get; } = seat;
    internal TypeRanking Ranking { get; } = ranking;
    internal bool EachPlayer { get; } = eachPlayer;

    public override string Id => string.Create(CultureInfo.InvariantCulture, $"spell-choose-creature-type:{(EachPlayer ? "each" : "you")}:{Seat}:{Ranking}");
    public override string Describe() => "choose a creature type";
    internal override DecisionKind Kind => DecisionKind.ChooseOne;
    internal override string Prompt(MatchState state, PlayerId controller) => "Choose a creature type.";

    internal override PlayerId? ChooserOf(MatchState state, AbilityResolution resolution)
    {
        if (!EachPlayer) return resolution.Controller;
        var order = ChosenCreatureTypeSpells.ApnapOrder(state);
        return Seat < order.Count && state.TryGetPlayer(order[Seat], out var player) && !player.HasLost ? order[Seat] : null;
    }

    internal override DecisionOption[] Options(MatchState state, PlayerId controller, CardInstanceId source)
    {
        IEnumerable<string> counted = Ranking == TypeRanking.ControlledCreatures
            ? state.Battlefields.Where(card => card.Controller == controller && MagicRules.HasCurrentType(state, card.Id, MagicCardTypes.Creature))
                .SelectMany(card => MagicRules.CurrentSubtypesAmong(state, card.Id, CreatureTypes.All))
            : state.Zone(ZoneId.Of(ZoneKind.Graveyard, controller)).Order.Select(state.Cards.GetDefinition)
                .SelectMany(definition => CreatureTypes.All.Where(type => ChosenCreatureTypeSpells.IsCreatureCardOf(definition, type)));
        var counts = counted.GroupBy(type => type, StringComparer.Ordinal).ToDictionary(group => group.Key, group => group.Count(), StringComparer.Ordinal);
        return [.. CreatureTypes.All.OrderByDescending(type => counts.GetValueOrDefault(type)).ThenBy(type => type, StringComparer.Ordinal)
            .Select(type => new DecisionOption(type, type))];
    }

    internal override void Apply(MatchState state, IEffectRuntime runtime, PlayerId controller, IReadOnlyList<string> selected)
    {
        if (selected is [var type]) runtime.Log($"{controller} chooses {type}.");
    }

    internal override IReadOnlyList<IEffect> FollowUp(IReadOnlyList<string> selected) =>
        selected is [var type] && CreatureTypes.All.Contains(type, StringComparer.Ordinal) ? [new RememberSpellCreatureTypeEffect(Seat, type)] : [];
}

/// <summary>Keeps the type a player chose on the resolving spell's card (read by the instruction after the choices).</summary>
internal sealed class RememberSpellCreatureTypeEffect(int seat, string type) : EffectComponent
{
    internal int Seat { get; } = seat;
    internal string Type { get; } = type;
    public override string Id => string.Create(CultureInfo.InvariantCulture, $"spell-remember-creature-type:{Seat}:{Type}");
    public override string Describe() => $"remember {Type}";

    public override void Resolve(EffectContext context)
    {
        var chooser = context.Resolution.Ability.Effects.OfType<ChooseSpellCreatureTypeEffect>().FirstOrDefault(choice => choice.Seat == Seat)
            ?.ChooserOf(context.State, context.Resolution);
        if (chooser is not { } player || context.State.Cards.TryGet(context.Resolution.Source) is not { } card) return;
        var kind = ChosenCreatureTypeSpells.MarkerKind(context.Resolution, player);
        card.TurnBound.RemoveAll(effect => effect.Kind == kind);
        card.TurnBound.Add(new TurnBoundEffect(kind, Type, context.State.TurnNumber));
    }
}

/// <summary>
/// Haunting Voyage's return: up to two creature cards of the chosen type from your graveyard (a choice), or, if the spell was
/// foretold (cast from exile with foretell, CR 702.143), all of them. The cards enter together under your control.
/// </summary>
internal sealed class ReturnCreaturesOfChosenTypeEffect : ResolutionChoiceEffect
{
    public override string Id => "return-creatures-of-chosen-type:2:foretold-all";
    public override string Describe() =>
        "return up to two creature cards of the chosen type from your graveyard to the battlefield (all of them if this spell was foretold)";
    internal override string Prompt(MatchState state, PlayerId controller) => PromptText;
    internal const string PromptText = "Choose up to two creature cards of the chosen type in your graveyard to return to the battlefield.";
    internal override int MinSelections(int options) => 0;
    internal override int MaxSelections(int options) => Math.Min(2, options);

    private static CardInstanceId[] Candidates(MatchState state, AbilityResolution resolution) =>
        ChosenCreatureTypeSpells.ChosenBy(state, resolution, resolution.Controller) is { } type
            ? [.. state.Zone(ZoneId.Of(ZoneKind.Graveyard, resolution.Controller)).Order
                .Where(id => ChosenCreatureTypeSpells.IsCreatureCardOf(state.Cards.GetDefinition(id), type))]
            : [];

    internal override DecisionOption[] Options(MatchState state, AbilityResolution resolution, PlayerId chooser) =>
        Foretell.IsChosen(resolution.ChosenModes) ? []
            : [.. Candidates(state, resolution).Select(id => new DecisionOption($"card:{id.Value}", state.Cards.GetDefinition(id).Name, id))];

    internal override DecisionOption[] Options(MatchState state, PlayerId controller, CardInstanceId source) => [];

    // Selected ids are kept until the follow-up, which knows the resolution and re-checks each card.
    internal override void Apply(MatchState state, IEffectRuntime runtime, PlayerId controller, IReadOnlyList<string> selected) { }

    internal override IReadOnlyList<IEffect> FollowUp(IReadOnlyList<string> selected) =>
        [new ReturnChosenCardsOfChosenTypeEffect([.. selected.Distinct(StringComparer.Ordinal).Take(2)])];

    internal override void NoOptions(EffectContext context)
    {
        // Foretold: no question, every card of the type; otherwise there was nothing to choose.
        if (Foretell.IsChosen(context.Resolution.ChosenModes))
            ChosenCreatureTypeSpells.ReturnTogether(context, Candidates(context.State, context.Resolution));
        ChosenCreatureTypeSpells.Forget(context.State, context.Resolution);
    }
}

internal sealed class ReturnChosenCardsOfChosenTypeEffect(IReadOnlyList<string> selected) : EffectComponent
{
    internal IReadOnlyList<string> Selected { get; } = selected;
    public override string Id => "return-chosen-cards-of-chosen-type:" + string.Join(",", Selected);
    public override string Describe() => "return the chosen creature cards to the battlefield";

    public override void Resolve(EffectContext context)
    {
        var type = ChosenCreatureTypeSpells.ChosenBy(context.State, context.Resolution, context.Controller);
        var cards = Selected.Select(ResolutionChoiceEffect.CardOf).Distinct()
            .Where(id => type is not null && context.State.Cards.TryGet(id) is { } card && card.Zone == ZoneId.Of(ZoneKind.Graveyard, context.Controller)
                && ChosenCreatureTypeSpells.IsCreatureCardOf(context.State.Cards.GetDefinition(id), type)).ToArray();
        ChosenCreatureTypeSpells.ReturnTogether(context, cards);
        ChosenCreatureTypeSpells.Forget(context.State, context.Resolution);
    }
}

/// <summary>Patriarch's Bidding: each player returns all creature cards of any type chosen this way, together (CR 608.2c).</summary>
internal sealed class EachPlayerReturnsChosenTypesEffect : EffectComponent
{
    public override string Id => "each-player-returns-chosen-types";
    public override string Describe() => "each player returns all creature cards of a type chosen this way from their graveyard to the battlefield";

    public override void Resolve(EffectContext context)
    {
        var types = ChosenCreatureTypeSpells.ApnapOrder(context.State)
            .Select(player => ChosenCreatureTypeSpells.ChosenBy(context.State, context.Resolution, player))
            .OfType<string>().Distinct(StringComparer.Ordinal).ToArray();
        var cards = ChosenCreatureTypeSpells.ApnapOrder(context.State)
            .Where(player => context.State.TryGetPlayer(player, out var seat) && !seat.HasLost)
            .SelectMany(player => context.State.Zone(ZoneId.Of(ZoneKind.Graveyard, player)).Order)
            .Where(id => types.Any(type => ChosenCreatureTypeSpells.IsCreatureCardOf(context.State.Cards.GetDefinition(id), type))).ToArray();
        context.Log(types.Length == 0 ? "No creature type was chosen." : $"Chosen creature types: {string.Join(", ", types)}.");
        ChosenCreatureTypeSpells.ReturnTogether(context, cards);
        ChosenCreatureTypeSpells.Forget(context.State, context.Resolution);
    }
}

/// <summary>
/// Kindred Summons: X is counted as the instruction resolves, after the choice (CR 608.2h); cards are revealed one at a time
/// from the top until X creature cards of the type are revealed or the library runs out (CR 701.20); those enter together
/// under your control, the rest of the revealed cards are shuffled into the library.
/// </summary>
internal sealed class RevealUntilChosenTypeEffect : EffectComponent
{
    public override string Id => "reveal-until-chosen-type-creatures";
    public override string Describe() =>
        "reveal cards from the top of your library until you reveal X creature cards of the chosen type, where X is the number of creatures you control of that type; put those onto the battlefield and shuffle the rest into your library";

    public override void Resolve(EffectContext context)
    {
        var state = context.State;
        var type = ChosenCreatureTypeSpells.ChosenBy(state, context.Resolution, context.Controller);
        ChosenCreatureTypeSpells.Forget(state, context.Resolution);
        if (type is null) return;
        var wanted = state.Battlefields.Count(card => card.Controller == context.Controller
            && MagicRules.HasCurrentType(state, card.Id, MagicCardTypes.Creature) && MagicRules.HasCurrentSubtype(state, card.Id, type));
        var library = ZoneId.Of(ZoneKind.Library, context.Controller);
        var revealed = new List<CardInstanceId>();
        var hits = new List<CardInstanceId>();
        foreach (var id in state.Zone(library).Order.ToArray())
        {
            if (hits.Count >= wanted) break;
            revealed.Add(id);
            if (ChosenCreatureTypeSpells.IsCreatureCardOf(state.Cards.GetDefinition(id), type)) hits.Add(id);
        }
        context.Log(revealed.Count == 0
            ? $"{context.Controller} reveals no cards ({wanted} {type} creatures controlled)."
            : $"{context.Controller} reveals {string.Join(", ", revealed.Select(id => state.Cards.GetDefinition(id).Name))}.");
        ChosenCreatureTypeSpells.ReturnTogether(context, hits);
        if (revealed.Count > hits.Count) context.Runtime.Shuffle(library);
    }
}
