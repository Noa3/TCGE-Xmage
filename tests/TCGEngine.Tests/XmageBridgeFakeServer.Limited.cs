// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.XMage;

namespace TCGEngine.Tests;

/// <summary>
/// The fake's tournament side: the calls of a Limited event (<c>MageServer.java</c>: roomCreateTournament,
/// roomJoinTournament, tournamentFindById, sendDraftCardPick) and the pushes XMage sends during one
/// (<c>User.java</c>: ccTournamentStarted, ccDraftStarted, ccConstruct; <c>DraftSession</c>: DRAFT_PICK).
/// The views are built with the field names of <c>Mage.Common/src/main/java/mage/view/</c>.
/// </summary>
internal sealed partial class FakeXmageServer
{
    private readonly List<(string Name, string Type)> _tournamentJoins = new();
    private readonly List<Guid> _picked = new();

    /// <summary>Every <c>roomJoinTournament</c>: the seat's name and player type.</summary>
    internal IReadOnlyList<(string Name, string Type)> TournamentJoins { get { lock (_tournamentJoins) return _tournamentJoins.ToList(); } }

    /// <summary>The cards picked with <c>sendDraftCardPick</c>.</summary>
    internal IReadOnlyList<Guid> Picked { get { lock (_picked) return _picked.ToList(); } }

    /// <summary>The tournament's state text <c>tournamentFindById</c> answers with (<c>Table.setState</c>'s words).</summary>
    internal string TournamentState { get; set; } = "Drafting";

    /// <summary>Each player's result line, by name (<c>TournamentImpl.addRoundResult</c>).</summary>
    internal Dictionary<string, (string Results, int Points)> TournamentResults { get; } = new();

    /// <summary>The games <c>tournamentFindById</c> lists: round, players "A - B", state, match table.</summary>
    internal List<(int Round, string Players, string State, Guid Table)> TournamentGames { get; } = new();

    internal static readonly Guid Tournament = new("bbbbbbbb-0000-0000-0000-000000000001");
    internal static readonly Guid Draft = new("bbbbbbbb-0000-0000-0000-000000000002");

    private bool AnswerLimited(string method, JavaObject request, string user, RemotingChannel channel)
    {
        switch (method)
        {
            case "roomCreateTournament":
            {
                if (_created is { } earlier) _tables.Add(earlier);
                var options = Arguments(request)[2].AsObject();
                var types = options.Field("playerTypes").AsObject().ListItems().Select(type => type.AsText()).ToList();
                var sets = options.Field("limitedOptions").AsObject().Field("sets").AsObject().ListItems().Select(set => set.AsText());
                _created = new XmageTable(Guid.NewGuid(), options.StringField("name"), $"0/{types.Count}", "WAITING",
                    "Waiting for players", options.StringField("tournamentType"), "Limited " + string.Join(" ", sets), user,
                    types.Select(type => new XmageSeat(null, string.Empty, type, null, null, null, null, null)).ToList(),
                    false, true, true, false, true, 0, 100, null, null, null, DateTimeOffset.UtcNow.ToUnixTimeMilliseconds());
                channel.WriteMessage(Answer(TableView(_created)));
                return true;
            }
            case "roomJoinTournament":
            {
                var arguments = Arguments(request);
                var name = arguments[3].AsText();
                var type = arguments[4].AsText();
                lock (_tournamentJoins) _tournamentJoins.Add((name, type));
                if (_created is { } table && TableArg(request, 2) == table.Id)
                {
                    var seats = table.Seats.ToList();
                    var free = seats.FindIndex(seat => seat.PlayerName.Length == 0 && seat.PlayerType == type);
                    if (free >= 0) seats[free] = seats[free] with { PlayerName = name, PlayerId = Guid.NewGuid() };
                    _created = table with { Seats = seats, State = seats.All(seat => seat.PlayerName.Length > 0) ? "READY_TO_START" : "WAITING" };
                }

                channel.WriteMessage(Answer(Boxed(true)));
                return true;
            }
            case "tournamentFindById":
                channel.WriteMessage(Answer(TournamentView()));
                return true;
            case "sendDraftCardPick":
                lock (_picked) _picked.Add(Arguments(request)[2].AsObject().TryGetGuid(out var card) ? card : Guid.Empty);
                channel.WriteMessage(Answer(DraftPickView(Array.Empty<(Guid, string, string)>(),
                    Picked.Select(id => (id, "M20", "1")).ToArray(), false, 0)));
                return true;
            default:
                return false;
        }
    }

