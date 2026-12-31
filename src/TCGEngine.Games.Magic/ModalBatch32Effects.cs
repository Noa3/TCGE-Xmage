// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using System.Globalization;
using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>Target specs named by the batch 32 modal modes.</summary>
internal static class ModalBatch32Targets
{
    internal static readonly TargetSpec Planeswalker = new("target planeswalker",
        (state, _, id) => state.Cards.TryGet(id) is { Zone.Kind: ZoneKind.Battlefield }
            && MagicRules.HasCurrentType(state, id, MagicCardTypes.Planeswalker));
}

/// <summary>Tokens named by batch 32 modal modes.</summary>
internal static class ModalBatch32Tokens
{
    internal static readonly TokenDefinitionSpec WhiteWarrior =
        TokenDefinitionReader.Read("create a 1/1 white Warrior creature token.")!;
}

/// <summary>"Put two 1/1 white Warrior creature tokens onto the battlefield. They gain first strike until end of turn." (Mardu Charm).</summary>
internal sealed class CreateWhiteWarriorTokensWithFirstStrikeEffect : EffectComponent, IDeclaresCardDependency
{
    public IEnumerable<string> DefinitionIds { get { yield return ModalBatch32Tokens.WhiteWarrior.DefinitionId; } }

    public override string Id => "create-two-white-warrior-tokens-first-strike";
    public override string Describe() =>
        "put two 1/1 white Warrior creature tokens onto the battlefield; they gain first strike until end of turn";

    public override void Resolve(EffectContext context)
    {
        for (var i = 0; i < 2; i++)
        {
            var token = context.Runtime.CreateToken(ModalBatch32Tokens.WhiteWarrior.DefinitionId, context.Controller, ZoneId.Battlefield);
            GrantKeywordUntilEndOfTurnEffect.TryGrant(token, MagicKeywords.FirstStrike, context.State.TurnNumber);
        }
        context.Log("Put two 1/1 white Warrior creature tokens onto the battlefield with first strike until end of turn.");
    }
}

/// <summary>"Tap up to three target creatures. Put a stun counter on one of them." (Aerith Rescue Mission).</summary>
internal sealed class PutStunCounterOnOneOfTargetsEffect : ResolutionChoiceEffect
{
    public override string Id => "put-stun-counter-on-one-of-targets";
    public override string Describe() => "put a stun counter on one of the targeted creatures";
    internal override bool AutoSingle => true;
    internal override string Prompt(MatchState state, PlayerId controller) =>
        "Put a stun counter on one of the targeted creatures.";

    internal override DecisionOption[] Options(MatchState state, PlayerId controller, CardInstanceId source) => [];

    internal override DecisionOption[] Options(MatchState state, AbilityResolution resolution, PlayerId chooser) =>
        [.. resolution.Targets
            .Where(id => state.Cards.TryGet(id) is { Zone.Kind: ZoneKind.Battlefield })
            .Distinct()
            .OrderBy(id => id.Value)
            .Select(id => new DecisionOption($"card:{id.Value.ToString(CultureInfo.InvariantCulture)}",
                state.Cards.GetDefinition(id).Name, id))];

    internal override void Apply(MatchState state, IEffectRuntime runtime, PlayerId controller, IReadOnlyList<string> selected)
    {
        if (selected is not [var chosen]) return;
        var card = CardOf(chosen);
        if (state.Cards.TryGet(card) is not { Zone.Kind: ZoneKind.Battlefield }) return;
        runtime.AddCounter(card, MagicRules.StunCounter, 1);
        runtime.Log($"Put a stun counter on {state.Cards.GetDefinition(card).Name}.");
    }

    internal override IEnumerable<(CardInstanceId Card, ZoneKind To)> HeldMoves(MatchState state, PlayerId controller,
        IReadOnlyList<string> selected) => [];

    internal override void NoOptions(EffectContext context) =>
        context.Log("None of the targeted creatures is still on the battlefield.");
}

/// <summary>"Put any number of cards from your hand on the bottom of your library, then draw that many cards plus one." (Into the Fire).</summary>
internal sealed class PutAnyNumberFromHandOnBottomThenDrawPlusOneEffect : ResolutionChoiceEffect
{
    public override string Id => "put-any-number-hand-bottom-draw-plus-one";
    public override string Describe() =>
        "put any number of cards from your hand on the bottom of your library, then draw that many cards plus one";

