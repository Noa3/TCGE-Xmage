// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>One team of a game played with the shared team turns option (CR 805).</summary>
/// <remarks>
/// The option itself only changes who takes turns, who has priority and how combat works. What a team
/// shares besides its turns is the variant's business and is said here per team, because the variants
/// that use the option disagree: Two-Headed Giant shares life and poison and wins and loses as a team
/// (CR 810.4, 810.8, 810.10); Archenemy keeps every life total individual (CR 904.5); Archenemy
/// Commander gives only the archenemy's opponents a shared life total and never shares poison
/// (CR 904.13b-c).
/// </remarks>
public sealed record MagicTeam
{
    /// <summary>The team's players. Their order does not matter; seat order decides.</summary>
    public required IReadOnlyList<PlayerId> Players { get; init; }

    /// <summary>
    /// The team's shared life total at the start of the game (CR 810.4, 904.13b), or null when every
    /// player on the team keeps an individual life total.
    /// </summary>
    public int? SharedStartingLife { get; init; }

    /// <summary>
    /// The number of poison counters at which the team loses when its poison counters are shared
    /// (CR 810.8d, 810.10, 810.11), or null when every player keeps their own (CR 704.5c).
    /// </summary>
    public int? SharedPoisonToLose { get; init; }

    /// <summary>CR 810.8a: the players win and lose the game only as a team.</summary>
    public bool WinsAndLosesAsTeam { get; init; }
}

/// <summary>The shared team turns option (CR 805) as the Magic turn structure honours it.</summary>
/// <remarks>
/// <para>
/// Enable it with <see cref="MagicRules.EnableSharedTeamTurns"/> before <c>Setup</c> runs (or from a
/// format's setup branch, as <see cref="MagicFormat.TwoHeadedGiant"/> does). Setup then seats the teams,
/// gives the turn to the starting team, and from there on every rule asks
/// <see cref="MatchState.IsActivePlayer"/>: both members of the active team are active players
/// (CR 805.4a), draw in their draw step (805.4b), may each play a land (805.4c), cast sorceries in their
/// main phases, untap and discard to hand size; the team holds priority (805.5) and attacks and blocks
/// as one (805.10).
/// </para>
/// <para>
/// <b>Exactly two teams.</b> The combat rules of the option speak of "the other team" (CR 805.10a), and
/// both variants that use the option are played by two teams (CR 810.1, 904.2). A third team is refused
/// rather than played with a guessed combat.
/// </para>
/// </remarks>
public sealed record MagicTeamTurns
{
    /// <summary>The two teams.</summary>
    public required IReadOnlyList<MagicTeam> Teams { get; init; }

    /// <summary>CR 103.1a / 805.3: the starting team, as an index into <see cref="Teams"/>.</summary>
    public int StartingTeam { get; init; }

    /// <summary>
    /// Whether a game of this format, at a table of this size, plays the shared team turns option: Two-Headed Giant
    /// always (CR 810.2), Archenemy in its team setup once the heroes' team has more than one player (CR 904.2,
    /// <see cref="MagicArchenemy.SharesTeamTurns"/>). For a lobby and a client, which know the format and the seats
    /// before any rules object exists; the rules switch the option on from the same two answers.
    /// </summary>
    public static bool UsedBy(string? formatName, int players, bool supervillainRumble = false) =>
        MagicTwoHeadedGiant.IsVariant(formatName)
        || MagicArchenemy.IsArchenemyFormat(formatName)
        && MagicArchenemy.SharesTeamTurns(supervillainRumble ? ArchenemySetup.SupervillainRumble : ArchenemySetup.Team, players);

    /// <summary>
    /// CR 103.8b: the starting team skips the draw step of its first turn (Two-Headed Giant). False for
    /// every other multiplayer game (CR 103.8c), Archenemy included.
    /// </summary>
    public bool StartingTeamSkipsFirstDraw { get; init; }

