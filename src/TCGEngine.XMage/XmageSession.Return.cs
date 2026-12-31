namespace TCGEngine.XMage;

/// <summary>Leaving a session while XMage keeps the user's seats for a later sign-in with its restore id.</summary>
public sealed partial class XmageSession
{
    /// <summary>Ends the line but not the user: see <see cref="BisocketConnection.LeaveKeepingSeat"/>. Idempotent.</summary>
    public void LeaveKeepingSeat()
    {
        if (Interlocked.Exchange(ref _closed, 1) != 0) return;
        _connection.LeaveKeepingSeat();
    }

    /// <summary>Drops the sockets without a word: see <see cref="BisocketConnection.Abandon"/>. Idempotent.</summary>
    public void Abandon()
    {
        Interlocked.Exchange(ref _closed, 1);
        _connection.Abandon();
    }
}
