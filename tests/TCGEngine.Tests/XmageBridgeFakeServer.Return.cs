// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using System.Collections.Concurrent;
using System.Net.Sockets;
using TCGEngine.XMage;

namespace TCGEngine.Tests;

/// <summary>
/// The fake server's side of a lost line: which line belongs to which user, cutting one, and XMage's
/// <c>User.onReconnect</c> for a sign-in that names an earlier line's session id as its restore id.
/// </summary>
/// <remarks>
/// XMage keeps a user whose line ended without <c>removeListener</c> (<c>DisconnectReason.LostConnection</c>) and hands
/// it to the next <c>connectUser</c> whose restore id is that line's session id (<c>Session.connectUserHandling</c>).
/// <c>onReconnect</c> then sends <c>JOINED_TABLE</c> for a waiting table, <c>START_GAME</c> and <c>GAME_INIT</c> for a
/// running game, and wakes the open question so that it is asked again. This fake does the same for the table it
/// created; it does not take a user over by host, which XMage also does for a guest of the same name from the same
/// address (<c>ANON_IDENTIFY_BY_HOST</c>).
/// </remarks>
internal sealed partial class FakeXmageServer
{
    internal sealed partial record FakeOptions
    {
        /// <summary>Close the invoker connection instead of answering this method, the way a server does with a class it cannot read.</summary>
        internal string? DropOnMethod { get; init; }

        /// <summary>Forget a user the moment its line ends, the way XMage does after its session timeout: a restore id then finds nobody.</summary>
        internal bool ForgetLostUsers { get; init; }
    }

    /// <summary>One <c>connectUser</c>: the name, the line's session id and the restore id it gave (empty for a new user).</summary>
    internal sealed record SignIn(string User, string SessionId, string RestoreId);

    private sealed class FakeLine(TcpClient client)
    {
        internal TcpClient Client { get; } = client;
        internal string? Listener { get; set; }
        internal string User { get; set; } = "?";
        internal string SessionId { get; set; } = string.Empty;
        internal bool SignedIn { get; set; }
    }

    private readonly ConcurrentQueue<SignIn> _signIns = new();
    private readonly ConcurrentDictionary<FakeLine, byte> _lines = new();
    private readonly ConcurrentDictionary<string, NetworkStream> _controlsByListener = new(StringComparer.Ordinal);
    private readonly ConcurrentDictionary<RemotingChannel, string> _callbackListener = new();

    /// <summary>The users XMage would still give back, by the session id of the line that held them.</summary>
    private readonly ConcurrentDictionary<string, string> _held = new(StringComparer.Ordinal);

    private Guid? _gameTable;
    private (string Method, byte[] Message)? _lastPrompt;
    private int _refusedDials;
    private int _reconnects;

    /// <summary>Close the invoker connection at the next call of this method instead of answering it; set while a test runs.</summary>
    internal string? DropOn { get; set; }

    private bool DropsOn(string? method) => method is not null && method == (DropOn ?? _options.DropOnMethod);

    /// <summary>How many lines of <paramref name="user"/> the fake still serves, callback sockets included.</summary>
    internal int OpenLines(string user)
    {
        var listeners = _lines.Keys.Where(line => line.User == user).Select(line => line.Listener).ToHashSet();
        return listeners.Count + _callbackListener.Values.Count(owner => listeners.Contains(owner));
    }

    /// <summary>Every sign-in, in order.</summary>
    internal IReadOnlyList<SignIn> SignIns => _signIns.ToArray();

    /// <summary>How many sign-ins got their user back (<c>User.onReconnect</c>).</summary>
    internal int Reconnects => Volatile.Read(ref _reconnects);

    /// <summary>While true, every new connection is closed at once: a server nobody can reach.</summary>
    internal bool Unreachable { get; set; }

    /// <summary>How many connections <see cref="Unreachable"/> turned away.</summary>
    internal int RefusedDials => Volatile.Read(ref _refusedDials);

    /// <summary>
    /// Closes every socket of a user's lines without a word, the way a broken network does: the invoker, the control
    /// channel and the callback sockets. XMage keeps the user, because no <c>removeListener</c> came.
    /// </summary>
    internal void Cut(string user)
    {
        foreach (var line in _lines.Keys.Where(line => line.User == user).ToList())
        {
            if (line.Listener is { } listener && _controlsByListener.TryRemove(listener, out var control)) control.Dispose();
            line.Client.Dispose();
        }
    }

    /// <summary>The bytes of one notice as they lie on a callback socket behind its greeting.</summary>
    internal static byte[] NoticePush(string message)
        => Push("SHOW_USERMESSAGE", null, XmageCalls.ArrayList(new JavaValue[] { JavaValue.Text("Title"), JavaValue.Text(message) }));

