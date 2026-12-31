// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.XMage;

namespace TCGEngine.XMage.Bridge;

/// <summary>
/// Getting a lost line back: the same XMage user on a new connection, signed in with the old line's session id.
/// </summary>
/// <remarks>
/// <para>
/// <b>What XMage offers.</b> A lost line does not take the user off its tables: XMage marks it disconnected and keeps
/// its seats and games for three minutes (<c>User.onLostConnection</c> with <c>LostConnection</c>,
/// <c>UserManagerImpl.checkExpired</c>). A <c>connectUser</c> whose restore id is the old line's session id takes
/// that user over, drops the old line's session, and runs <c>User.onReconnect</c>: <c>JOINED_TABLE</c> for every
/// table, <c>START_GAME</c> plus <c>GAME_INIT</c> for every running game, and an empty string to the open question,
/// which makes XMage ask it again. Chats and watched games are not kept (<c>onLostConnection</c> removes them), so the
/// owner joins those again.
/// </para>
/// <para>
/// <b>The gateway stays, the line changes.</b> Rooms, bots and the session's handlers hold this object, not the line,
/// so swapping the line underneath keeps every subscription and every closure that sends a game call.
/// </para>
/// <para>
/// <b>Never a goodbye on a lost line.</b> The old line is dropped without <c>removeListener</c>, which XMage reads
/// as the player leaving every table.
/// </para>
/// </remarks>
public sealed partial class XmageGateway
{
    private int _restoring;

    /// <summary>The method whose call found the line broken, for the version rule.</summary>
    private string? _dyingCall;
    private int _lostRaised;

    /// <summary>
    /// Whether this user sits somewhere XMage keeps for it (a table, a game). Set by the owner; a line lost while it
    /// answers false ends as before, because there is nothing to come back to.
    /// </summary>
    public Func<bool>? HoldsSeat { get; set; }

    /// <summary>True while the line is lost and being restored. Calls are refused meanwhile, in words.</summary>
    public bool IsRestoring => Volatile.Read(ref _restoring) != 0;

    /// <summary>How many times the line was restored.</summary>
    public int Restorations => Volatile.Read(ref _restorations);

    private int _restorations;

    /// <summary>The session id XMage keeps this user under: what a later sign-in gives as its restore id.</summary>
    public string RestoreSessionId => _session.SessionId;

    /// <summary>Raised once when a line is lost that the gateway restores, with the reason. The seat is held meanwhile.</summary>
    public event Action<string>? LineRestoring;

    /// <summary>Raised when the new line is signed in and its pump runs. XMage's repeated pushes are on their way.</summary>
    public event Action? LineRestored;

    /// <summary>The sentence a call gets while the line is being restored.</summary>
    internal const string RestoringText = "The line to the XMage server is being restored. Try again when it is back.";

    private XmageDisconnectedException? RestoringRefusal()
        => IsRestoring ? new XmageDisconnectedException(RestoringText) : null;

    /// <summary>A call found the line dead: starts the restoring when there is a seat, and gives the exception the caller throws.</summary>
    private XmageDisconnectedException? LostInCall(string reason)
    {
        LineLost(reason);
        return RestoringRefusal()
            ?? (Volatile.Read(ref _raised) is { } said ? new XmageDisconnectedException($"the XMage server connection ended: {said}") : null);
    }

    /// <summary>
    /// The owner found the line dead on a path of its own: starts the restoring like any lost line, and answers null
    /// while the line is being restored, or the reason the end is told with (the version one, when it applies).
    /// </summary>
    public string? Judge(string reason)
    {
        if (Volatile.Read(ref _raised) is { } said) return said;
        if (Volatile.Read(ref _rebinding) != 0) return null;
        // A report about a line that has been replaced since: the current line is alive, nothing has ended.
        if (!IsRestoring && LostReason is null) return null;
        LineLost(reason);
        if (IsRestoring) return null;
        return Volatile.Read(ref _raised) ?? reason;
    }