    internal override string Prompt(MatchState state, PlayerId controller) =>
        "Choose any number of cards from your hand to put on the bottom of your library.";

    internal override int MinSelections(int options) => 0;
    internal override int MaxSelections(int options) => options;

    internal override DecisionOption[] Options(MatchState state, PlayerId controller, CardInstanceId source) =>
        [.. state.Zone(ZoneId.Of(ZoneKind.Hand, controller)).Order
            .Select(id => new DecisionOption($"card:{id.Value.ToString(CultureInfo.InvariantCulture)}",
                state.Cards.GetDefinition(id).Name, id))];

    internal override void Apply(MatchState state, IEffectRuntime runtime, PlayerId controller, IReadOnlyList<string> selected)
    {
        var moved = 0;
        foreach (var option in selected)
        {
            var card = CardOf(option);
            if (state.Cards.TryGet(card) is not { Zone.Kind: ZoneKind.Hand } held || held.Controller != controller) continue;
            runtime.MoveCard(card, ZoneId.Of(ZoneKind.Library, controller));
            moved++;
        }
        runtime.DrawCard(controller, moved + 1);
        runtime.Log($"{controller} put {moved} card(s) from their hand on the bottom of their library and draws {moved + 1} card(s).");
    }

    internal override IEnumerable<(CardInstanceId Card, ZoneKind To)> HeldMoves(MatchState state, PlayerId controller,
        IReadOnlyList<string> selected) =>
        selected.Select(option => (CardOf(option), ZoneKind.Library));

    internal override void NoOptions(EffectContext context)
    {
        context.Runtime.DrawCard(context.Controller, 1);
        context.Log($"{context.Controller} draws 1 card.");
    }
}

/// <summary>
/// "Target opponent sacrifices a creature or planeswalker they control with the highest mana value among
/// creatures and planeswalkers they control." (Riveteers Charm).
/// </summary>
internal sealed class TargetOpponentSacrificesHighestManaValueCreatureOrPlaneswalkerEffect : ResolutionChoiceEffect
{
    public override string Id => "target-opponent-sacrifices-highest-mana-value-creature-or-planeswalker";
    public override string Describe() =>
        "target opponent sacrifices a creature or planeswalker they control with the highest mana value among creatures and planeswalkers they control";
    internal override bool AutoSingle => true;
    internal override PlayerId? ChooserOf(AbilityResolution resolution) =>
        resolution.PlayerTargets is [var target, ..] ? target : null;

    internal override string Prompt(MatchState state, PlayerId controller) =>
        "Choose a creature or planeswalker with the highest mana value to sacrifice.";

    internal override DecisionOption[] Options(MatchState state, PlayerId controller, CardInstanceId source) => [];

    internal override DecisionOption[] Options(MatchState state, AbilityResolution resolution, PlayerId chooser)
    {
        if (resolution.PlayerTargets is not [var target] || !state.TryGetPlayer(target, out var player) || player.HasLost)
            return [];
        var candidates = state.Battlefields
            .Where(card => card.Controller == target
                && (MagicRules.HasCurrentType(state, card.Id, MagicCardTypes.Creature)
                    || MagicRules.HasCurrentType(state, card.Id, MagicCardTypes.Planeswalker)))
            .OrderBy(card => card.Id.Value)
            .ToArray();
        if (candidates.Length == 0) return [];
        var highest = candidates.Max(card => MagicPermanentManaValue.Of(state, card));
        return [.. candidates.Where(card => MagicPermanentManaValue.Of(state, card) == highest)
            .Select(card => new DecisionOption($"card:{card.Id.Value.ToString(CultureInfo.InvariantCulture)}",
                state.Cards.GetDefinition(card.Id).Name, card.Id))];
    }

    internal override void Apply(MatchState state, IEffectRuntime runtime, PlayerId controller, IReadOnlyList<string> selected)
    {
        if (selected is not [var chosen]) return;
        var card = CardOf(chosen);
        if (state.Cards.TryGet(card) is not { Zone.Kind: ZoneKind.Battlefield } permanent
            || permanent.Controller != controller) return;
        Sacrifices.One(runtime, card);
    }

