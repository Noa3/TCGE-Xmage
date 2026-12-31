// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>
/// "Each player sacrifices N creatures." Players with nothing to choose (N or fewer creatures) sacrifice everything
/// together at once; every other player gets the standard sacrifice question for exactly N creatures. Questions are
/// asked in turn order from the active player and each answer applies as it is given.
/// </summary>
/// <remarks>The questions are independent (each player's options are only their own creatures), so answering one
/// does not change another's. Triggers from the separate answers are not batched.</remarks>
internal sealed class EachPlayerSacrificeEffect(int count, bool opponentsOnly = false, string kind = "creature", bool othersOnly = false,
    bool targeted = false, bool eventPlayer = false) : EffectComponent
{
    // "that player sacrifices a creature": only the triggering event's player chooses (EventPlayer).
    internal bool EventPlayerOnly { get; } = eventPlayer;
    // "target player sacrifices a creature": only the ability's player target chooses.
    internal bool Targeted { get; } = targeted;
    internal bool OpponentsOnly { get; } = opponentsOnly;
    // "each other player": every player but the controller (teammates included).
    internal bool OthersOnly { get; } = othersOnly;
    // The permanent description each player chooses from (PermanentSubject.Read): "creature", "land", "creature or planeswalker".
    internal string Kind { get; } = kind;
    private readonly PermanentSubject.Test? _matches = kind == "creature" ? null : PermanentSubject.Read(kind);

    public override string Id => (EventPlayerOnly ? "event_player_sacrifices:" : Targeted ? "target_player_sacrifices:" : OthersOnly ? "each_other_player_sacrifices:" : OpponentsOnly ? "each_opponent_sacrifices:" : "each_player_sacrifices:")
        + Kind + ":" + count;
    public override string Describe() => (EventPlayerOnly ? "that player" : Targeted ? "target player" : OthersOnly ? "each other player" : OpponentsOnly ? "each opponent" : "each player")
        + (count == 1 ? $" sacrifices a {Kind}" : $" sacrifices {count} {Kind}s");

    private bool Matches(EffectContext ctx, CardInstance card, PlayerId player) => _matches is null
        ? MagicRules.HasCurrentType(ctx.State, card.Id, MagicCardTypes.Creature) : _matches(ctx.State, card, player);

    /// <summary>How many permanents each player sacrifices.</summary>
    internal int Count => count;

    /// <summary>
    /// The players who sacrifice, in the order they are asked (turn order from the active player), each with the permanents they
    /// choose from; a player with none is left out. <paramref name="opponents"/>: the controller's opponents (read only by
    /// "each opponent"). Resolve and the Oathbreaker planner (MagicRules.OathbreakerZoneMoves.cs) read the edict from here.
    /// </summary>
    internal IEnumerable<(PlayerId Player, CardInstance[] Permanents)> Choosers(EffectContext ctx, IReadOnlyList<PlayerId> opponents)
    {
        var order = ctx.State.TurnOrder.ToList();
        if (Targeted) order = ctx.PlayerTargetOrNull(0) is { } target ? [target.Id] : [];
        if (EventPlayerOnly) order = EventPlayer.Of(ctx) is { } witness ? [witness] : [];
        var start = order.IndexOf(ctx.State.ActivePlayer);
        if (start > 0) order = [.. order.Skip(start), .. order.Take(start)];
        foreach (var player in order)
        {
            if (ctx.State.Player(player).HasLost || OpponentsOnly && !opponents.Contains(player)
                || OthersOnly && player == ctx.Controller) continue;
            var permanents = ctx.State.Zone(ZoneId.Battlefield).Order
                .Select(id => ctx.State.Cards.Get(id))
                .Where(card => card.Controller == player && card.Zone.Kind == ZoneKind.Battlefield && Matches(ctx, card, player))
                .ToArray();
            if (permanents.Length > 0) yield return (player, permanents);
        }
    }

    public override void Resolve(EffectContext ctx)
    {
        var automatic = new List<CardInstanceId>();
        var questions = new List<DecisionRequest>();
        foreach (var (player, permanents) in Choosers(ctx, OpponentsOnly ? ctx.Runtime.OpponentsOf(ctx.Controller) : []))
        {
            var options = permanents
                .Select(card => new DecisionOption(card.Id.Value.ToString(),
                    card.IsFaceDown ? "Face-down creature" : ctx.State.Cards.GetDefinition(card.Id).Name, card.Id))
                .ToArray();
            if (options.Length <= count) automatic.AddRange(options.Select(option => option.Card!.Value));
            else questions.Add(new DecisionRequest(ctx.Runtime.NewDecisionId(), player, DecisionKind.ChooseCard,
                count == 1 ? $"Sacrifice a {Kind}." : $"Sacrifice {count} {Kind}s.", options, count, count, SacrificeEffect.KeyFor(ctx)));
        }
        if (automatic.Count == 1) Sacrifices.One(ctx.Runtime, automatic[0]);
        else if (automatic.Count > 1) Sacrifices.Together(ctx.Runtime, automatic);
        foreach (var question in questions) ctx.Runtime.CreateDecision(question);
        ctx.Log($"{automatic.Count} {Kind}(s) sacrificed without a choice; {questions.Count} player(s) to choose.");
    }
}

/// <summary>"that player sacrifices a creature": the edict for the triggering event's player.</summary>
internal sealed class EventPlayerSacrificeEffect(int count, string kind) : EffectComponent, IEventPlayerEffect
{
    private readonly EachPlayerSacrificeEffect _edict = new(count, kind: kind, eventPlayer: true);
    /// <summary>The edict this instruction resolves (read by the Oathbreaker planner).</summary>
    internal EachPlayerSacrificeEffect Edict => _edict;
    public override string Id => _edict.Id;
    public override string Describe() => _edict.Describe();
    public override void Resolve(EffectContext ctx) => _edict.Resolve(ctx);
}
