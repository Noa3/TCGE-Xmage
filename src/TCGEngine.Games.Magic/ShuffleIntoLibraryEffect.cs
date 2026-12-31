// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

internal enum ShuffleIntoLibraryMode
{
    /// <summary>Each player shuffles their hand and graveyard into their library, then draws seven cards (Timetwister).</summary>
    HandsAndGraveyardsThenSeven,
    /// <summary>Each player shuffles their hand into their library, then draws that many cards (Winds of Change).</summary>
    HandsThenSameCount,
    /// <summary>Target player shuffles their graveyard into their library (Reminisce).</summary>
    TargetGraveyard,
    /// <summary>Each player shuffles their graveyard into their library (Survive).</summary>
    EachGraveyard,
    /// <summary>Each player shuffles their hand and graveyard into their library (Temporal Cascade).</summary>
    EachHandsAndGraveyards,
}

/// <summary>
/// "Shuffle ... into library" instructions. Every player's zones are shuffled before anyone draws, in turn order from
/// the active player (CR 101.4). A spell on the stack is in neither hand nor graveyard, so it never shuffles itself in.
/// </summary>
internal sealed class ShuffleIntoLibraryEffect(ShuffleIntoLibraryMode mode) : EffectComponent
{
    public override string Id => "shuffle_into_library:" + mode;

    /// <summary>
    /// Timetwister and Winds of Change draw in the same instruction, after their shuffle: a commander shuffled in (or already in
    /// the library) can be drawn, and that draw cannot be planned before the shuffle decides the order.
    /// </summary>
    internal bool DrawsAfterShuffle => mode is ShuffleIntoLibraryMode.HandsAndGraveyardsThenSeven or ShuffleIntoLibraryMode.HandsThenSameCount;

    public override string Describe() => mode switch
    {
        ShuffleIntoLibraryMode.HandsAndGraveyardsThenSeven => "each player shuffles their hand and graveyard into their library, then draws seven cards",
        ShuffleIntoLibraryMode.HandsThenSameCount => "each player shuffles their hand into their library, then draws that many cards",
        ShuffleIntoLibraryMode.EachGraveyard => "each player shuffles their graveyard into their library",
        ShuffleIntoLibraryMode.EachHandsAndGraveyards => "each player shuffles their hand and graveyard into their library",
        _ => "target player shuffles their graveyard into their library",
    };

    /// <summary>
    /// The cards this instruction shuffles into their owners' libraries, read as it resolves (each player's hand and
    /// graveyard for Timetwister, each player's hand for Winds of Change, the target player's graveyard for Reminisce), for
    /// the command-zone question asked before the move (MagicRules.CommanderMoveQuestions.cs).
    /// </summary>
    internal IReadOnlyList<CardInstanceId> Shuffled(MatchState state, PlayerId? targetPlayer) => mode switch
    {
        ShuffleIntoLibraryMode.TargetGraveyard => targetPlayer is { } target
            ? state.Zone(ZoneId.Of(ZoneKind.Graveyard, target)).Order.ToArray() : Array.Empty<CardInstanceId>(),
        ShuffleIntoLibraryMode.HandsAndGraveyardsThenSeven => state.TurnOrder.SelectMany(player =>
            state.Zone(ZoneId.Of(ZoneKind.Hand, player)).Order.Concat(state.Zone(ZoneId.Of(ZoneKind.Graveyard, player)).Order)).ToArray(),
        ShuffleIntoLibraryMode.EachGraveyard => state.TurnOrder.SelectMany(player =>
            state.Zone(ZoneId.Of(ZoneKind.Graveyard, player)).Order).ToArray(),
        ShuffleIntoLibraryMode.EachHandsAndGraveyards => state.TurnOrder.SelectMany(player =>
            state.Zone(ZoneId.Of(ZoneKind.Hand, player)).Order.Concat(state.Zone(ZoneId.Of(ZoneKind.Graveyard, player)).Order)).ToArray(),
        _ => state.TurnOrder.SelectMany(player => state.Zone(ZoneId.Of(ZoneKind.Hand, player)).Order).ToArray(),
    };

    public override void Resolve(EffectContext ctx)
    {
        if (mode == ShuffleIntoLibraryMode.TargetGraveyard)
        {
            if (ctx.PlayerTargetOrNull(0) is not { } target)
            {
                ctx.Log("The target player is gone.");
                return;
            }
            ctx.Runtime.ShuffleZoneInto(ZoneId.Of(ZoneKind.Graveyard, target.Id), target.Id);
            return;
        }
        var order = ctx.State.TurnOrder.ToList();
        var start = order.IndexOf(ctx.State.ActivePlayer);
        if (start > 0) order = [.. order.Skip(start), .. order.Take(start)];
        var hands = order.ToDictionary(player => player, player => ctx.State.Zone(ZoneId.Of(ZoneKind.Hand, player)).Order.ToArray());
        foreach (var player in order)
        {
            if (mode != ShuffleIntoLibraryMode.EachGraveyard)
                ctx.Runtime.ShuffleZoneInto(ZoneId.Of(ZoneKind.Hand, player), player);
            if (mode is ShuffleIntoLibraryMode.HandsAndGraveyardsThenSeven or ShuffleIntoLibraryMode.EachGraveyard
                or ShuffleIntoLibraryMode.EachHandsAndGraveyards)
                ctx.Runtime.ShuffleZoneInto(ZoneId.Of(ZoneKind.Graveyard, player), player);
        }
        if (mode is ShuffleIntoLibraryMode.EachGraveyard or ShuffleIntoLibraryMode.EachHandsAndGraveyards) return;
        foreach (var player in order)
        {
            // Winds of Change (WotC ruling, 2007-09-16): "Each player draws a number of cards equal to the number of cards
            // they shuffled into their own library" - a commander its owner put into the command zone instead is not counted.
            var library = ZoneId.Of(ZoneKind.Library, player);
            var count = mode == ShuffleIntoLibraryMode.HandsAndGraveyardsThenSeven ? 7
                : hands[player].Count(id => ctx.State.Cards.TryGet(id)?.Zone == library);
            if (count > 0) ctx.Runtime.DrawCard(player, count);
        }
    }
}