    /// <summary>Why these teams cannot share turns at a table seated in this order, or null when they can.</summary>
    /// <param name="seats">Every player, in turn order.</param>
    public string? Validate(IReadOnlyList<PlayerId> seats)
    {
        ArgumentNullException.ThrowIfNull(seats);
        if (Teams is not { Count: 2 })
            return "Shared team turns are played by exactly two teams.";
        if (StartingTeam is < 0 or > 1)
            return "The starting team is not one of the two teams.";
        if (Teams.Any(team => team.Players is not { Count: > 0 }))
            return "Every team needs at least one player.";
        var all = Teams.SelectMany(team => team.Players).ToList();
        if (all.Distinct().Count() != all.Count)
            return "A player is on more than one team.";
        if (all.Count != seats.Count || !all.ToHashSet().SetEquals(seats))
            return "Every player at the table has to be on exactly one team.";
        foreach (var team in Teams)
        {
            // CR 805.1: the option can be used only if the members of each team sit in adjacent seats.
            if (!SitTogether(team.Players, seats))
                return "The players of a team must sit in adjacent seats.";
            if (team.SharedStartingLife is <= 0)
                return "A shared starting life total must be positive.";
            if (team.SharedPoisonToLose is <= 0)
                return "A shared poison limit must be positive.";
        }

        return null;
    }

    /// <summary>
    /// A team's members as they sit, starting with the team's first seat in turn order: the member whose
    /// right-hand neighbour - the seat before them in turn order - is not on the team (CR 805.2).
    /// </summary>
    internal static IReadOnlyList<PlayerId> InSeatOrder(IReadOnlyList<PlayerId> team, IReadOnlyList<PlayerId> seats)
    {
        var n = seats.Count;
        if (team.Count == n)
            return seats.ToArray();
        var start = Enumerable.Range(0, n).First(i => team.Contains(seats[i]) && !team.Contains(seats[(i - 1 + n) % n]));
        return Enumerable.Range(0, team.Count).Select(k => seats[(start + k) % n]).ToArray();
    }

    /// <summary>Whether the members fill one unbroken run of seats around the table.</summary>
    private static bool SitTogether(IReadOnlyList<PlayerId> team, IReadOnlyList<PlayerId> seats)
    {
        if (team.Count == seats.Count)
            return true;
        // Around a table, a team sits together when exactly one of its members has a left-hand
        // neighbour who is not on the team.
        var starts = 0;
        for (var i = 0; i < seats.Count; i++)
        {
            if (!team.Contains(seats[i]))
                continue;
            var previous = seats[(i - 1 + seats.Count) % seats.Count];
            if (!team.Contains(previous))
                starts++;
        }

        return starts == 1;
    }
}

/// <summary>The Two-Headed Giant variant (CR 810) and its official format page's deck rule.</summary>
public static class MagicTwoHeadedGiant
{
    /// <summary>CR 810.1: two teams.</summary>
    public const int Teams = 2;

    /// <summary>The format's name; the guard test checks it leads back to Magic only.</summary>
    public const string FormatName = "magic-two-headed-giant";

    /// <summary>Two-Headed Giant Commander (official Two-Headed Giant page, "Commander"); see <see cref="MagicFormat.TwoHeadedGiantCommander"/>.</summary>
    public const string CommanderFormatName = "magic-two-headed-giant-commander";

    /// <summary>The Two-Headed Giant Sealed Deck event's match format (<see cref="MagicLimitedFormats.TwoHeadedGiantSealed"/>).</summary>
    public const string SealedFormatName = "magic-two-headed-giant-sealed";

    /// <summary>The Two-Headed Giant Booster Draft event's match format (<see cref="MagicLimitedFormats.TwoHeadedGiantDraft"/>).</summary>
    public const string DraftFormatName = "magic-two-headed-giant-draft";

    /// <summary>The official Two-Headed Giant page, Commander: "Each team starts with 60 life."</summary>
    public const int CommanderStartingLife = 60;

    /// <summary>
    /// Every format played as a Two-Headed Giant game (CR 810): the constructed format, Two-Headed Giant Commander and
    /// the two Two-Headed Giant Limited formats. Which formats run the variant is this list, in code.
    /// </summary>
    public static bool IsVariant(string? formatName) =>
        formatName is not null
        && (string.Equals(formatName, FormatName, StringComparison.OrdinalIgnoreCase)
            || string.Equals(formatName, CommanderFormatName, StringComparison.OrdinalIgnoreCase)
            || string.Equals(formatName, SealedFormatName, StringComparison.OrdinalIgnoreCase)
            || string.Equals(formatName, DraftFormatName, StringComparison.OrdinalIgnoreCase));

