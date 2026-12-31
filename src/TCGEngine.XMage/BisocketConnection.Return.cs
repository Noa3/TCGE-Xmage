namespace TCGEngine.XMage;

/// <summary>The two ways out of a session that leave the user's seats to XMage, and what the last call was.</summary>
public sealed partial class BisocketConnection
{
    private string? _lastCall;
    private long _lastCallAt;

    /// <summary>The last XMage method this line sent, apart from the keep-alive, or null before the first.</summary>
    public string? LastCall => Volatile.Read(ref _lastCall);

    /// <summary>When <see cref="LastCall"/> went out, in UTC.</summary>
    public DateTime LastCallAt => new(Interlocked.Read(ref _lastCallAt), DateTimeKind.Utc);

    private void NoteCall(string method)
    {
        // A call on a line that is already closed is not the one the server closed it after.
        if (method == "ping" || _invoker.IsClosed) return;
        Volatile.Write(ref _lastCall, method);
        Interlocked.Exchange(ref _lastCallAt, DateTime.UtcNow.Ticks);
    }

    /// <summary>
    /// Says goodbye without <c>removeListener</c>: the lease ends with <c>$DISCONNECT$</c> and the sockets go, but the
    /// user stays at its tables and in its games until XMage's session timeout.
    /// </summary>
    /// <remarks>
    /// XMage reads a removed listener as the player leaving (<c>Main.removeListener</c>, <c>DisconnectedByUser</c>,
    /// which takes the user off every table), and an ended lease as a lost line (<c>MageServerConnectionListener</c>,
    /// <c>LostConnection</c>, which keeps them). XMage's own client does the same when it restarts
    /// (<c>SessionImpl.connectStop</c> with <c>keepMySessionActive</c>). A later <c>connectUser</c> with this line's
    /// <see cref="SessionId"/> as its restore id gets the seats back.
    /// </remarks>
    public void LeaveKeepingSeat() => Close(unregister: false);

    /// <summary>
    /// Lets every socket go without a word to the server, the way a dropped network does. XMage notices when the
    /// lease runs out and keeps the user's seats like after any lost line. Safe to call more than once and after a goodbye.
    /// </summary>
    public void Abandon()
    {
        if (Interlocked.Exchange(ref _disposed, 1) != 0) return;
        _shutdown.Cancel();
        DisposeChannels();
        _callbacks.CompleteAdding();
    }
}