    internal override IEnumerable<(CardInstanceId Card, ZoneKind To)> HeldMoves(MatchState state, PlayerId controller,
        IReadOnlyList<string> selected) =>
        selected is [var chosen] ? [(CardOf(chosen), ZoneKind.Graveyard)] : [];

    internal override void NoOptions(EffectContext context) =>
        context.Log("The targeted opponent controls no creature or planeswalker to sacrifice.");
}

/// <summary>
/// "Target opponent reveals their hand. You may choose a creature, enchantment, or planeswalker card from
/// it. That player discards that card." (Extract the Truth).
/// </summary>
internal sealed class OptionalHandPickDiscardEffect(HandPickFilter filter) : ResolutionChoiceEffect
{
    public HandPickFilter Filter { get; } = filter;
    public override string Id => "optional-hand-pick-discard:" + Filter;
    public override string Describe() => "target opponent reveals their hand; you may choose "
        + HandPickDiscardRequest.CardPhrase(Filter) + " from it; that player discards it";

    internal override string Prompt(MatchState state, PlayerId controller) =>
        "You may choose " + HandPickDiscardRequest.CardPhrase(Filter) + " from the revealed hand. That player discards it.";

    internal override DecisionOption[] Options(MatchState state, PlayerId controller, CardInstanceId source) => [];

    internal override DecisionOption[] Options(MatchState state, AbilityResolution resolution, PlayerId chooser)
    {
        if (resolution.PlayerTargets is not [var target] || !state.TryGetPlayer(target, out var player) || player.HasLost) return [];
        var eligible = HandPickDiscardRequest.HandOf(state, target)
            .Where(id => HandPickDiscardRequest.IsEligible(state.Cards.GetDefinition(id), Filter))
            .Select(id => new DecisionOption($"card:{id.Value.ToString(CultureInfo.InvariantCulture)}",
                state.Cards.GetDefinition(id).Name, id))
            .ToList();
        if (eligible.Count == 0) return [];
        eligible.Add(new DecisionOption(DecisionOptions.Decline, "Do not choose a card"));
        return [.. eligible];
    }

    public override void Resolve(EffectContext context)
    {
        if (context.Resolution.PlayerTargets is [var target] && context.State.TryGetPlayer(target, out var player)
            && !player.HasLost)
        {
            var hand = HandPickDiscardRequest.HandOf(context.State, target);
            context.Log($"{target} reveals their hand: "
                + (hand.Count == 0 ? "no cards" : string.Join(", ", hand.Select(id => context.State.Cards.GetDefinition(id).Name))) + ".");
        }
        base.Resolve(context);
    }

    internal override void Apply(MatchState state, IEffectRuntime runtime, PlayerId controller, IReadOnlyList<string> selected)
    {
        if (selected is not [var chosen] || chosen == DecisionOptions.Decline) return;
        var card = CardOf(chosen);
        if (state.Cards.TryGet(card) is not { Zone.Kind: ZoneKind.Hand }) return;
        runtime.DiscardCardsTogether([card]);
    }

    internal override IEnumerable<(CardInstanceId Card, ZoneKind To)> HeldMoves(MatchState state, PlayerId controller,
        IReadOnlyList<string> selected) =>
        selected is [var chosen] && chosen != DecisionOptions.Decline ? [(CardOf(chosen), ZoneKind.Graveyard)] : [];

    internal override void NoOptions(EffectContext context) => context.Log("There is no card to choose.");
}

/// <summary>"Exile any number of target players' graveyards." (Thraben Charm).</summary>
internal sealed class AnyNumberPlayerTargetsSpec : ITargetSpec
{
    public string Describe() => "any number of target players";
    public IReadOnlyList<CardInstanceId> GetLegalTargets(MatchState state, PlayerId chooser) => [];
}

internal sealed class ExileTargetPlayersGraveyardsEffect : EffectComponent
{
    public override string Id => "exile-target-players-graveyards";
    public override string Describe() => "exile any number of target players' graveyards";

