// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.XMage;

namespace TCGEngine.XMage.Bridge;

/// <summary>
/// What the bridge offers of XMage's tournament modes, and the options it opens one with.
/// </summary>
/// <remarks>
/// <para>
/// <b>Which modes.</b> The Limited screen knows a booster draft and a sealed event, each with packs of one set: XMage's
/// <c>Booster Draft Elimination</c>/<c>Swiss</c> and <c>Sealed Elimination</c>/<c>Swiss</c>. A cube, the random-set
/// modes (Random, Reshuffled, Rich Man) and Jumpstart need a choice the screen has no place for (a cube, a list of sets,
/// a file of half-decks) and are refused by name; so is a constructed tournament, whose players bring decks the screen
/// does not ask for.
/// </para>
/// <para>
/// <b>The options</b> are the ones XMage's own create dialog writes (<c>NewTournamentDialog.getTournamentOptions</c>):
/// a <c>DraftOptions</c> for a draft (the draft casts to it), a <c>LimitedOptions</c> otherwise, one set code per pack,
/// matches of <c>Two Player Duel</c> with the <c>Limited</c> deck type, best of three.
/// </para>
/// </remarks>
public static class XmageLimitedEvent
{
    /// <summary>Seconds of deck building, the create dialog's default of ten minutes.</summary>
    public const int ConstructionSeconds = 600;

    /// <summary>The smallest deck XMage's Limited deck type accepts.</summary>
    public const int MinimumDeckSize = 40;

    /// <summary>Whether the Limited screen can drive this tournament mode; the sentence why not otherwise.</summary>
    public static string? Refusal(XmageGameMode mode)
    {
        if (!mode.Limited) return $"\"{mode.Name}\" is a constructed tournament: its players bring their decks, and this screen builds decks from packs.";
        if (mode.Cube) return $"\"{mode.Name}\" drafts a cube, and this screen offers packs of one set only.";
        if (mode.RandomSets) return $"\"{mode.Name}\" draws its packs from a choice of sets, and this screen offers packs of one set only.";
        if (mode.Jumpstart) return $"\"{mode.Name}\" deals half-decks instead of packs, which this screen does not show.";
        return null;
    }

    /// <summary>The protocol's kind for a mode the screen can drive.</summary>
    public static string Kind(XmageGameMode mode) => mode.Draft ? "booster-draft" : "sealed";

    /// <summary>XMage's pick timing for the seconds the creator asked for: the option whose first pick is closest.</summary>
    public static string Timing(int pickSeconds) => pickSeconds switch
    {
        <= 0 => "REGULAR",
        >= 130 => "BEGINNER",
        >= 95 => "REGULAR",
        _ => "PROFESSIONAL",
    };

    /// <summary>Seconds of the first pick under a timing (<c>DraftOptions.TimingOption</c>).</summary>
    public static int FirstPickSeconds(string timing) => timing switch
    {
        "BEGINNER" => 150,
        "PROFESSIONAL" => 75,
        _ => 113,
    };

    /// <summary>What a creator may choose, XMage's usual timing first: every XMage draft has a clock.</summary>
    public static IReadOnlyList<int> FirstPickChoices { get; } = [FirstPickSeconds("REGULAR"), FirstPickSeconds("BEGINNER"), FirstPickSeconds("PROFESSIONAL")];

    /// <summary>
    /// Whether a player has left. XMage's <c>quit</c> flag does not say it: it is set for everybody who plays no further round, the
    /// beaten ones and at the end the winner too (<c>TournamentPlayer.isInTournament</c>). The state is what tells them apart.
    /// </summary>
    public static bool Gone(XmageTournamentPlayer player) => player.State.StartsWith("Canceled", StringComparison.Ordinal);

    /// <summary>Whether a player is out of a running event: beaten in an elimination round, or gone.</summary>
    public static bool Out(XmageTournamentPlayer player) => Gone(player) || player.State.StartsWith("Eliminated", StringComparison.Ordinal);

    /// <summary>Swiss rounds for a number of players: enough for one undefeated player.</summary>
    public static int SwissRounds(int players) => Math.Max(1, (int)Math.Ceiling(Math.Log2(Math.Max(2, players))));