    /// <summary>Whether this is Two-Headed Giant Commander, whose teams also lose to 21 damage from one commander.</summary>
    public static bool IsCommander(string? formatName) =>
        string.Equals(formatName, CommanderFormatName, StringComparison.OrdinalIgnoreCase);

    /// <summary>
    /// A team's shared starting life in this Two-Headed Giant format: 60 in Two-Headed Giant Commander (official page),
    /// CR 810.4's 30 in every other one.
    /// </summary>
    public static int StartingLifeOf(string? formatName) => IsCommander(formatName) ? CommanderStartingLife : StartingLife;

    /// <summary>
    /// Whether the team-wide four-copy rule applies: only to constructed Two-Headed Giant (the page's "Constructed"
    /// rule). Limited decks are bounded by the shared pool (CR 100.2b, 100.4c); Commander has "no unified
    /// construction" (the page) - each deck is a legal Commander deck by itself.
    /// </summary>
    public static bool HasTeamCopyLimit(string? formatName) =>
        string.Equals(formatName, FormatName, StringComparison.OrdinalIgnoreCase);

    /// <summary>CR 810.1: two players per team; CR 810.11 allows equally sized larger teams.</summary>
    public const int PlayersPerTeam = 2;

    /// <summary>CR 810.4 / 103.4a: each team's shared life total starts at 30.</summary>
    public const int StartingLife = 30;

    /// <summary>CR 810.8d / 704.6b: a team with fifteen or more poison counters loses.</summary>
    public const int LosingPoison = 15;

    /// <summary>CR 810.11: each player a team has beyond the second adds 15 to its starting life total ...</summary>
    public const int LifePerExtraPlayer = 15;

    /// <summary>CR 810.11: ... and 5 to the number of poison counters it needs to lose.</summary>
    public const int PoisonPerExtraPlayer = 5;

    /// <summary>
    /// The official format page: "Only four copies of any non-basic land card are allowed to be shared
    /// between teammates." Read as: a team's two decks together hold at most four cards with the same
    /// English name, basic lands excepted.
    /// </summary>
    public const int MaxCopiesPerTeam = 4;

    /// <summary>Why a table of this many seats cannot play the variant, or null when it can.</summary>
    public static string? SeatError(int seats) =>
        seats >= Teams * PlayersPerTeam && seats % Teams == 0
            ? null
            : $"Two-Headed Giant is played by two teams of the same size with at least two players each, and this table has {seats} seats.";

    /// <summary>
    /// The variant's teams for a table in seat order: the first half of the seats against the second
    /// half (each team sits together, CR 810.3), the team of the first seat starting (CR 103.1a) and
    /// skipping its first draw (CR 810.6), shared life and poison scaled by team size (CR 810.4, 810.11).
    /// </summary>
    public static MagicTeamTurns For(IReadOnlyList<PlayerId> seats) => For(seats, StartingLife);

    /// <summary>The variant's teams with this shared starting life per team of two (60 for Two-Headed Giant Commander).</summary>
    public static MagicTeamTurns For(IReadOnlyList<PlayerId> seats, int startingLife)
    {
        ArgumentNullException.ThrowIfNull(seats);
        if (SeatError(seats.Count) is { } error)
            throw new NotSupportedException(error);

        var size = seats.Count / Teams;
        var extra = size - PlayersPerTeam;
        MagicTeam Team(IEnumerable<PlayerId> players) => new()
        {
            Players = players.ToArray(),
            SharedStartingLife = startingLife + LifePerExtraPlayer * extra,
            SharedPoisonToLose = LosingPoison + PoisonPerExtraPlayer * extra,
            WinsAndLosesAsTeam = true,
        };

        return new MagicTeamTurns
        {
            Teams = new[] { Team(seats.Take(size)), Team(seats.Skip(size)) },
            StartingTeam = 0,
            StartingTeamSkipsFirstDraw = true,
        };
    }
}
