namespace TCGEngine.XMage;

// The views XMage sends about drafts, sealed pools, tournaments and the deck step between two games. They are only
// read, never written, so no serialVersionUID is needed: the stream carries the server's own class descriptors. Every
// field name is the Java source's (Mage.Common/src/main/java/mage/view/), read by name and tolerant of a field an older
// release does not have, because these classes changed between releases more often than the lobby's.

/// <summary>One card as XMage sends a pack, a pool or a deck: <c>mage.view.SimpleCardView</c>, a printing without a name.</summary>
/// <param name="Id">The card's id for this draft or this deck; a pick and a deck name cards by it.</param>
/// <param name="SetCode">The expansion code, such as <c>M20</c>.</param>
/// <param name="CardNumber">The collector number within that set, as text (<c>123</c>, <c>123a</c>).</param>
public sealed record XmagePrinting(Guid Id, string SetCode, string CardNumber)
{
    /// <summary>
    /// The cards of a <c>mage.view.SimpleCardsView</c> (a <c>LinkedHashMap</c> of id to card) or of a list of card
    /// views, in the server's order. A null value is an empty zone.
    /// </summary>
    public static IReadOnlyList<XmagePrinting> ReadAll(JavaValue value)
    {
        if (value is null || value.IsNull) return Array.Empty<XmagePrinting>();
        // Every collection class XMage sends: a SimpleCardsView (a LinkedHashMap), a list, an unmodifiable view of one.
        IEnumerable<JavaValue> items = JavaCollections.TryEntries(value, out var entries) ? entries.Select(entry => entry.Value)
            : JavaCollections.TryItems(value, out var list) ? list
            : throw new XmageProtocolException($"{value.ClassName} is neither a Java map nor a Java list, so its cards cannot be read");
        return items.Where(item => !item.IsNull).Select(item => Read(item.AsObject())).ToList();
    }

    /// <summary>One <c>SimpleCardView</c> (or a <c>CardView</c>, which extends it).</summary>
    public static XmagePrinting Read(JavaObject card)
        => new(XmageLobby.OptionalGuid(card, "id") ?? throw new XmageProtocolException("a card view carried no id"),
            XmageLobby.OptionalText(card, "expansionSetCode") ?? string.Empty,
            XmageLobby.OptionalText(card, "cardNumber") ?? string.Empty);
}

/// <summary>A deck as XMage hands it to a seat: <c>mage.view.DeckView</c>, main deck and sideboard as printings.</summary>
public sealed record XmageDeckView(string Name, IReadOnlyList<XmagePrinting> Main, IReadOnlyList<XmagePrinting> Sideboard)
{
    /// <summary>Reads a <c>DeckView</c>; null for a null value.</summary>
    public static XmageDeckView? Read(JavaValue value)
        => value is JavaObject deck && !deck.IsNull
            ? new XmageDeckView(XmageLobby.OptionalText(deck, "name") ?? string.Empty,
                XmagePrinting.ReadAll(deck.TryField("cards", out var cards) ? cards : JavaValue.Null),
                XmagePrinting.ReadAll(deck.TryField("sideboard", out var side) ? side : JavaValue.Null))
            : null;
}

/// <summary>
/// The payload of a table push: <c>mage.view.TableClientMessage</c> (<c>SIDEBOARD</c>, <c>CONSTRUCT</c>,
/// <c>START_TOURNAMENT</c>, <c>START_DRAFT</c>, <c>START_GAME</c>).
/// </summary>
/// <param name="CurrentTableId">The table the push is about: a match, a tournament's match, or the tournament itself.</param>
/// <param name="ParentTableId">The tournament's table when <see cref="CurrentTableId"/> is one of its matches.</param>
/// <param name="Deck">The deck of a sideboard or construct step.</param>
/// <param name="Time">The seconds the step has left when the push was sent.</param>
/// <param name="Flag">The step's flag: for <c>SIDEBOARD</c>, that the deck is a Limited one (basic lands may be added).</param>
public sealed record XmageTableMessage(Guid? CurrentTableId, Guid? ParentTableId, Guid? GameId, Guid? PlayerId,
    XmageDeckView? Deck, int Time, bool Flag)
{
    public static XmageTableMessage Read(JavaValue payload)
    {
        if (payload is not JavaObject message || message.IsNull)
            throw new XmageProtocolException("a table push carried no TableClientMessage");
        return new XmageTableMessage(
            XmageLobby.OptionalGuid(message, "currentTableId"),
            XmageLobby.OptionalGuid(message, "parentTableId"),
            XmageLobby.OptionalGuid(message, "gameId"),
            XmageLobby.OptionalGuid(message, "playerId"),
            XmageDeckView.Read(message.TryField("deck", out var deck) ? deck : JavaValue.Null),
            (int)(XmageLobby.OptionalInteger(message, "time") ?? 0),
            message.TryField("flag", out var flag) && flag is JavaBoolean { Value: true });
    }
}

