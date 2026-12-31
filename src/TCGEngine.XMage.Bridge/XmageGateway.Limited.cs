// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.XMage;

namespace TCGEngine.XMage.Bridge;

// The pushes and calls of the deck step between two games, of drafts, sealed pools and tournaments. The calls are
// MageServer.java's (Mage.Common/src/main/java/mage/interfaces/MageServer.java), with the arguments in its order; the
// pushes are User.java's cc* methods and the callbacks XMage's own client answers in CallbackClientImpl.java.
public sealed partial class XmageGateway
{
    /// <summary><c>SIDEBOARD</c>: XMage waits for this seat's deck before the next game of a match (table id, push).</summary>
    public event Action<Guid, XmageTableMessage>? SideboardRequested;

    /// <summary><c>CONSTRUCT</c>: a Limited tournament waits for this seat's deck from its pool (tournament table id, push).</summary>
    public event Action<Guid, XmageTableMessage>? ConstructRequested;

    /// <summary><c>START_TOURNAMENT</c>: the tournament began and waits for <see cref="JoinTournament"/> (tournament id, push).</summary>
    public event Action<Guid, XmageTableMessage>? TournamentStarted;

    /// <summary><c>START_DRAFT</c>: the draft began and waits for <see cref="JoinDraft"/> (draft id, push).</summary>
    public event Action<Guid, XmageTableMessage>? DraftStarted;

    /// <summary><c>DRAFT_INIT</c>, <c>DRAFT_PICK</c>, <c>DRAFT_UPDATE</c> (draft id, push, method).</summary>
    public event Action<Guid, XmageDraftMessage, string>? DraftChanged;

    /// <summary><c>DRAFT_OVER</c> (draft id).</summary>
    public event Action<Guid>? DraftEnded;

    /// <summary><c>TOURNAMENT_INIT</c>/<c>TOURNAMENT_UPDATE</c>/<c>TOURNAMENT_OVER</c>: the tournament's view changed (tournament id).</summary>
    public event Action<Guid>? TournamentChanged;

    /// <summary>
    /// <c>START_GAME</c> of a tournament's match: game, seat, the match's table and the tournament's table
    /// (<c>parentTableId</c>). Routed here and not to <see cref="GameStarted"/>, whose readers know only their own tables.
    /// </summary>
    public event Action<Guid, Guid, Guid, Guid>? TournamentGameStarted;

    private bool RouteLimited(XmageCallback callback)
    {
        try
        {
            return RouteLimitedPush(callback);
        }
        catch (Exception error) when (error is XmageProtocolException or JavaStreamException or InvalidOperationException
                                          or InvalidCastException or FormatException)
        {
            // A push of an event this bridge cannot read is said, not the end of the session.
            UnclaimedNotice?.Invoke(new BridgeNotice("XMage event", $"{callback.Method} could not be read: {error.Message}"));
            return true;
        }
    }

    private bool RouteLimitedPush(XmageCallback callback)
    {
        switch (callback.Method)
        {
            case "SIDEBOARD" when callback.ObjectId is { } table:
                if (TryTableMessage(callback) is { } sideboard) SideboardRequested?.Invoke(table, sideboard);
                // The plain event after it: a reader without a sideboard step keeps the deck as it is.
                SideboardingStarted?.Invoke(table);
                TablesChanged?.Invoke();
                return true;
            case "CONSTRUCT" when callback.ObjectId is { } constructing && TryTableMessage(callback) is { } construct:
                ConstructRequested?.Invoke(constructing, construct);
                return true;
            case "START_TOURNAMENT" when callback.ObjectId is { } tournament && TryTableMessage(callback) is { } started:
                TournamentStarted?.Invoke(tournament, started);
                return true;
            case "START_DRAFT" when callback.ObjectId is { } draft && TryTableMessage(callback) is { } drafting:
                DraftStarted?.Invoke(draft, drafting);
                return true;
            case "DRAFT_INIT" or "DRAFT_PICK" or "DRAFT_UPDATE" when callback.ObjectId is { } draftId && callback.Payload is not null:
                XmageDraftMessage message;
                try
                {
                    message = XmageDraftMessage.Read(callback.Payload);
                }
                catch (Exception error) when (error is XmageProtocolException or JavaStreamException)
                {
                    UnclaimedNotice?.Invoke(new BridgeNotice("XMage draft", $"a draft push could not be read: {error.Message}"));
                    return true;
                }

                DraftChanged?.Invoke(draftId, message, callback.Method);
                return true;
            case "DRAFT_OVER" when callback.ObjectId is { } over:
                DraftEnded?.Invoke(over);
                return true;
            case "TOURNAMENT_INIT" or "TOURNAMENT_UPDATE" or "TOURNAMENT_OVER" when callback.ObjectId is { } changed:
                TournamentChanged?.Invoke(changed);
                return true;
            case "START_GAME" when TryTableMessage(callback) is { ParentTableId: { } parent, CurrentTableId: { } match, PlayerId: { } seat }
                && callback.ObjectId is { } game:
                TournamentGameStarted?.Invoke(game, seat, match, parent);
                TablesChanged?.Invoke();
                return true;
            default:
                return false;
        }
    }

    private static XmageTableMessage? TryTableMessage(XmageCallback callback)
    {
        if (callback.Payload is null) return null;
        try
        {
            return XmageTableMessage.Read(callback.Payload);
        }
        catch (Exception error) when (error is XmageProtocolException or JavaStreamException or InvalidCastException)
        {
            return null;
        }
    }