    /// <summary>
    /// <c>mage.game.tournament.TournamentOptions</c> for a Limited event: <paramref name="seatTypes"/> is every seat's
    /// <c>PlayerType</c>, the creator's first.
    /// </summary>
    public static JavaObject Options(string name, XmageGameMode mode, string setCode, IReadOnlyList<string> seatTypes, string timing)
    {
        var limited = JavaObject.WithDefaults(mode.Draft ? XmageClasses.DraftOptions : XmageClasses.LimitedOptions)
            .SetField("constructionTime", JavaValue.Int(ConstructionSeconds))
            .SetField("isJumpstart", JavaValue.Bool(false))
            .SetField("isRandom", JavaValue.Bool(false))
            .SetField("isReshuffled", JavaValue.Bool(false))
            .SetField("isRichMan", JavaValue.Bool(false))
            .SetField("numberBoosters", JavaValue.Int(mode.Boosters))
            .SetField("cubeFromDeck", JavaValue.Null)
            .SetField("draftCube", JavaValue.Null)
            .SetField("draftCubeName", JavaValue.Null)
            .SetField("jumpstartPacks", JavaValue.Null)
            .SetField("sets", XmageCalls.ArrayList(Enumerable.Repeat((JavaValue)JavaValue.Text(setCode), Math.Max(1, mode.Boosters)).ToList()));
        if (mode.Draft) limited = limited.SetField("timing", new JavaEnum(XmageClasses.DraftTimingOption, timing));
        var match = XmageTableMap.MatchOptions(name, "Two Player Duel", "Limited", 0, spectatorsAllowed: true, rated: false,
            password: string.Empty, winsNeeded: 2);
        return JavaObject.WithDefaults(XmageClasses.TournamentOptions)
            .SetField("minimumRating", JavaValue.Int(0))
            .SetField("numberRounds", JavaValue.Int(mode.Elimination ? 0 : SwissRounds(seatTypes.Count)))
            .SetField("planeChase", JavaValue.Bool(false))
            .SetField("quitRatio", JavaValue.Int(100))
            .SetField("watchingAllowed", JavaValue.Bool(true))
            .SetField("limitedOptions", limited)
            .SetField("matchOptions", match)
            .SetField("name", JavaValue.Text(name))
            .SetField("password", JavaValue.Text(string.Empty))
            .SetField("playerTypes", XmageCalls.ArrayList(seatTypes
                .Select(type => (JavaValue)new JavaEnum(XmageClasses.PlayerType, type)).ToList()))
            .SetField("tournamentType", JavaValue.Text(mode.Name));
    }

    /// <summary>
    /// The Limited phase for XMage's words of a tournament or its table: <c>WAITING</c>/<c>Waiting for players</c>,
    /// <c>DRAFTING</c>/<c>Drafting</c>, <c>CONSTRUCTING</c>, <c>DUELING</c>, <c>SIDEBOARDING</c>, <c>FINISHED</c>.
    /// </summary>
    public static string Phase(string state)
    {
        var words = state.ToUpperInvariant();
        if (words.Contains("DRAFT", StringComparison.Ordinal)) return "drafting";
        if (words.Contains("CONSTRUCT", StringComparison.Ordinal)) return "building";
        if (words.Contains("DUEL", StringComparison.Ordinal) || words.Contains("SIDEBOARD", StringComparison.Ordinal)) return "playing";
        if (words.Contains("FINISH", StringComparison.Ordinal)) return "finished";
        return "lobby";
    }

    /// <summary>
    /// Match results out of a player's result line (<c>TournamentImpl.getMatchResultString</c>: <c>R1 Name [2-1] </c>; a
    /// player who left has <c>I</c>, <c>T</c> or <c>Q</c> after their wins (idle, timer, quit), <c>[2-0Q]</c>; a draw adds a
    /// third number).
    /// </summary>
    public static (int Wins, int Losses, int Draws) Results(string line)
    {
        int wins = 0, losses = 0, draws = 0;
        foreach (System.Text.RegularExpressions.Match match in
                 System.Text.RegularExpressions.Regex.Matches(line, @"\[(\d+)[ITQ]?-(\d+)[ITQ]?(?:-\d+)?\]"))
        {
            var won = int.Parse(match.Groups[1].Value, System.Globalization.CultureInfo.InvariantCulture);
            var lost = int.Parse(match.Groups[2].Value, System.Globalization.CultureInfo.InvariantCulture);
            if (won > lost) wins++;
            else if (won < lost) losses++;
            else draws++;
        }

        return (wins, losses, draws);
    }
}
