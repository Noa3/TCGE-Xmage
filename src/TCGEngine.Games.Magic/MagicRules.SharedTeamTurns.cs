// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>
/// The shared team turns option (CR 805): who takes the turn, who holds priority, who draws, untaps,
/// discards and plays lands when a team takes its turns together.
/// </summary>
/// <remarks>
/// <para>
/// <b>One seat stays the active player of record.</b> <see cref="MatchState.ActivePlayer"/> is the
/// active team's first seat in turn order - its primary player (CR 805.2: the rightmost seat from the
/// team's perspective, which in a clockwise turn order is the team's first seat) - and
/// <see cref="MatchState.IsActivePlayer"/> answers "is it this player's turn" for the whole team. APNAP
/// order (CR 805.6) then falls out of turn order: the active team's players first, in seat order, then
/// the other team's.
/// </para>
/// <para>
/// <b>Teams have priority, not players (CR 805.5).</b> <see cref="MatchState.PriorityPlayer"/> names the
/// member of the team holding priority whose answer is awaited next; every member of that team may cast
/// a spell, activate an ability or take a special action (CR 805.5a). The team passes when each of its
/// players in the game has passed in succession without anybody acting (CR 805.5b: "no player on that
/// team wishes to do anything"); any action gives the team priority again and starts its round anew. When
/// both teams pass in succession the top of the stack resolves or the step ends, and the active team
/// receives priority.
/// </para>
/// </remarks>
public sealed partial class MagicRules
{
    /// <summary>The shared team turns option in force for this match, or null when every player takes their own turns.</summary>
    public MagicTeamTurns? TeamTurns { get; private set; }

    /// <summary>
    /// Turns the shared team turns option on for the next match this rules object sets up (CR 805).
    /// </summary>
    /// <remarks>
    /// This is the call a variant makes: Two-Headed Giant through its format, Archenemy (CR 904.2) with
    /// its own teams - the archenemy alone against the others, the archenemy's team starting
    /// (CR 904.6), no draw skipped (CR 103.8c), individual life totals (CR 904.5). The teams are checked
    /// against the seats when <c>Setup</c> runs (CR 805.1: adjacent seats; exactly two teams).
    /// </remarks>
    public void EnableSharedTeamTurns(MagicTeamTurns teamTurns)
    {
        ArgumentNullException.ThrowIfNull(teamTurns);
        TeamTurns = teamTurns;
        _teamScore = null;
    }

    private MagicTeamScoreSystem? _teamScore;

    /// <summary>The team score system, once a team shares life, poison or its fate; null otherwise.</summary>
    private MagicTeamScoreSystem? TeamScore
    {
        get
        {
            if (_teamScore is null && TeamTurns is { } turns
                && turns.Teams.Any(team => team.SharedStartingLife is not null || team.SharedPoisonToLose is not null || team.WinsAndLosesAsTeam))
                _teamScore = new MagicTeamScoreSystem(SharedScore, turns.Teams);
            return _teamScore;
        }
    }

    /// <summary>Setup hook: a format that fixes the option turns it on (CR 810.2; CR 904.2 for Archenemy's team setup).</summary>
    private void ConfigureFormatTeamTurns(MatchState state, MatchConfig config)
    {
        if (IsTwoHeadedGiant(Format))
        {
            if (MagicTwoHeadedGiant.SeatError(state.Players.Count) is { } seats)
                throw new NotSupportedException(seats);
            EnableSharedTeamTurns(MagicTwoHeadedGiant.For(state.TurnOrder, MagicTwoHeadedGiant.StartingLifeOf(Format!.Name)));
        }
        else if (ArchenemyTeamTurns(Format, config.Options, state.TurnOrder) is { } archenemy)
            EnableSharedTeamTurns(archenemy);
    }

    /// <summary>
    /// Setup hook, after the default first player was chosen: seats the teams, gives the first turn to
    /// the starting team (CR 103.1a, 805.3) and sets each shared starting life total (CR 810.4).
    /// </summary>
    private void BeginSharedTeamTurns(MatchState state)
    {
        state.SetTurnTeams(null);
        if (TeamTurns is not { } turns)
            return;

        if (turns.Validate(state.TurnOrder) is { } invalid)
            throw new NotSupportedException(invalid);

        var teams = turns.Teams.Select(team => MagicTeamTurns.InSeatOrder(team.Players, state.TurnOrder)).ToArray();
        // CR 102.3 / 805.10a: the players not on a team are its opponents.
        ConfigureSeating(Seating.Teams, teams);
        state.SetTurnTeams(teams);

        var first = teams[turns.StartingTeam][0];
        state.ActivePlayer = first;
        state.PriorityPlayer = first;
        state.PriorityChainStart = first;
        state.StartedWithPriority = first;
        // CR 103.8b: the team who plays first skips its first draw step; CR 103.8c: nobody else does.
        state.SkipFirstDraw = turns.StartingTeamSkipsFirstDraw;

        foreach (var team in turns.Teams)
        {
            if (team.SharedStartingLife is not { } life)
                continue;
            foreach (var member in team.Players)
                state.Player(member).Life = Math.Min(life, MagicScoreSystem.MaximumLife);
        }

        _teamScore = null;
    }

