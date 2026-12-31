// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>
/// "Target opponent reveals their hand. You choose a nonland card from it. That player discards that card." as the last
/// instruction of a longer program or of an activated or triggered ability: the targeted player reveals their hand, its
/// controller chooses a matching card on resolution (ResolutionChoice, CR 608.2d) and that player discards it (CR 701.9a).
/// A whole spell of only this instruction keeps HandPickDiscardEffect.
/// </summary>
internal enum HandPickChoiceMove { Discard, ShuffleIntoLibrary, LibraryThirdFromTop }

internal sealed class HandPickChoiceEffect(HandPickFilter filter, bool opponentsOnly,
    HandPickChoiceMove move = HandPickChoiceMove.Discard, bool gainLifeEqualToChosenToughness = false) : ResolutionChoiceEffect
{
    internal HandPickFilter Filter { get; } = filter;
    internal bool OpponentsOnly { get; } = opponentsOnly;
    internal HandPickChoiceMove Move { get; } = move;
    internal bool GainLifeEqualToChosenToughness { get; } = gainLifeEqualToChosenToughness;

    public override string Id => "hand-pick-choice:" + Filter + (OpponentsOnly ? ":opponent" : ":player")
        + (Move switch
        {
            HandPickChoiceMove.ShuffleIntoLibrary => ":shuffle-into-library",
            HandPickChoiceMove.LibraryThirdFromTop => ":library-third-from-top",
            _ => "",
        }) + (GainLifeEqualToChosenToughness ? ":gain-toughness" : "");
    public override string Describe() => "target " + (OpponentsOnly ? "opponent" : "player") + " reveals their hand; you choose "
        + HandPickDiscardRequest.CardPhrase(Filter) + " from it"
        + (GainLifeEqualToChosenToughness ? "; you gain life equal to its toughness" : "")
        + "; that player " + MovePhrase(Move);

    internal static string MovePhrase(HandPickChoiceMove move) => move switch
    {
        HandPickChoiceMove.ShuffleIntoLibrary => "shuffles it into their library",
        HandPickChoiceMove.LibraryThirdFromTop => "puts it into their library third from the top",
        _ => "discards it",
    };

    internal override bool AutoSingle => true;

    internal override string Prompt(MatchState state, PlayerId controller) =>
        $"Choose {HandPickDiscardRequest.CardPhrase(Filter)} from the revealed hand."
        + (GainLifeEqualToChosenToughness ? " You gain life equal to its toughness, then" : "")
        + $" That player {MovePhrase(Move)}.";

    internal override DecisionOption[] Options(MatchState state, PlayerId controller, CardInstanceId source) => [];

    private static PlayerId? TargetOf(MatchState state, AbilityResolution resolution) =>
        resolution.PlayerTargets is { Count: > 0 } players && state.TryGetPlayer(players[^1], out var target) && !target.HasLost
            ? players[^1] : null;

    internal override DecisionOption[] Options(MatchState state, AbilityResolution resolution, PlayerId chooser) =>
        TargetOf(state, resolution) is not { } target ? []
            : [.. HandPickDiscardRequest.HandOf(state, target)
                .Where(id => HandPickDiscardRequest.IsEligible(state.Cards.GetDefinition(id), Filter))
                .Select(id => new DecisionOption($"card:{id.Value}", state.Cards.GetDefinition(id).Name, id))];

    public override void Resolve(EffectContext context)
    {
        if (TargetOf(context.State, context.Resolution) is not { } target)
        {
            context.Log("The targeted player is no longer in the game.");
            return;
        }
        var hand = HandPickDiscardRequest.HandOf(context.State, target);
        // Revealing is public to every player.
        context.Log($"{target} reveals their hand: "
            + (hand.Count == 0 ? "no cards" : string.Join(", ", hand.Select(card => context.State.Cards.GetDefinition(card).Name))) + ".");
        base.Resolve(context);
    }

    internal override void NoOptions(EffectContext context) => context.Log("There is no card to choose.");

    internal override void Apply(MatchState state, IEffectRuntime runtime, PlayerId controller, IReadOnlyList<string> selected)
    {
        if (selected is not [var chosen]) return;
        var card = CardOf(chosen);
        if (state.Cards.TryGet(card) is not { Zone.Kind: ZoneKind.Hand } moved) return;
        if (GainLifeEqualToChosenToughness)
        {
            var definition = state.Cards.GetDefinition(card);
            var toughness = (MagicRules.CharacteristicBase(state, moved, definition)
                ?? (definition.Stats.Power, definition.Stats.Toughness)).Toughness;
            if (toughness > 0) runtime.GainLife(controller, toughness);
        }
        var owner = moved.Owner;
        switch (Move)
        {
            case HandPickChoiceMove.ShuffleIntoLibrary:
                runtime.MoveCard(card, ZoneId.Of(ZoneKind.Library, owner));
                runtime.Shuffle(ZoneId.Of(ZoneKind.Library, owner));
                break;
            case HandPickChoiceMove.LibraryThirdFromTop:
                runtime.MoveCardToLibraryTop(card, owner);
                var library = state.Zone(ZoneId.Of(ZoneKind.Library, owner));
                var looked = library.Order.Take(3).ToArray();
                if (looked.Length > 0)
                    runtime.ReorderLibraryPrefix(owner, looked, [.. looked.Skip(1), looked[0]], []);
                break;
            default:
                runtime.DiscardCardsTogether([card]);
                break;
        }
    }

    internal override IEnumerable<(CardInstanceId Card, ZoneKind To)> HeldMoves(MatchState state, PlayerId controller,
        IReadOnlyList<string> selected) =>
        selected is [var chosen] ? [(CardOf(chosen), Move == HandPickChoiceMove.Discard ? ZoneKind.Graveyard : ZoneKind.Library)] : [];
}