    public override void Resolve(EffectContext context)
    {
        foreach (var player in context.Resolution.PlayerTargets.Distinct().ToArray())
        {
            if (context.State.TryGetPlayer(player, out var target) && !target.HasLost)
                context.Runtime.ExileGraveyardTogether(player);
        }
        if (context.Resolution.PlayerTargets.Count > 0)
            context.Log($"Exiled the graveyard(s) of {context.Resolution.PlayerTargets.Count} player(s).");
    }
}

internal enum HandPickExileMode { None, LinkOnLeaveTrigger, UntilSourceLeavesToHand }

/// <summary>
/// "Target opponent reveals their hand. You choose a nonland card from it. Exile that card." (Doomfall,
/// Sin Collector, Mind Maggot). The linked modes record the exiled card on the battlefield source for
/// its leaves-the-battlefield return (Brain Maggot, Tidehollow Sculler).
/// </summary>
internal sealed class HandPickExileEffect(HandPickFilter filter, HandPickExileMode mode = HandPickExileMode.None)
    : ResolutionChoiceEffect
{
    private CardInstanceId _source = CardInstanceId.None;
    public HandPickFilter Filter { get; } = filter;
    public HandPickExileMode Mode { get; } = mode;
    public override string Id => "hand-pick-exile:" + Filter + (Mode == HandPickExileMode.None ? "" : ":" + Mode);
    public override string Describe() => "target opponent reveals their hand; you choose "
        + HandPickDiscardRequest.CardPhrase(Filter) + " from it; exile it";
    internal override bool AutoSingle => true;
    internal override string Prompt(MatchState state, PlayerId controller) =>
        "Choose " + HandPickDiscardRequest.CardPhrase(Filter) + " from the revealed hand. Exile it.";

    internal override DecisionOption[] Options(MatchState state, PlayerId controller, CardInstanceId source) => [];

    private static PlayerId? TargetOf(MatchState state, AbilityResolution resolution) =>
        resolution.PlayerTargets is { Count: > 0 } players && state.TryGetPlayer(players[^1], out var target) && !target.HasLost
            ? players[^1] : null;

    internal override DecisionOption[] Options(MatchState state, AbilityResolution resolution, PlayerId chooser) =>
        TargetOf(state, resolution) is not { } target ? []
            : [.. HandPickDiscardRequest.HandOf(state, target)
                .Where(id => HandPickDiscardRequest.IsEligible(state.Cards.GetDefinition(id), Filter))
                .Select(id => new DecisionOption($"card:{id.Value.ToString(CultureInfo.InvariantCulture)}",
                    state.Cards.GetDefinition(id).Name, id))];

    public override void Resolve(EffectContext context)
    {
        _source = context.Resolution.Source;
        if (TargetOf(context.State, context.Resolution) is not { } target)
        {
            context.Log("The targeted player is no longer in the game.");
            return;
        }
        var hand = HandPickDiscardRequest.HandOf(context.State, target);
        context.Log($"{target} reveals their hand: "
            + (hand.Count == 0 ? "no cards" : string.Join(", ", hand.Select(id => context.State.Cards.GetDefinition(id).Name))) + ".");
        base.Resolve(context);
    }

    internal override void Apply(MatchState state, IEffectRuntime runtime, PlayerId controller, IReadOnlyList<string> selected)
    {
        if (selected is not [var chosen]) return;
        var card = CardOf(chosen);
        if (state.Cards.TryGet(card) is not { Zone.Kind: ZoneKind.Hand }) return;
        runtime.ExileCardsTogether([card]);
        if (state.Cards.TryGet(card) is not { Zone.Kind: ZoneKind.Exile } exiled) return;
        if (Mode == HandPickExileMode.LinkOnLeaveTrigger)
            LinkedExile.RecordFromSource(state, _source, card);
        else if (Mode == HandPickExileMode.UntilSourceLeavesToHand)
            HandExileUntilLeave.Record(state, _source, exiled);
    }

    internal override IEnumerable<(CardInstanceId Card, ZoneKind To)> HeldMoves(MatchState state, PlayerId controller,
        IReadOnlyList<string> selected) =>
        selected is [var chosen] ? [(CardOf(chosen), ZoneKind.Exile)] : [];

    internal override void NoOptions(EffectContext context) => context.Log("There is no card to choose.");
}