    /// <summary>Ends the gateway with <paramref name="reason"/>: the restored line did not bring the seat back, so another try would not either.</summary>
    public void GiveUp(string reason) => RaiseLost(reason);

    /// <summary>The reason the gateway gave when it said the line ended, so a call that finds out later says the same.</summary>
    private string? _raised;

    /// <summary>The line is gone: restore it, or say it ended.</summary>
    private void LineLost(string reason)
    {
        if (_shutdown.IsCancellationRequested || IsRestoring || Volatile.Read(ref _lostRaised) != 0) return;
        // The old line of a rebind is let go on purpose; what its threads report about it is no news.
        if (Volatile.Read(ref _rebinding) != 0) return;
        BridgeTrace.Note($"line lost: {reason}");
        if (UntestedVersionDrop() is { } version)
        {
            RaiseLost(version);
            return;
        }

        if (_config.ReturnWindow <= TimeSpan.Zero || HoldsSeat?.Invoke() != true)
        {
            RaiseLost(reason);
            return;
        }

        if (Interlocked.Exchange(ref _restoring, 1) != 0) return;
        var line = _session;
        var deadline = DateTime.UtcNow + _config.ReturnWindow;
        LineRestoring?.Invoke(reason);
        new Thread(() => RestoreLoop(line, deadline, reason)) { IsBackground = true, Name = "xmage-bridge-return" }.Start();
    }

    /// <summary>
    /// A server newer than this build that closed the line right after a call has most likely refused a class this
    /// build wrote. Restoring would bring the seat back to the same refusal, so the player reads the version instead.
    /// </summary>
    private string? UntestedVersionDrop()
    {
        var line = _session;
        if (!line.Version.IsUntested) return null;
        // The call the line broke in, or else the last one the line carried, when it went out just now.
        var call = Volatile.Read(ref _dyingCall);
        if (call is null && line.Connection.LastCall is { } last && DateTime.UtcNow - line.Connection.LastCallAt <= TimeSpan.FromSeconds(3))
            call = last;
        if (call is null) return null;
        var reason = $"the XMage server at {_config.XmageEndpoint} runs version {line.Version}, which is newer than this game, "
            + $"and it closed the line right after the call {call}. Look for a newer version of the game";
        return reason;
    }

    private DateTime _restoredAt;
    private int _unreadable;

    /// <summary>How many lines in a row may break on a message this side cannot read before the session ends.</summary>
    private const int UnreadableLines = 3;

    /// <summary>
    /// The sentence for a line that broke because this side could not read what XMage sent, or null for a line that was cut.
    /// Such a message ends its callback socket and every push after it, while the control channel still answers.
    /// </summary>
    private static string? Unreadable(XmageSession line)
    {
        if (line.Connection.Fault is not { } fault || fault is XmageDisconnectedException or XmageProtocolException { TimedOut: true }
            or JavaStreamException { Failure: JavaStreamFailure.Truncated }) return null;
        BridgeTrace.Note($"unreadable push: {fault}");
        return $"An XMage message could not be read, so this session stopped: {fault.Message}";
    }

    /// <summary>
    /// A new line gets the seat back, and XMage sends the table afresh. When the message that broke the line comes with it,
    /// the next line breaks as well: after <see cref="UnreadableLines"/> of them, each within a minute, there is no use in another.
    /// </summary>
    private bool UnreadableAgain()
    {
        if (DateTime.UtcNow - _restoredAt > TimeSpan.FromMinutes(1)) _unreadable = 0;
        return ++_unreadable >= UnreadableLines;
    }

    private void RaiseLost(string reason)
    {
        if (Interlocked.Exchange(ref _lostRaised, 1) != 0) return;
        Volatile.Write(ref _raised, reason);
        ConnectionLost?.Invoke(reason);
    }

