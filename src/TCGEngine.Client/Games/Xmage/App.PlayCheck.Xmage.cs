// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using Godot;
using TCGEngine.Client.Net;
using TCGEngine.Client.Presentation;
using TCGEngine.Core;
using TCGEngine.Server;
using TCGEngine.XMage.Bridge;

namespace TCGEngine.Client;

/// <summary>
/// The XMage part of <c>--play-check</c>: the connect window, and with <c>--play-check-server=&lt;host:port&gt;</c> a whole
/// match on that XMage server, at an own table against a bot. Only for a server of one's own: it fills a table and plays.
/// </summary>
public partial class App
{
    private const string CheckDeck = "4 Grizzly Bears (8ED) 256\n4 Goblin Piker (M10) 140\n4 Centaur Courser (M10) 172\n4 Hill Giant (8ED) 194\n"
        + "4 Craw Wurm (8ED) 239\n4 Lightning Bolt (LEA) 161\n4 Volcanic Hammer (8ED) 231\n4 Shock (6ED) 206\n14 Forest (AKH) 267\n14 Mountain (AKH) 264\n";

    private async Task<bool> PlayCheckXmage()
    {
        if (!await PlayCheckOnline()) return false;
        if (PlayCheckArg("play-check-server") is not { Length: > 0 } server) return true;
        if (PlayCheckFind<OptionButton>("ServerPreset") is not { } servers || PlayCheckFind<LineEdit>("ServerAddress") is not { } address
            || PlayCheckFind<LineEdit>("DisplayName") is not { } name) return false;
        for (var i = 0; i < servers.ItemCount; i++)
            if (servers.GetItemMetadata(i).AsString() == ConnectTargets.CustomId) { servers.Select(i); servers.EmitSignal(OptionButton.SignalName.ItemSelected, i); }
        address.Text = server; address.EmitSignal(LineEdit.SignalName.TextChanged, server);
        // A guest whose last connection broke off is still known to the server for minutes: every run takes a name of its own.
        name.Text = PlayCheckArg("play-check-name") ?? "check_" + NewId()[..6].ToLowerInvariant(); name.EmitSignal(LineEdit.SignalName.TextChanged, name.Text);
        await PlayCheckWait(300);
        if (!PlayCheckPress("ConnectServer")) return false;
        if (!await PlayCheckWaitFor(() => _model.SessionId.Length > 0 && _model.AvailableGameFormats.Count > 0 && _lobbyScreen is not null, 90))
        {
            GD.Print("PLAY_CHECK: no lobby on ", server, ": ", PlayCheckFind<Label>("LoginNotice")?.Text ?? "");
            return false;
        }
        GD.Print("PLAY_CHECK: connected to ", server, ", server ", _model.ServerVersion);
        await PlayCheckWait(2000);
        await PlayCheckShot("lobby");

        var format = _model.AvailableGameFormats.FirstOrDefault(offered => offered.Contains("Freeform Unlimited", StringComparison.Ordinal) && offered.StartsWith("Constructed", StringComparison.Ordinal))
            ?? _model.AvailableGameFormats[0];
        await SendAsync(new CreateLobbyMessage
        {
            RequestId = NewId(), Name = "Package check", Format = LobbyFormat.Duel, GameFormat = format, MaxPlayers = 2, AllowSpectators = false,
            BotSeats = _model.BotSeatMode == BotSeatModes.Reserved ? 1 : 0, MulliganRule = "auto", WinsNeeded = 1, PlayerClockMinutes = 25,
        });
        if (!await PlayCheckStep("table", () => _model.Room.LobbyId.Length > 0 && _model.Room.Seats.Count == 2)) return false;
        var table = _model.Room.LobbyId;
        var known = _model.AvailableDecks;
        await SendAsync(new ImportDeckMessage { RequestId = NewId(), LobbyId = table, Name = "Check", Text = CheckDeck });
        if (!await PlayCheckStep("own deck", () => _model.AvailableDecks.Except(known).Any())) return false;
        // XMage seats a player together with the deck.
        await SendAsync(new ChooseDeckMessage { RequestId = NewId(), LobbyId = table, DeckId = _model.AvailableDecks.Except(known).First() });
        if (!await PlayCheckStep("own seat", () => _model.Room.Seats.Any(seat => seat.SessionId == _model.SessionId))) return false;
        var other = _model.Room.Seats.First(seat => seat.SessionId != _model.SessionId).Index;
        await SendAsync(new SetSeatBotMessage { RequestId = NewId(), LobbyId = table, Seat = other, IsBot = true });
        if (!await PlayCheckStep("bot", () => _model.Room.Seats.Any(seat => seat.Index == other && seat.IsBot))) return false;
        await SendAsync(new ImportDeckMessage { RequestId = NewId(), LobbyId = table, Name = "Check bot", Text = CheckDeck, TargetSeat = other });
        if (!await PlayCheckStep("bot's deck", () => _model.Room.Seats.Any(seat => seat.Index == other && !string.IsNullOrEmpty(seat.DeckId)))) return false;
        await SendAsync(new SetReadyMessage { RequestId = NewId(), LobbyId = table, Ready = true });
        if (!await PlayCheckStep("ready", () => _model.Room.ReadyToStart)) return false;
        await PlayCheckShot("room");
        await SendAsync(new StartMatchMessage { RequestId = NewId(), LobbyId = table });
        _playCheckAutopilot = PlayCheckXmageSeat;
        return await PlayCheckMatch();
    }

    private async Task<bool> PlayCheckStep(string step, Func<bool> done)
    {
        if (await PlayCheckWaitFor(done, 40)) return true;
        GD.Print("PLAY_CHECK: the ", step, " did not come: ", _status.Text);
        await PlayCheckShot("stopped");
        return false;
    }

    private readonly XmageHostBotMemory _checkMemory = new();
    private PlayerView? _checkAnswered;
    private DateTime _checkAnsweredAt;

    /// <summary>Plays the own seat like the bridge's bots do, from the same view this client shows, for some moves.</summary>
    private async Task PlayCheckXmageSeat(int moves)
    {
        for (var i = 0; i < moves * 10 && _matchOver is null; i++)
        {
            await Task.Delay(50);
            if (_model.Game is not { Outcome: null } view) continue;
            var again = ReferenceEquals(view, _checkAnswered);
            // One move per view. A view nothing followed for 20 seconds gets the question's own default, as at a bot's seat.
            if (again && DateTime.UtcNow - _checkAnsweredAt < TimeSpan.FromSeconds(20)) continue;
            var move = again ? XmageHostBotPolicy.Default(view, view.PendingDecisions.FirstOrDefault(), "nothing followed") : XmageHostBotPolicy.Decide(view, _checkMemory);
            _checkAnswered = view; _checkAnsweredAt = DateTime.UtcNow;
            switch (move)
            {
                case XmageBotMove.Act act: await SendAsync(new SubmitActionMessage { RequestId = NewId(), Action = act.Action }); break;
                case XmageBotMove.Answer answer: await SendAsync(new SubmitDecisionMessage { RequestId = NewId(), DecisionId = answer.Decision, SelectedOptionIds = answer.Options }); break;
                case XmageBotMove.Concede concede:
                    GD.Print("PLAY_CHECK: gave up: ", concede.Why);
                    await SendAsync(new ConcedeMessage { RequestId = NewId() });
                    return;
            }
        }
    }
}