    /// <summary>A push no reader understands: its object starts with a type code that does not exist.</summary>
    internal void PushUnreadable()
    {
        var message = Push("GAME_UPDATE", Game, JavaValue.Null);
        message[Array.IndexOf(message, (byte)0x73)] = 0x3F;
        SendPush("GAME_UPDATE", message);
    }

    private bool RefusedDial(TcpClient client)
    {
        if (!Unreachable) return false;
        Interlocked.Increment(ref _refusedDials);
        client.Dispose();
        return true;
    }

    private void Observe(FakeLine line, string method, JavaObject request)
    {
        switch (method)
        {
            case "addListener" when request.Field("requestPayload") is JavaObject payload
                && payload.TryMapValue("listenerId", out var listener):
                line.Listener = listener.AsText();
                break;
            case "removeListener":
                // DisconnectedByUser: XMage takes the user off every table, there is nothing to come back to.
                _held.TryRemove(line.SessionId, out _);
                break;
            case var answer when answer.StartsWith("sendPlayer", StringComparison.Ordinal):
                _lastPrompt = null;
                break;
        }
    }

    private void SignedIn(FakeLine line, string user, IReadOnlyList<JavaValue> arguments)
    {
        line.User = user;
        line.SessionId = arguments[2].AsText();
        var restore = arguments[3].AsText();
        _signIns.Enqueue(new SignIn(user, line.SessionId, restore));
        _lines[line] = 0;
        var restored = restore.Length > 0 && _held.TryRemove(restore, out var heldUser) && heldUser == user;
        _held[line.SessionId] = user;
        if (!restored) return;
        Interlocked.Increment(ref _reconnects);
        // XMage runs onReconnect on its call executor, after connectUser has answered.
        new Thread(() => Reconnect(user)) { IsBackground = true, Name = "fake-xmage-reconnect" }.Start();
    }

    private void Reconnect(string user)
    {
        Thread.Sleep(100);
        try
        {
            if (_created is not { } table || table.Seats.All(seat => seat.PlayerName != user)) return;
            if (_gameTable != table.Id)
            {
                PushJoinedTable(table.Id);
                return;
            }

            PushStartGame(table.Id);
            PushGameInit();
            // sendPlayerString(game, user, ""): the open question is asked again.
            if (_lastPrompt is { } prompt) SendPush(prompt.Method, prompt.Message);
        }
        catch (Exception error)
        {
            _diagnostics.Enqueue($"reconnect pushes failed: {error.GetType().Name}: {error.Message}");
        }
    }

    private void LineEnded(FakeLine line)
    {
        _lines.TryRemove(line, out _);
        if (line.SignedIn) Interlocked.Decrement(ref _sessions);
        if (_options.ForgetLostUsers) _held.TryRemove(line.SessionId, out _);
        if (line.Listener is not { } listener) return;
        _controlsByListener.TryRemove(listener, out _);
        lock (_send)
        {
            foreach (var (channel, owner) in _callbackListener.ToArray())
            {
                if (owner != listener) continue;
                _callbackListener.TryRemove(channel, out _);
                _callbacks.Remove(channel);
                channel.Dispose();
            }
        }
    }

    private void RememberControl(string listener, NetworkStream stream) => _controlsByListener[listener] = stream;

    private void RememberCallback(string listener, RemotingChannel channel) => _callbackListener[channel] = listener;

    /// <summary>Asks each signed-in line that has no callback socket for one. Caller holds <c>_send</c>.</summary>
    private bool AskLinesWithoutCallback()
    {
        var served = _callbacks.Where(open => !open.IsClosed)
            .Select(open => _callbackListener.TryGetValue(open, out var owner) ? owner : null)
            .ToHashSet(StringComparer.Ordinal);
        var asked = false;
        var known = false;
        foreach (var (listener, control) in _controlsByListener)
        {
            if (!_lines.Keys.Any(line => line.SignedIn && line.Listener == listener)) continue;
            // A line that has its socket is known too: asking the last control channel as well would give it a second one.
            known = true;
            if (served.Contains(listener)) continue;
            try
            {
                control.WriteByte(Bisocket.CreateCallbackSocket);
                control.Flush();
                asked = true;
            }
            catch (Exception error) when (error is IOException or ObjectDisposedException)
            {
                _diagnostics.Enqueue($"control of {listener} is gone: {error.Message}");
            }
        }

        return asked || known;
    }

    private void RememberPrompt(string method, byte[] message)
    {
        if (XmageGame.PromptMethods.ContainsKey(method)) _lastPrompt = (method, message);
        else if (method == "GAME_OVER") _lastPrompt = null;
    }

    private string GameStartedAt(Guid tableId, string method)
    {
        _gameTable = tableId;
        return method;
    }
}