    /// <summary>Opens a tournament table: <c>roomCreateTournament(session, room, TournamentOptions)</c>.</summary>
    public XmageTable CreateTournament(JavaObject options)
    {
        using var request = OpenNoticeWindow();
        try
        {
            return XmageTable.Read(Call("roomCreateTournament",
                XmageCalls.StringArgument(_session.SessionId),
                XmageCalls.UuidArgument(MainRoomId),
                (options, "mage.game.tournament.TournamentOptions")).AsObject());
        }
        catch (Exception error) when (error is XmageRejectException or InvalidCastException or JavaStreamException)
        {
            throw new XmageRejectException(error.GetType().Name,
                request.Take("XMage did not open the event and sent no reason."), "roomCreateTournament");
        }
    }

    /// <summary>
    /// Takes a seat at a tournament table: <c>roomJoinTournament(session, room, table, name, type, skill, deck, password)</c>.
    /// A Limited event takes no deck (null); a computer seat is joined by the table's owner under its own name.
    /// </summary>
    public bool JoinTournamentTable(Guid tableId, string name, string playerType, int skill, XmageDeck? deck, string password,
        out string? refusal)
    {
        using var request = OpenNoticeWindow();
        JavaValue answer;
        try
        {
            answer = Call("roomJoinTournament",
                XmageCalls.StringArgument(_session.SessionId),
                XmageCalls.UuidArgument(MainRoomId),
                XmageCalls.UuidArgument(tableId),
                XmageCalls.StringArgument(name),
                (new JavaEnum(XmageClasses.PlayerType, playerType), "mage.players.PlayerType"),
                (Boxed(skill), "int"),
                (deck is null ? JavaValue.Null : deck.ToDeckCardLists(), "mage.cards.decks.DeckCardLists"),
                XmageCalls.StringArgument(password));
        }
        catch (XmageRejectException error)
        {
            refusal = error.ServerMessage is { Length: > 0 } words ? words : request.Take($"XMage did not seat {name} at the event.");
            return false;
        }

        if (RemotingChannel.ReadBoolean(answer, "roomJoinTournament"))
        {
            refusal = null;
            return true;
        }

        refusal = request.Take($"XMage did not seat {name} at the event.");
        return false;
    }

    /// <summary>Starts a full tournament table: <c>tournamentStart(session, room, table)</c>.</summary>
    public bool StartTournament(Guid tableId, out string? refusal)
    {
        using var request = OpenNoticeWindow();
        if (RemotingChannel.ReadBoolean(Call("tournamentStart",
                XmageCalls.StringArgument(_session.SessionId),
                XmageCalls.UuidArgument(MainRoomId),
                XmageCalls.UuidArgument(tableId)), "tournamentStart"))
        {
            refusal = null;
            return true;
        }

        refusal = request.Take("XMage did not start the event: every seat has to be taken first.");
        return false;
    }

    /// <summary>Says this seat is at the started tournament: <c>tournamentJoin(tournament, session)</c>. XMage starts when every person has.</summary>
    public void JoinTournament(Guid tournamentId)
        => Call("tournamentJoin", XmageCalls.UuidArgument(tournamentId), XmageCalls.StringArgument(_session.SessionId));

    /// <summary>The tournament's public view: <c>tournamentFindById(tournament)</c>.</summary>
    public XmageTournament ReadTournament(Guid tournamentId)
        => XmageTournament.Read(Call("tournamentFindById", XmageCalls.UuidArgument(tournamentId)));

    /// <summary>Leaves a started tournament: <c>tournamentQuit(tournament, session)</c>. XMage gives a drafting seat to a draft bot.</summary>
    public void QuitTournament(Guid tournamentId)
        => Call("tournamentQuit", XmageCalls.UuidArgument(tournamentId), XmageCalls.StringArgument(_session.SessionId));

    /// <summary>Takes the seat at the started draft: <c>draftJoin(draft, session)</c>.</summary>
    public void JoinDraft(Guid draftId)
        => Call("draftJoin", XmageCalls.UuidArgument(draftId), XmageCalls.StringArgument(_session.SessionId));

    /// <summary>Leaves a draft: <c>draftQuit(draft, session)</c>.</summary>
    public void QuitDraft(Guid draftId)
        => Call("draftQuit", XmageCalls.UuidArgument(draftId), XmageCalls.StringArgument(_session.SessionId));

    /// <summary>Confirms that the pack arrived, or XMage sends it again: <c>draftSetBoosterLoaded(draft, session)</c>.</summary>
    public void BoosterLoaded(Guid draftId)
        => Call("draftSetBoosterLoaded", XmageCalls.UuidArgument(draftId), XmageCalls.StringArgument(_session.SessionId));

    /// <summary>
    /// Picks a card: <c>sendDraftCardPick(draft, session, card, hidden)</c>, with no hidden cards (the set is the
    /// client's own display filter). The answer is the seat's picks after the pick, or null when XMage refused it.
    /// </summary>
    public XmageDraftPick? Pick(Guid draftId, Guid cardId)
        => XmageDraftPick.Read(Call("sendDraftCardPick",
            XmageCalls.UuidArgument(draftId),
            XmageCalls.StringArgument(_session.SessionId),
            XmageCalls.UuidArgument(cardId),
            (JavaObject.WithDefaults(XmageClasses.EmptySet), "java.util.Set")));
}