    /// <summary>Whether this player may act on the priority their team holds (CR 117.3, 805.5a).</summary>
    internal static bool HoldsPriority(MatchState state, PlayerId player)
    {
        if (state.PriorityPlayer == player)
            return true;
        if (state.TurnTeams is null || !state.PriorityPlayer.IsValid
            || !state.TryGetPlayer(player, out var seat) || seat.HasLost)
            return false;
        return state.TurnTeamOf(state.PriorityPlayer)?.Contains(player) == true;
    }

    /// <summary>
    /// Who receives priority after this player passes, and whether every player (or team) has now passed
    /// in succession (CR 117.4, 805.5b).
    /// </summary>
    private static PlayerId NextPriorityHolder(MatchState state, PlayerId passer, out bool allPassed)
    {
        if (state.TurnTeams is null || state.TurnTeamOf(passer) is not { } team)
        {
            var next = NextPlayerAfter(state, passer);
            allPassed = next == state.PriorityChainStart;
            return next;
        }

        // The team's round began with the chain's first player when this team started the chain, and
        // with its first seat when priority came over from the other team.
        var chainTeam = state.TurnTeamOf(state.PriorityChainStart);
        var entry = ReferenceEquals(chainTeam, team) && state.PriorityChainStart.IsValid
            ? state.PriorityChainStart
            : FirstLivingMember(state, team);
        var teammate = NextLivingTeammate(state, team, passer);
        if (teammate.IsValid && teammate != entry && teammate != passer)
        {
            allPassed = false;
            return teammate;
        }

        // CR 805.5b: the team passes. The next team in turn order receives priority, unless that is the
        // team that started the chain - then all teams have passed in succession.
        var nextTeamSeat = FirstSeatOfNextTeam(state, team);
        allPassed = !nextTeamSeat.IsValid || ReferenceEquals(state.TurnTeamOf(nextTeamSeat), chainTeam);
        return nextTeamSeat;
    }

    /// <summary>The first member of a team, in seat order, who is still in the game.</summary>
    private static PlayerId FirstLivingMember(MatchState state, IReadOnlyList<PlayerId> team)
    {
        foreach (var member in team)
            if (state.TryGetPlayer(member, out var seat) && !seat.HasLost)
                return member;
        return PlayerId.None;
    }

    /// <summary>The next member of the team after this one, around the team in seat order, still in the game.</summary>
    private static PlayerId NextLivingTeammate(MatchState state, IReadOnlyList<PlayerId> team, PlayerId member)
    {
        var index = -1;
        for (var i = 0; i < team.Count; i++)
            if (team[i] == member) index = i;
        for (var step = 1; step < team.Count; step++)
        {
            var candidate = team[(index + step + team.Count) % team.Count];
            if (state.TryGetPlayer(candidate, out var seat) && !seat.HasLost)
                return candidate;
        }
        return PlayerId.None;
    }

    /// <summary>The first living seat of the next team in turn order after this team.</summary>
    private static PlayerId FirstSeatOfNextTeam(MatchState state, IReadOnlyList<PlayerId> team)
    {
        var from = team[^1];
        for (var checkedSeats = 0; checkedSeats < state.Players.Count; checkedSeats++)
        {
            from = NextPlayerAfter(state, from);
            if (!from.IsValid)
                return PlayerId.None;
            if (!team.Contains(from))
                return state.TurnTeamOf(from) is { } other ? FirstLivingMember(state, other) : from;
        }
        return PlayerId.None;
    }

    /// <summary>
    /// The seat that takes the next regular turn after the anchor's (CR 805.4: each team takes turns).
    /// </summary>
    private static PlayerId NextTurnSeat(MatchState state, PlayerId anchor) =>
        state.TurnTeamOf(anchor) is { } team ? FirstSeatOfNextTeam(state, team) : NextPlayerAfter(state, anchor);

    /// <summary>
    /// The seat an extra turn is taken by: the player, or - when teams share turns - their team, whose
    /// first seat still in the game announces it (CR 805.8).
    /// </summary>
    private static PlayerId TurnSeatOf(MatchState state, PlayerId player) =>
        state.TurnTeamOf(player) is { } team && FirstLivingMember(state, team) is { IsValid: true } first ? first : player;

    /// <summary>
    /// CR 504.1 / 805.4b: in the draw step every active player draws a card - the active team's players
    /// in seat order (CR 805.6a, the order this engine chooses for the team).
    /// </summary>
    private void DrawForTurn(MatchState state, IEffectRuntime runtime)
    {
        if (state.TurnTeams is null)
        {
            runtime.DrawCard(state.ActivePlayer, 1);
            return;
        }

        foreach (var player in state.ActivePlayers)
            if (state.TryGetPlayer(player, out var seat) && !seat.HasLost)
                runtime.DrawCard(player, 1);
    }

