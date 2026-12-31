// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;
using TCGEngine.Server;
using TCGEngine.XMage;
using TCGEngine.XMage.Bridge;
using Xunit;

namespace TCGEngine.Tests;

/// <summary>
/// How a game at an XMage table ends for the one who is looking: from XMage's own words, for every seat and for a watcher.
/// </summary>
public sealed class XmageGameRoomTests
{
    private static readonly Guid Third = Guid.Parse("77777777-7777-7777-7777-777777777701");
    private static readonly Guid Fourth = Guid.Parse("77777777-7777-7777-7777-777777777702");

    /// <summary>A room fed directly with pushes, and everything it sends to the client.</summary>
    private static (XmageGameRoom Room, List<ServerMessage> Sent) Room(bool watching = false)
    {
        var sent = new List<ServerMessage>();
        return (new XmageGameRoom("table", Guid.NewGuid(), XmageGameFixture.GameId, watching ? null : XmageGameFixture.MyId,
            _ => JavaValue.Null, sent.Add), sent);
    }

    private static JavaObject View(bool watching, params (Guid Id, string Name)[] others)
    {
        var view = XmageGameFixture.TableView(others: others);
        return watching ? view.SetField("myPlayerId", JavaValue.Null) : view;
    }

    private static void Push(XmageGameRoom room, string method, JavaObject payload)
    {
        var bytes = new MemoryStream();
        var writer = new JavaStreamWriter(bytes);
        writer.WriteStreamHeader();
        writer.WriteValue(payload);
        room.Handle(XmageGame.Read(new XmageCallback(method, 1L, XmageGameFixture.GameId,
            new JavaStreamReader(new MemoryStream(bytes.ToArray(), writable: false)).ReadObject(), "session+listener",
            OnewayInvocation: true, OnewayPayload: true)));
    }

    private static JavaObject Sentence(string text, JavaObject view)
        => XmageGameFixture.Message(message => message.SetField("message", JavaValue.Text(text)), view);

    [Theory]
    [InlineData("Player Opponent is the winner", false, "Opponent", 1, MatchOutcomeKinds.SeatWins, MatchOutcome.PlayerBWin)]
    [InlineData("Player Me is the winner", true, "Me", 0, MatchOutcomeKinds.SeatWins, MatchOutcome.PlayerAWin)]
    // A sentence that names nobody at the table names nobody: the summary still says who lost a duel.
    [InlineData("Player Somebody is the winner", false, null, -1, null, MatchOutcome.PlayerBWin)]
    public void XmageDuelEndsWithTheWinnerXmageNames(string verdict, bool won, string? winner, int seat, string? kind, MatchOutcome outcome)
    {
        var (room, sent) = Room();
        Push(room, "GAME_INIT", View(watching: false));
        Push(room, "GAME_OVER", Sentence(verdict, View(watching: false)));
        // The players' summary is still to come; the client is told once, with all of it.
        Assert.DoesNotContain(sent, message => message is MatchOverMessage);
        Assert.False(room.IsOver);

        Push(room, "END_GAME_INFO", XmageGameFixture.GameEnd(won));
        var over = Assert.Single(sent.OfType<MatchOverMessage>());
        Assert.True(room.IsOver);
        Assert.Equal(winner is null ? Array.Empty<string>() : new[] { winner }, over.Winners);
        Assert.Equal(winner is null ? null : new[] { seat }, over.WinnerSeats);
        Assert.Equal(kind, over.Kind);
        Assert.Equal(outcome, sent.OfType<ViewMessage>().Last().View!.Outcome);
    }

    [Fact]
    public void XmageFreeForAllTellsALoserWhoWon()
    {
        var others = new[] { (Third, "Third"), (Fourth, "Fourth") };
        var (room, sent) = Room();
        Push(room, "GAME_INIT", View(watching: false, others));
        Push(room, "GAME_OVER", Sentence("Player Fourth is the winner", View(watching: false, others)));
        Push(room, "END_GAME_INFO", XmageGameFixture.GameEnd(won: false, others));

        var over = Assert.Single(sent.OfType<MatchOverMessage>());
        Assert.Equal(new[] { "Fourth" }, over.Winners);
        Assert.Equal(new[] { 3 }, over.WinnerSeats);
        Assert.Equal(MatchOutcomeKinds.Concluded, over.Kind);
        Assert.Contains("You lost the game on turn 7.", over.Detail);
        // PlayerAWin and PlayerBWin are about duels; four seats have no such outcome.
        Assert.Null(sent.OfType<ViewMessage>().Last().View!.Outcome);
    }

    [Fact]
    public void XmageWatcherSeesTheEndAlthoughXmageSendsTheSummaryToThePlayersOnly()
    {
        var (room, sent) = Room(watching: true);
        Push(room, "GAME_INIT", View(watching: true));
        Push(room, "GAME_OVER", Sentence("Player Opponent is the winner", View(watching: true)));

        var over = Assert.Single(sent.OfType<MatchOverMessage>());
        Assert.True(room.IsOver);
        Assert.Equal(new[] { "Opponent" }, over.Winners);
        Assert.Equal("Player Opponent is the winner", over.Detail);
        Assert.Equal(MatchOutcome.PlayerBWin, sent.OfType<ViewMessage>().Last().View!.Outcome);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void XmageDrawHasNoWinner(bool watching)
    {
        var (room, sent) = Room(watching);
        Push(room, "GAME_INIT", View(watching));
        Push(room, "GAME_OVER", Sentence("Game is a draw", View(watching)));
        if (!watching)
            Push(room, "END_GAME_INFO", XmageGameFixture.GameEnd(won: false)
                .SetField("gameInfo", JavaValue.Text("Game is a draw on Turn 7.")));

        var over = Assert.Single(sent.OfType<MatchOverMessage>());
        Assert.Empty(over.Winners);
        Assert.Null(over.WinnerSeats);
        Assert.Equal(MatchOutcomeKinds.Draw, over.Kind);
        Assert.Equal(MatchOutcome.Draw, sent.OfType<ViewMessage>().Last().View!.Outcome);
    }
}