    private void RestoreLoop(XmageSession lost, DateTime deadline, string why)
    {
        var restoreId = lost.SessionId;
        try
        {
            lost.Abandon();
        }
        catch (Exception)
        {
            // Already gone.
        }

        var last = why;
        for (var attempt = 0; !_shutdown.IsCancellationRequested; attempt++)
        {
            var pause = XmageLines.PauseBefore(attempt);
            if (DateTime.UtcNow + pause >= deadline) break;
            if (_shutdown.Token.WaitHandle.WaitOne(pause)) return;
            XmageSession fresh;
            try
            {
                fresh = XmageLines.Open(_config, lost.GuestName, restoreId);
            }
            catch (XmageRejectException refused)
            {
                // XMage answered and said no: the user is not the one it held any more. Asking again changes nothing.
                last = refused.ServerMessage is { Length: > 0 } words ? words : refused.Message;
                break;
            }
            catch (XmageVersionMismatchException mismatch)
            {
                last = mismatch.Message;
                break;
            }
            catch (Exception error)
            {
                // Any failure of a half-made line (a stream that ends inside its header is a JavaStreamException) is
                // one more try: this thread must never throw, it would take the whole process down.
                last = error.Message;
                continue;
            }

            if (_shutdown.IsCancellationRequested)
            {
                fresh.LeaveKeepingSeat();
                return;
            }

            lock (_earlyGameEvents) _earlyGameEvents.Clear();
            _session = fresh;
            Volatile.Write(ref _dyingCall, null);
            Interlocked.Increment(ref _restorations);
            _restoredAt = DateTime.UtcNow;
            StartPump();
            Volatile.Write(ref _restoring, 0);
            LineRestored?.Invoke();
            return;
        }

        if (_shutdown.IsCancellationRequested) return;
        Volatile.Write(ref _restoring, 0);
        var seconds = (int)Math.Round(_config.ReturnWindow.TotalSeconds);
        var reason = $"the line to the XMage server could not be restored within {seconds} seconds ({last})";
        RaiseLost(reason);
    }

    private void StartPump()
    {
        _pump = new Thread(PumpLoop) { IsBackground = true, Name = "xmage-bridge-pump" };
        Interlocked.Exchange(ref _pumpStarted, 1);
        _pump.Start();
    }

    /// <summary>
    /// Signs this gateway in again as <paramref name="guest"/> with a restore id, on a new line, and lets the old line
    /// go: the way back to a seat after the program was started again (<see cref="XmageReturnTicket"/>).
    /// </summary>
    /// <remarks>
    /// The new line comes first: a refusal leaves the old one as it was. The old line goes without a word when it is
    /// the same user (XMage has handed that user to the new line already), and with a goodbye when it was somebody
    /// else, who sits nowhere.
    /// </remarks>
    /// <exception cref="XmageException">XMage could not be reached, or refused the sign-in.</exception>
    public void Rebind(string guest, string restoreSessionId)
    {
        Interlocked.Exchange(ref _rebinding, 1);
        try
        {
            var fresh = XmageLines.Open(_config, guest, restoreSessionId);
            var old = _session;
            _started.Clear();
            _joinedTables.Clear();
            lock (_earlyGameEvents) _earlyGameEvents.Clear();
            _session = fresh;
            Volatile.Write(ref _dyingCall, null);
            if (string.Equals(old.GuestName, guest, StringComparison.OrdinalIgnoreCase)) old.Abandon();
            else old.Disconnect();
            StartPump();
        }
        finally
        {
            Interlocked.Exchange(ref _rebinding, 0);
        }
    }

    private int _rebinding;

    /// <summary>
    /// Ends the gateway without taking the user off its tables (<see cref="XmageSession.LeaveKeepingSeat"/>): what the
    /// bridge does when the player's program goes while a game runs, so that the player can come back to it.
    /// </summary>
    public void LeaveKeepingSeat()
    {
        _shutdown.Cancel();
        _session.LeaveKeepingSeat();
    }

    /// <summary>Drops the line without a word, the way a broken network does. For a test that cuts a line.</summary>
    public void Abandon() => _session.Abandon();
}