/// <summary>Where a draft stands for one seat: <c>mage.view.DraftView</c>.</summary>
/// <param name="SetCodes">The set of each pack, in pack order.</param>
/// <param name="BoosterNum">The pack being drafted, from 1.</param>
/// <param name="CardNum">The pick within that pack, from 1.</param>
/// <param name="Players">The drafters in seat order.</param>
public sealed record XmageDraftView(IReadOnlyList<string> SetCodes, IReadOnlyList<string> SetNames, int BoosterNum,
    int CardNum, IReadOnlyList<string> Players, bool IsCube)
{
    public static XmageDraftView? Read(JavaValue value)
        => value is JavaObject view && !view.IsNull
            ? new XmageDraftView(Texts(view, "setCodes"), Texts(view, "setNames"),
                (int)(XmageLobby.OptionalInteger(view, "boosterNum") ?? 0),
                (int)(XmageLobby.OptionalInteger(view, "cardNum") ?? 0),
                Texts(view, "players"),
                view.TryField("isCube", out var cube) && cube is JavaBoolean { Value: true })
            : null;

    internal static IReadOnlyList<string> Texts(JavaObject owner, string field)
        => owner.TryField(field, out var value) && JavaCollections.TryItems(value, out var list)
            ? list.Select(item => item.AsText()).ToList()
            : Array.Empty<string>();
}

/// <summary>The pack in front of a seat and its picks so far: <c>mage.view.DraftPickView</c>.</summary>
/// <param name="Picking">The seat has a pack to pick from now.</param>
/// <param name="Timeout">Seconds left for this pick; 0 in the answer to a pick.</param>
public sealed record XmageDraftPick(IReadOnlyList<XmagePrinting> Booster, IReadOnlyList<XmagePrinting> Picks, bool Picking, int Timeout)
{
    public static XmageDraftPick? Read(JavaValue value)
        => value is JavaObject view && !view.IsNull
            ? new XmageDraftPick(
                XmagePrinting.ReadAll(view.TryField("booster", out var booster) ? booster : JavaValue.Null),
                XmagePrinting.ReadAll(view.TryField("picks", out var picks) ? picks : JavaValue.Null),
                view.TryField("picking", out var picking) && picking is JavaBoolean { Value: true },
                (int)(XmageLobby.OptionalInteger(view, "timeout") ?? 0))
            : null;
}

/// <summary>The payload of <c>DRAFT_INIT</c>, <c>DRAFT_PICK</c> and <c>DRAFT_UPDATE</c>: <c>mage.view.DraftClientMessage</c>.</summary>
public sealed record XmageDraftMessage(XmageDraftView? Draft, XmageDraftPick? Pick)
{
    public static XmageDraftMessage Read(JavaValue payload)
        => payload is JavaObject message && !message.IsNull
            ? new XmageDraftMessage(
                XmageDraftView.Read(message.TryField("draftView", out var view) ? view : JavaValue.Null),
                XmageDraftPick.Read(message.TryField("draftPickView", out var pick) ? pick : JavaValue.Null))
            : throw new XmageProtocolException("a draft push carried no DraftClientMessage");
}

