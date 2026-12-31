// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>
/// Resolves who won, for any number of players.
///
/// Magic's losing conditions are per player (life, library, concede, Commander damage), and the
/// rules say the game ends when "a player has left the game" in some cases but "all players have
/// lost" in others. In a duel that is trivially one winner; in a 2v2 it is a whole team; in a
/// free-for-all it can be the last player standing. Encoding that in an enum would mean a new value
/// per player count, so the resolution lives here instead.
/// </summary>
public static class MatchResolver
{
    /// <summary>
    /// The result of a match: the winning seats, plus the two-player convenience flag.
    /// </summary>
    public sealed record Result(
        IReadOnlyList<PlayerId> Winners,
        MatchOutcome TwoPlayerFlag,
        bool IsDraw,
        int Seats)
    {
        public bool Concluded => IsDraw || Winners.Count > 0;

        /// <summary>
        /// The two-player flag as the core contract expects it, or null while the match is running.
        /// For a game with more than two seats this is deliberately not a win signal: the caller must
        /// use <see cref="Winners"/>.
        /// </summary>
        public MatchOutcome? TwoPlayerFlagOrNull()
        {
            if (IsDraw)
                return MatchOutcome.Draw;

            if (Winners.Count == 0)
                return null;

            return Seats == 2 ? TwoPlayerFlag : null;
        }

        public string Describe(Seating seating, IReadOnlyList<IReadOnlyList<PlayerId>>? teams = null)
        {
            if (IsDraw)
                return "Draw.";

            if (Winners.Count == 0)
                return "The match is still in progress.";

            if (seating == Seating.Teams && teams is { Count: > 1 })
            {
                var teamIndex = teams.ToList().FindIndex(t => t.Contains(Winners[0]));
                if (teamIndex >= 0)
                    return $"Team {teamIndex + 1} wins ({string.Join(", ", Winners)}).";
            }

            return Winners.Count == 1
                ? $"Seat {Winners[0]} wins."
                : $"Winners: {string.Join(", ", Winners)}.";
        }
    }

    /// <summary>
    /// Works out the outcome from the players that are still in the game.
    ///
    /// Team formats end when one whole team is out (CR 800.4a). A free-for-all ends when one
    /// player remains, or - for Commander, where damage accumulates between players - when the
    /// last standing players are known and no further progress is possible.
    /// </summary>
    public static Result Resolve(
        IReadOnlyList<PlayerState> players,
        Seating seating,
        IReadOnlyList<IReadOnlyList<PlayerId>>? teams = null)
    {
        ArgumentNullException.ThrowIfNull(players);
        return Resolve(players.Count, players.Where(p => !p.HasLost).Select(p => p.Id).ToArray(), seating, teams);
    }

    // Live and saved seats use the same outcome rules.
    internal static Result Resolve(int seats, IReadOnlyList<PlayerId> stillIn,
        Seating seating, IReadOnlyList<IReadOnlyList<PlayerId>>? teams)
    {
        if (seats == 0)
            return new Result(Array.Empty<PlayerId>(), MatchOutcome.InProgress, IsDraw: true, Seats: 0);

        // Nobody left: a draw, not a win.
        if (stillIn.Count == 0)
            return new Result(Array.Empty<PlayerId>(), MatchOutcome.Draw, IsDraw: true, Seats: seats);

        // A duel is the common case and keeps the flag callers switch on.
        if (seats == 2)
        {
            if (stillIn.Count == 1)
            {
                var winner = stillIn[0];
                var flag = winner.Value == 0 ? MatchOutcome.PlayerAWin : MatchOutcome.PlayerBWin;
                return new Result(new[] { winner }, flag, IsDraw: false, Seats: 2);
            }

            return new Result(Array.Empty<PlayerId>(), MatchOutcome.InProgress, IsDraw: false, Seats: 2);
        }

        if (seating == Seating.Teams && teams is { Count: > 1 })
        {
            var alivePerTeam = teams
                .Select(t => t.Count(id => stillIn.Contains(id)))
                .ToList();

            // CR 800.4a: the game ends when a team has no players left in the game.
            var winningTeam = alivePerTeam.FindIndex(a => a > 0);
            var onlyTeamLeft = alivePerTeam.Count(a => a > 0) == 1;

            if (onlyTeamLeft && winningTeam >= 0)
            {
                var winners = teams[winningTeam].Where(stillIn.Contains).ToList();
                return new Result(winners, MatchOutcome.Draw, IsDraw: false, Seats: seats);
            }

            return new Result(Array.Empty<PlayerId>(), MatchOutcome.InProgress, IsDraw: false, Seats: seats);
        }

        // Free-for-all: the last player standing wins. Two players left does not end a Commander
        // game, because either can still take the other out.
        if (stillIn.Count == 1)
            return new Result(stillIn, MatchOutcome.Draw, IsDraw: false, Seats: seats);

        return new Result(Array.Empty<PlayerId>(), MatchOutcome.InProgress, IsDraw: false, Seats: seats);
    }
}