    private static JavaClassDesc ViewClass(string name, params (string Name, char Type, string? Class)[] fields)
        => new(name, 1, JavaClassFlag.Serializable, fields
            .OrderBy(field => field.Type == JavaFieldType.Object ? 1 : 0).ThenBy(field => field.Name, StringComparer.Ordinal)
            .Select(field => field.Class is null ? new JavaFieldDesc(field.Type, field.Name) : new JavaFieldDesc(field.Type, field.Name, field.Class))
            .ToList());

    private const char O = JavaFieldType.Object;

    private static readonly JavaClassDesc TournamentViewClass = ViewClass("mage.view.TournamentView",
        ("tournamentName", O, "Ljava/lang/String;"), ("tournamentType", O, "Ljava/lang/String;"),
        ("tournamentState", O, "Ljava/lang/String;"), ("runningInfo", O, "Ljava/lang/String;"),
        ("constructionTime", JavaFieldType.Int32, null), ("players", O, "Ljava/util/List;"), ("rounds", O, "Ljava/util/List;"));

    private static readonly JavaClassDesc TournamentPlayerViewClass = ViewClass("mage.view.TournamentPlayerView",
        ("name", O, "Ljava/lang/String;"), ("state", O, "Ljava/lang/String;"), ("results", O, "Ljava/lang/String;"),
        ("points", JavaFieldType.Int32, null), ("quit", JavaFieldType.Boolean, null));

    private static readonly JavaClassDesc RoundViewClass = ViewClass("mage.view.RoundView", ("games", O, "Ljava/util/List;"));

    private static readonly JavaClassDesc TournamentGameViewClass = ViewClass("mage.view.TournamentGameView",
        ("roundNum", JavaFieldType.Int32, null), ("state", O, "Ljava/lang/String;"), ("result", O, "Ljava/lang/String;"),
        ("players", O, "Ljava/lang/String;"), ("tableId", O, "Ljava/util/UUID;"));

    private static readonly JavaClassDesc DraftPickViewClass = ViewClass("mage.view.DraftPickView",
        ("booster", O, "Lmage/view/SimpleCardsView;"), ("picks", O, "Lmage/view/SimpleCardsView;"),
        ("picking", JavaFieldType.Boolean, null), ("timeout", JavaFieldType.Int32, null));

    private static readonly JavaClassDesc DraftViewClass = ViewClass("mage.view.DraftView",
        ("setCodes", O, "Ljava/util/List;"), ("boosterNum", JavaFieldType.Int32, null), ("cardNum", JavaFieldType.Int32, null),
        ("players", O, "Ljava/util/List;"));

    private static readonly JavaClassDesc DraftClientMessageClass = ViewClass("mage.view.DraftClientMessage",
        ("draftView", O, "Lmage/view/DraftView;"), ("draftPickView", O, "Lmage/view/DraftPickView;"));

    private JavaObject TournamentView()
    {
        var players = (_created?.Seats ?? Array.Empty<XmageSeat>()).Where(seat => seat.PlayerName.Length > 0)
            .Select(seat => (JavaValue)JavaObject.WithDefaults(TournamentPlayerViewClass)
                .SetField("name", JavaValue.Text(seat.PlayerName))
                .SetField("state", JavaValue.Text(TournamentState))
                .SetField("results", JavaValue.Text(TournamentResults.TryGetValue(seat.PlayerName, out var row) ? row.Results : string.Empty))
                .SetField("points", JavaValue.Int(TournamentResults.TryGetValue(seat.PlayerName, out var points) ? points.Points : 0))
                .SetField("quit", JavaValue.Bool(false)))
            .ToList();
        var rounds = TournamentGames.GroupBy(game => game.Round).OrderBy(round => round.Key)
            .Select(round => (JavaValue)JavaObject.WithDefaults(RoundViewClass).SetField("games", XmageCalls.ArrayList(round
                .Select(game => (JavaValue)JavaObject.WithDefaults(TournamentGameViewClass)
                    .SetField("roundNum", JavaValue.Int(game.Round))
                    .SetField("state", JavaValue.Text(game.State))
                    .SetField("result", JavaValue.Text(string.Empty))
                    .SetField("players", JavaValue.Text(game.Players))
                    .SetField("tableId", XmageCalls.Uuid(game.Table)))
                .ToList())))
            .ToList();
        return JavaObject.WithDefaults(TournamentViewClass)
            .SetField("tournamentName", JavaValue.Text(_created?.Name ?? string.Empty))
            .SetField("tournamentType", JavaValue.Text(_created?.GameType ?? string.Empty))
            .SetField("tournamentState", JavaValue.Text(TournamentState))
            .SetField("runningInfo", JavaValue.Text(string.Empty))
            .SetField("constructionTime", JavaValue.Int(600))
            .SetField("players", XmageCalls.ArrayList(players))
            .SetField("rounds", XmageCalls.ArrayList(rounds));
    }