/// <summary>A tournament as <c>tournamentFindById</c> and <c>TOURNAMENT_INIT</c>/<c>TOURNAMENT_UPDATE</c> show it: <c>mage.view.TournamentView</c>.</summary>
/// <param name="State">The tournament table's state in XMage's words: <c>Drafting</c>, <c>Constructing</c>, <c>Dueling</c>, <c>Finished</c>.</param>
/// <param name="ConstructionTime">Seconds for deck building.</param>
public sealed record XmageTournament(string Name, string Type, string State, int ConstructionTime,
    IReadOnlyList<XmageTournamentPlayer> Players, IReadOnlyList<XmageTournamentGame> Games, string RunningInfo,
    long? EndMillis)
{
    public static XmageTournament Read(JavaValue value)
    {
        if (value is not JavaObject view || view.IsNull) throw new XmageProtocolException("XMage sent no TournamentView");
        var players = view.TryField("players", out var list) && JavaCollections.TryItems(list, out var rows)
            ? rows.Select(row => XmageTournamentPlayer.Read(row.AsObject())).ToList()
            : new List<XmageTournamentPlayer>();
        var games = new List<XmageTournamentGame>();
        if (view.TryField("rounds", out var rounds) && JavaCollections.TryItems(rounds, out var roundList))
        {
            foreach (var round in roundList)
            {
                if (round.AsObject().TryField("games", out var inRound) && JavaCollections.TryItems(inRound, out var gameList))
                    games.AddRange(gameList.Select(game => XmageTournamentGame.Read(game.AsObject())));
            }
        }

        return new XmageTournament(
            XmageLobby.OptionalText(view, "tournamentName") ?? string.Empty,
            XmageLobby.OptionalText(view, "tournamentType") ?? string.Empty,
            XmageLobby.OptionalText(view, "tournamentState") ?? string.Empty,
            (int)(XmageLobby.OptionalInteger(view, "constructionTime") ?? 0),
            players, games,
            XmageLobby.OptionalText(view, "runningInfo") ?? string.Empty,
            XmageLobby.OptionalMillis(view, "endTime"));
    }
}

/// <summary>One player of a tournament: <c>mage.view.TournamentPlayerView</c>.</summary>
/// <param name="State">XMage's words for where the player stands: <c>Drafting</c>, <c>Dueling</c>, <c>Eliminated</c>, with extra information in parentheses.</param>
/// <param name="Results">The player's match results, one per round: <c>R1 Name [2-1] R2 Bye </c>.</param>
public sealed record XmageTournamentPlayer(string Name, string State, string Results, int Points, bool Quit)
{
    public static XmageTournamentPlayer Read(JavaObject row)
        => new(XmageLobby.OptionalText(row, "name") ?? string.Empty,
            XmageLobby.OptionalText(row, "state") ?? string.Empty,
            XmageLobby.OptionalText(row, "results") ?? string.Empty,
            (int)(XmageLobby.OptionalInteger(row, "points") ?? 0),
            row.TryField("quit", out var quit) && quit is JavaBoolean { Value: true });
}

/// <summary>One game of a tournament round: <c>mage.view.TournamentGameView</c>.</summary>
/// <param name="State">"Dueling (3:12)" while it runs, "Finished (12:40)" after it.</param>
/// <param name="Players">The two players as XMage writes them: <c>First - Second</c>.</param>
/// <param name="TableId">The table of the match the game belongs to.</param>
public sealed record XmageTournamentGame(int Round, Guid? MatchId, Guid? GameId, string State, string Result, string Players, Guid? TableId)
{
    public static XmageTournamentGame Read(JavaObject row)
        => new((int)(XmageLobby.OptionalInteger(row, "roundNum") ?? 0),
            XmageLobby.OptionalGuid(row, "matchId"),
            XmageLobby.OptionalGuid(row, "gameId"),
            XmageLobby.OptionalText(row, "state") ?? string.Empty,
            XmageLobby.OptionalText(row, "result") ?? string.Empty,
            XmageLobby.OptionalText(row, "players") ?? string.Empty,
            XmageLobby.OptionalGuid(row, "tableId"));
}
