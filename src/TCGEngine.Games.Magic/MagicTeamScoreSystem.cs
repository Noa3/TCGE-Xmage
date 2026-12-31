// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>
/// Magic's life total when some teams share it (CR 810.4, 810.9, 904.13b) and the losing checks of
/// teams that share life, poison counters or their fate (CR 704.6a, 704.6b, 810.8a).
/// </summary>
/// <remarks>
/// <para>
/// <b>Every member carries the team total.</b> CR 810.9a: "If a cost or effect needs to know the value
/// of an individual player's life total, that cost or effect uses the team's life total instead." So
/// each member's <see cref="PlayerState.Life"/> holds the shared total, and every change - damage, life
/// loss, life gain, a payment (CR 119.4a), a life total that "becomes" a number (CR 810.9c) - happens
/// to the one player and is applied to the team's total (CR 810.9) by writing the new total to every
/// member. Each event still names the player it happened to, so "whenever a player loses life" sees
/// that player and Flame Rift costs a team 8 (the CR 810.9 example).
/// </para>
/// <para>
/// <b>Poison counters stay on the player who got them</b> (CR 810.10: "Effects that cause players to
/// get poison counters happen to each player individually. The poison counters are shared by the
/// team."), and the team's count is their sum. Only the losing check reads it here; cards that count
/// a player's poison counters or proliferate are refused in shared-poison games until they read the
/// team's count (CR 810.10a, 701.34b).
/// </para>
/// </remarks>
internal sealed class MagicTeamScoreSystem : IScoreSystem
{
    private readonly MagicScoreSystem _individual;
    private readonly IReadOnlyList<MagicTeam> _teams;

    public MagicTeamScoreSystem(MagicScoreSystem individual, IReadOnlyList<MagicTeam> teams)
    {
        _individual = individual;
        _teams = teams;
    }

    // The same id: the score is still a Magic life total, and replays name the score system they ran under.
    public string Id => _individual.Id;

    public string DisplayName => _individual.DisplayName;

    public bool IsPublic => _individual.IsPublic;

    public bool SupportsLifeGainPresentation => _individual.SupportsLifeGainPresentation;

    public int StartingScore => _individual.StartingScore;

    public int ScoreOf(MatchState state, PlayerId player) => state.Player(player).Life;

    public int ChangeScore(MatchState state, PlayerId player, int delta)
    {
        if (TeamOf(player) is not { SharedStartingLife: not null } team)
            return _individual.ChangeScore(state, player, delta);

        // CR 810.9: the change happens to the player, and the result is applied to the team's total,
        // which every member carries.
        var after = (int)Math.Clamp((long)state.Player(player).Life + delta, int.MinValue, MagicScoreSystem.MaximumLife);
        foreach (var member in team.Players)
            if (state.TryGetPlayer(member, out var seat))
                seat.Life = after;
        return after;
    }

    public bool IsDefeated(MatchState state, PlayerId player)
    {
        if (TeamOf(player) is not { } team || team is { SharedStartingLife: null, SharedPoisonToLose: null, WinsAndLosesAsTeam: false })
            return _individual.IsDefeated(state, player);

        return TeamDefeatReason(state, player, team) is not null && !PreventsLoss(state, player, team);
    }

    public string? DefeatReason(MatchState state, PlayerId player)
    {
        if (TeamOf(player) is not { } team || team is { SharedStartingLife: null, SharedPoisonToLose: null, WinsAndLosesAsTeam: false })
            return _individual.DefeatReason(state, player);

        return IsDefeated(state, player) ? TeamDefeatReason(state, player, team) : null;
    }

    /// <summary>The team a player is on, or null when the player is on none.</summary>
    internal MagicTeam? TeamOf(PlayerId player) => _teams.FirstOrDefault(team => team.Players.Contains(player));

    /// <summary>The poison counters a team has: the sum of what its players got (CR 810.10).</summary>
    internal static int TeamPoison(MatchState state, MagicTeam team) =>
        team.Players.Sum(member => state.TryGetPlayer(member, out _) ? PoisonDamage.PoisonOf(state, member) : 0);

    /// <summary>
    /// Whether a rule stops this player from losing: their own permanent, or - on a team that wins and
    /// loses together - any teammate's (CR 810.8a: "If an effect says that a player can't lose the game,
    /// that player's team can't lose the game.").
    /// </summary>
    internal static bool PreventsLoss(MatchState state, PlayerId player, MagicTeam? team) =>
        team is { WinsAndLosesAsTeam: true }
            ? team.Players.Any(member => MagicLossProtection.PreventsGameLoss(state, member))
            : MagicLossProtection.PreventsGameLoss(state, player);

    private static string? TeamDefeatReason(MatchState state, PlayerId player, MagicTeam team)
    {
        // CR 704.6a / 810.8c: a team whose shared life total is 0 or less loses; CR 704.5a otherwise.
        if (state.Player(player).Life <= 0)
            return team.SharedStartingLife is null
                ? "Life total reached 0 or less"
                : "The team's life total reached 0 or less.";

        // CR 704.6b / 810.8d: shared poison counters; CR 704.5c ("Ignore this rule in Two-Headed Giant
        // games") applies only where poison counters are not shared.
        if (team.SharedPoisonToLose is { } limit)
            return TeamPoison(state, team) >= limit ? $"The team has {limit} or more poison counters." : null;

        return PoisonDamage.PoisonOf(state, player) >= PoisonDamage.LosingPoison ? "Ten or more poison counters" : null;
    }
}