    internal static JavaObject SimpleCards(params (Guid Id, string Set, string Number)[] cards)
        => XmageCalls.HashMap(cards.Select(card => (card.Id.ToString(), (JavaValue)JavaObject.WithDefaults(XmageGameClasses.SimpleCardView)
            .SetField("id", XmageCalls.Uuid(card.Id))
            .SetField("expansionSetCode", JavaValue.Text(card.Set))
            .SetField("cardNumber", JavaValue.Text(card.Number)))).ToList());

    private static JavaObject DraftPickView((Guid, string, string)[] booster, (Guid, string, string)[] picks, bool picking, int timeout)
        => JavaObject.WithDefaults(DraftPickViewClass)
            .SetField("booster", SimpleCards(booster))
            .SetField("picks", SimpleCards(picks))
            .SetField("picking", JavaValue.Bool(picking))
            .SetField("timeout", JavaValue.Int(timeout));

    private JavaObject TableMessage(Guid? current, Guid? parent, JavaObject? deck = null, int time = 0, Guid? game = null)
        => JavaObject.WithDefaults(XmageGameClasses.TableClientMessage)
            .SetField("flag", JavaValue.Bool(false))
            .SetField("time", JavaValue.Int(time))
            .SetField("currentTableId", current is { } table ? XmageCalls.Uuid(table) : JavaValue.Null)
            .SetField("parentTableId", parent is { } up ? XmageCalls.Uuid(up) : JavaValue.Null)
            .SetField("gameId", game is { } id ? XmageCalls.Uuid(id) : JavaValue.Null)
            .SetField("playerId", XmageCalls.Uuid(Seat))
            .SetField("deck", deck is null ? JavaValue.Null : deck);

    /// <summary><c>ccTournamentStarted</c>: the push names the tournament, its payload the table.</summary>
    internal void PushTournamentStarted()
    {
        _created = _created! with { State = "STARTING" };
        SendPush("START_TOURNAMENT", Push("START_TOURNAMENT", Tournament, TableMessage(_created.Id, null)));
    }

    internal void PushDraftStarted()
    {
        _created = _created! with { State = "DRAFTING" };
        SendPush("START_DRAFT", Push("START_DRAFT", Draft, TableMessage(_created.Id, null)));
    }

    /// <summary>A pack in front of the seat: <c>DRAFT_PICK</c> with a <c>DraftClientMessage</c>.</summary>
    internal void PushDraftPick(int pack, int pick, int timeout, params (Guid Id, string Set, string Number)[] booster)
        => SendPush("DRAFT_PICK", Push("DRAFT_PICK", Draft, JavaObject.WithDefaults(DraftClientMessageClass)
            .SetField("draftView", JavaObject.WithDefaults(DraftViewClass)
                .SetField("setCodes", XmageCalls.ArrayList(new JavaValue[] { JavaValue.Text("M20"), JavaValue.Text("M20"), JavaValue.Text("M20") }))
                .SetField("boosterNum", JavaValue.Int(pack))
                .SetField("cardNum", JavaValue.Int(pick))
                .SetField("players", XmageCalls.ArrayList(Array.Empty<JavaValue>())))
            .SetField("draftPickView", DraftPickView(booster, Picked.Select(id => (id, "M20", "1")).ToArray(), true, timeout))));

    /// <summary><c>ccConstruct</c>: the pool as a deck whose cards all sit in the sideboard.</summary>
    internal void PushConstruct(int time, params (Guid Id, string Set, string Number)[] pool)
    {
        _created = _created! with { State = "CONSTRUCTING" };
        SendPush("CONSTRUCT", Push("CONSTRUCT", _created.Id, TableMessage(_created.Id, null,
            JavaObject.WithDefaults(XmageGameClasses.DeckView)
                .SetField("name", JavaValue.Text("Pool"))
                .SetField("cards", SimpleCards())
                .SetField("sideboard", SimpleCards(pool)), time)));
    }

    /// <summary>The <c>START_GAME</c> of a tournament match: the match's own table, the tournament's as its parent.</summary>
    internal void PushTournamentGame(Guid matchTable)
        => SendPush("START_GAME", Push("START_GAME", Game, TableMessage(matchTable, _created!.Id, game: Game)));
}