    /// <summary>
    /// The players a step trigger about "that player" is bound to: the active player, or - with shared
    /// team turns - each active player still in the game (CR 805.4d).
    /// </summary>
    private static IReadOnlyList<PlayerId> StepPlayers(MatchState state) =>
        state.TurnTeams is null
            ? [state.ActivePlayer]
            : state.ActivePlayers.Where(player => state.TryGetPlayer(player, out var seat) && !seat.HasLost).ToArray();

    /// <summary>
    /// The player of "the upkeep of enchanted creature's controller": with shared team turns that is the
    /// enchanted permanent's controller when they are an active player (CR 805.4a).
    /// </summary>
    private static PlayerId AuraStepPlayer(MatchState state, CardInstanceId aura) =>
        state.TurnTeams is not null && state.Cards.TryGet(aura) is { AttachedTo: { } host }
        && state.Cards.TryGet(host) is { } enchanted && state.IsActivePlayer(enchanted.Controller)
            ? enchanted.Controller
            : state.ActivePlayer;

    /// <summary>
    /// CR 800.4a with CR 805.5: a player who leaves while their team holds priority leaves that priority
    /// with the team; it moves to the other team only when nobody of the team is left.
    /// </summary>
    private static PlayerId PriorityAfterDeparture(MatchState state, PlayerId departed)
    {
        if (state.TurnTeamOf(departed) is { } team && NextLivingTeammate(state, team, departed) is { IsValid: true } teammate)
            return teammate;
        return NextPlayerAfter(state, departed);
    }

    /// <summary>
    /// CR 103.5 / 805.3a: mulligan declarations start with the starting player - the starting team - and
    /// go on in turn order. Without the option the starting player is the first seat and the order is
    /// the seat order unchanged.
    /// </summary>
    private static PlayerState[] InOpeningOrder(MatchState state, PlayerState[] players)
    {
        var order = state.TurnOrder.ToList();
        var start = order.IndexOf(state.StartedWithPriority);
        // Without teams the starting player is the first seat, except in Supervillain Rumble (CR 904.12c).
        if (start <= 0)
            return players;
        return players.OrderBy(player => (order.IndexOf(player.Id) - start + order.Count) % order.Count).ToArray();
    }

    /// <summary>
    /// CR 810.8a / 810.8b: when a player of a team that wins and loses together leaves the game, the
    /// team leaves with them.
    /// </summary>
    private void LoseWithTeam(MatchState state, PlayerId player, IEffectRuntime runtime)
    {
        if (TeamTurns?.Teams.FirstOrDefault(team => team.Players.Contains(player)) is not { WinsAndLosesAsTeam: true } team)
            return;
        foreach (var member in team.Players)
            if (member != player && state.TryGetPlayer(member, out var seat) && !seat.HasLost)
                runtime.PlayerLost(member, "Their teammate lost the game, so the team lost (CR 810.8a).");
    }

    /// <summary>Whether a rule stops this player - or, on a team that loses together, their team - from losing.</summary>
    private bool PreventsTeamLoss(MatchState state, PlayerId player) =>
        MagicTeamScoreSystem.PreventsLoss(state, player, TeamTurns?.Teams.FirstOrDefault(team => team.Players.Contains(player)));

    /// <summary>The losing sentence for a team's shared life or poison, or null when the player has no shared total.</summary>
    private string? SharedTeamDefeatReason(MatchState state, PlayerId player) =>
        TeamScore is { } score && score.TeamOf(player) is { } team
            && (team.SharedStartingLife is not null || team.SharedPoisonToLose is not null)
            ? score.DefeatReason(state, player)
            : null;

    /// <summary>A restored snapshot's answer to "is this seat an active player" (CR 805.4a).</summary>
    internal static bool IsSavedActivePlayer(MatchSnapshot.SnapshotState saved, int player) =>
        player == saved.ActivePlayer.Value
        || saved.TurnTeams?.FirstOrDefault(team => team.Contains(saved.ActivePlayer.Value))?.Contains(player) == true;

    /// <summary>A restored snapshot must seat the same teams this rules object plays.</summary>
    private bool TryValidateTeamTurnSnapshot(MatchSnapshot.SnapshotState saved, out string? error)
    {
        error = null;
        var expected = TeamTurns?.Teams.Select(team => team.Players.Select(player => player.Value).OrderBy(id => id).ToArray())
            .OrderBy(team => team[0]).ToArray();
        var actual = saved.TurnTeams?.Select(team => team.OrderBy(id => id).ToArray()).OrderBy(team => team[0]).ToArray();
        var same = expected is null
            ? actual is null
            : actual is not null && expected.Length == actual.Length && expected.Zip(actual).All(pair => pair.First.SequenceEqual(pair.Second));
        if (same)
            return true;
        error = "The snapshot seats different teams than this match shares its turns with.";
        return false;
    }
}
