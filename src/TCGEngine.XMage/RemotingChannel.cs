using System.Net;
using System.Net.Sockets;

namespace TCGEngine.XMage;

/// <summary>The base of every failure this protocol layer raises, so a caller can catch the layer.</summary>
public class XmageException : Exception
{
    public XmageException(string message)
        : base(message)
    {
    }

    public XmageException(string message, Exception inner)
        : base(message, inner)
    {
    }
}

/// <summary>
/// The server answered the call and said no.
/// </summary>
/// <remarks>
/// WHY THIS IS ITS OWN TYPE. An XMage refusal arrives as an <c>InvocationResponse</c> whose
/// <c>isException</c> is true and whose <c>result</c> is a serialized Java throwable, and the useful
/// part of it is two fields of that throwable - its class name and its <c>detailMessage</c> - which
/// is what a player or an operator has to read ("Wrong password.", "A Human player can't join this
/// table."). The reference client extracts exactly those two
/// (<c>scratch/xmage-bridge/xmage-rust/src/client.rs:70-88</c>). Dumping the whole throwable graph
/// into a message would bury the sentence under stack frames, and a generic exception type would make
/// "the server refused the guest name" indistinguishable from "the bytes were not what we promised".
/// </remarks>
public sealed class XmageRejectException : XmageException
{
    public XmageRejectException(string serverClassName, string? serverMessage, string? call = null)
        : base($"XMage rejected the request{(call is null ? "" : $" ({call})")}: {serverClassName}: {serverMessage ?? "(no message)"}")
    {
        ServerClassName = serverClassName;
        ServerMessage = serverMessage;
        Call = call;
    }

    /// <summary>The Java class the server threw, such as <c>java.lang.IllegalArgumentException</c>.</summary>
    public string ServerClassName { get; }

    /// <summary>The throwable's <c>detailMessage</c>, in the server's own words. Null when it threw without one.</summary>
    public string? ServerMessage { get; }

    /// <summary>The XMage method that was refused, when the caller named one.</summary>
    public string? Call { get; }
}

/// <summary>
/// Bytes arrived that are not what the Bisocket protocol promises: a wrong class where a response
/// belongs, an unknown control byte, a payload that will not decode.
/// </summary>
public sealed class XmageProtocolException : XmageException
{
    /// <summary>True when the peer stayed silent until a window ran out: nothing was wrong with what it sent.</summary>
    public bool TimedOut { get; init; }

    public XmageProtocolException(string message)
        : base(message)
    {
    }

    public XmageProtocolException(string message, Exception inner)
        : base(message, inner)
    {
    }
}

/// <summary>
/// The socket ended - the server closed it, or our own <c>$DISCONNECT$</c> was answered and the
/// remoting layer wrote its closing marker.
/// </summary>
/// <remarks>
/// Separated from <see cref="XmageProtocolException"/> on purpose: a session that ended is a state a
/// bridge has to react to (reconnect, tell the player), not a bug to report. The marker that says so
/// is the remoting's own two-byte chunk <c>FE FE</c>, seen as the last four bytes
/// (<c>77 02 FE FE</c>) of <c>tests/fixtures/xmage/2026-12-11-beta/wire_server_005718_1_p17171.bin</c>.
/// </remarks>
public sealed class XmageDisconnectedException : XmageException
{
    public XmageDisconnectedException(string message)
        : base(message)
    {
    }

    public XmageDisconnectedException(string message, Exception inner)
        : base(message, inner)
    {
    }
}

/// <summary>The server runs a protocol version this layer cannot speak.</summary>
/// <remarks>
/// XMage's protocol is its Java class graph: a version apart can mean a class whose fields or serialization UIDs
/// differ, and the server refuses those calls with an unreadable exception rather than a clear sentence. See
/// <see cref="XmageWireVersion"/> for which versions are spoken.
/// </remarks>
public sealed class XmageVersionMismatchException : XmageException
{
    public XmageVersionMismatchException(string serverVersion, Exception? inner = null)
        : base($"the XMage server reports version {serverVersion}; this build speaks {XmageWireVersion.Oldest} to {XmageWireVersion.Newest}"
            + (inner is null ? "" : $" ({inner.Message})"), inner!)
    {
        ServerVersion = serverVersion;
    }

    /// <summary>The version as the server reports it.</summary>
    public string ServerVersion { get; }

    /// <summary>True when the server is newer than this build, so that a newer version of the game is what helps.</summary>
    public bool ServerIsNewer => XmageWireVersion.TryParse(ServerVersion, out var version) && version.IsUntested;
}

/// <summary>
/// The control bytes of the JBoss Remoting Bisocket transport, as this server and client use them.
/// </summary>
public static class Bisocket
{
    /// <summary>Opens the control channel: written by the client as the first byte of that socket, followed by the listener id.</summary>
    public const byte CreateControlSocket = 2;

    /// <summary>Both directions of a callback socket: the server writes it on the control channel to ask for a callback connection, and the client writes it as the first byte of the socket it then opens.</summary>
    public const byte CreateCallbackSocket = 4;

    /// <summary>A keep-alive on the control channel, and the transport acknowledge on a callback socket. Nothing to do but stay silent on the control channel and echo on a callback socket.</summary>
    public const byte Ping = 1;

    /// <summary>
    /// Written by the remoting layer where a message version byte was expected, to say this stream is
    /// finished. The reference client treats 254 on a callback socket as end-of-socket
    /// (<c>xmage-rust/src/wire.rs:320-322</c>) and the invoker socket of the capture ends with the
    /// two-byte block chunk <c>77 02 FE FE</c>.
    /// </summary>
    public const byte StreamClosed = 0xFE;

    /// <summary>
    /// How many callback sockets are kept open at once. Not a taste: the reference caps it at eight
    /// and fails the session past that (<c>xmage-rust/src/wire.rs:24,280-284</c>), which is the only
    /// number a live XMage server has been seen to work with.
    /// </summary>
    public const int MaxCallbackSockets = 8;

    /// <summary>
    /// A control-channel or callback-socket greeting: the command byte, then the listener id as a Java
    /// <c>writeUTF</c> (a two-byte length and modified UTF-8 bytes).
    /// </summary>
    /// <remarks>
    /// Evidence: <c>wire_client_005718_2_p17179.bin</c> is exactly
    /// <c>02 00 24 &lt;36 chars&gt;</c> - command, big-endian length 36, the listener id
    /// <c>8f718e05-e7e0-40eb-9d73-8248810e8aa8</c> - and <c>wire_client_005718_3_p17179.bin</c> is the
    /// same with command <c>04</c>, followed by the Java stream header. Both halves of the pair name
    /// the SAME listener id as the <c>listenerId</c> metadata of the captured <c>addListener</c> call.
    /// </remarks>
    public static byte[] Frame(byte command, string listenerId)
    {
        var body = System.Text.Encoding.UTF8.GetBytes(listenerId);
        if (body.Length > ushort.MaxValue)
        {
            throw new XmageProtocolException($"a Bisocket listener id of {body.Length} bytes does not fit the two-byte length Java writes");
        }

        var frame = new byte[3 + body.Length];
        frame[0] = command;
        frame[1] = (byte)(body.Length >> 8);
        frame[2] = (byte)body.Length;
        body.CopyTo(frame, 3);
        return frame;
    }
}

/// <summary>
/// Which of the three Bisocket sockets a <see cref="RemotingChannel"/> is. The three differ in two ways
/// that are not optional: whether the socket carries a Java stream at all, and whether it answers a
/// transport acknowledge.
/// </summary>
/// <remarks>
/// Evidence for the first: the client half of the control channel
/// (<c>tests/fixtures/xmage/2026-12-11-beta/wire_client_005718_2_p17179.bin</c>) is 39 bytes and holds
/// only <c>02</c> plus the listener id, while the client half of a callback socket
/// (<c>wire_client_005718_3_p17179.bin</c>) is <c>04</c>, the same id, and then
/// <c>AC ED 00 05</c>. Getting this wrong is not subtle - writing the Java header on the control channel
/// puts four bytes the server reads as commands in front of the greeting.
/// </remarks>
public enum RemotingSocketKind
{
    /// <summary>The invoker socket: the Java stream the calls and answers travel on.</summary>
    Invoker,

    /// <summary>The control channel: raw Bisocket commands, no Java stream, opened on the port the server named.</summary>
    Control,

    /// <summary>A callback socket: opened by the client when the control channel asks, and the only way XMage pushes arrive.</summary>
    Callback,
}

/// <summary>The one question the socket kinds answer for <see cref="RemotingChannel"/>.</summary>
internal static class RemotingSocketKindExtensions
{
    /// <summary>Whether the socket is a Java stream, and so opens with <c>AC ED 00 05</c> and speaks framed messages.</summary>
    public static bool CarriesJavaStream(this RemotingSocketKind kind) => kind != RemotingSocketKind.Control;
}

/// <summary>
/// One TCP socket of an XMage session, speaking JBoss Remoting messages over it: the
/// <c>AC ED 00 05</c> Java stream header once, then messages of
/// <c>77 01 16 79</c> plus one serialized object, each answered the same way.
/// </summary>
/// <remarks>
/// WHY A TYPE PER SOCKET. All three socket kinds of a Bisocket session - invoker, control, callback -
/// are the same framing on top of a different Java stream, and the differences are small but
/// load-bearing: a callback socket acknowledges a <c>01</c> with a <c>01</c> and an
/// <c>oneway=false</c> request with an <c>InvocationResponse</c>, while an invoker socket must not do
/// either. Ported from <c>xmage-rust/src/wire.rs:35-77</c> (MIT, attribution kept in the project
/// file), with the strict reader: <see cref="JavaStreamReader.ReadTransportByte"/> and
/// <see cref="JavaStreamReader.ReadObject"/> rather than the replay-shaped frame reader, because on a
/// live socket a truncated object has to raise and not pretend the stream simply ended.
/// </remarks>
public sealed class RemotingChannel : IDisposable
{
    private readonly TcpClient _socket;
    private readonly NetworkStream _stream;
    private JavaStreamReader? _reader;   // built lazily on a callback socket, where the peer writes its header only when it has a message
    private readonly JavaStreamWriter? _writer;
    private readonly string _endpoint;
    private readonly RemotingSocketKind _kind;
    private readonly bool _polls;
    private readonly JavaStreamLimits? _limits;

    /// <summary>How long a read that is waiting for the START of a message may block: the call deadline on an invoker socket, one poll window on a socket that waits for pushes.</summary>
    private readonly TimeSpan _waitWindow;
    private int _closed;

    /// <summary>
    /// How long a read on a waiting socket blocks before it returns "nothing yet" - and the reason it is
    /// not infinite is the goodbye. .NET's <c>Socket.Dispose</c> waits for operations already started on
    /// that socket, and a read on a channel the server is keeping open never finishes on its own, so a
    /// channel closed while a reader is parked in it deadlocks. That is not a theory: against
    /// beta.xmage.today on 2026-12-11 the first version of this layer hung exactly there, after
    /// <c>$DISCONNECT$</c> had been written, with the process unable to exit. A waiting socket therefore
    /// wakes every 250 ms, which costs a syscall per second and per socket and lets the reader thread
    /// notice a shutdown on its own.
    /// </summary>
    internal static readonly TimeSpan IdlePollWindow = TimeSpan.FromMilliseconds(250);

    private RemotingChannel(
        TcpClient socket, string endpoint, RemotingSocketKind kind, TimeSpan? readTimeout,
        JavaStreamLimits? limits, bool writeStreamHeader)
    {
        _socket = socket;
        _endpoint = endpoint;
        _kind = kind;
        _polls = kind != RemotingSocketKind.Invoker;
        _waitWindow = _polls ? IdlePollWindow : readTimeout ?? TimeSpan.FromSeconds(8);
        _stream = socket.GetStream();
        if (!kind.CarriesJavaStream()) return;

        // The header is written before the reader is built, because the reader consumes and checks the
        // same four bytes on the way in: both halves of an invoker or callback socket are Java streams.
        // The control channel is the exception, and the capture is blunt about it -
        // wire_client_005718_2_p17179.bin is 39 bytes: the 02 command, the listener id, and no header.
        //
        // A callback socket is the second exception, and its greeting order is load-bearing:
        // wire_client_005718_3_p17179.bin is 43 bytes in the order `04`, the listener id, and only then
        // AC ED 00 05. The caller therefore passes writeStreamHeader: false and writes the header after
        // its Bisocket frame - see BisocketConnection.OpenCallbackSocket.
        if (writeStreamHeader) WriteStreamHeaderBytes();
        _limits = limits;
        _writer = new JavaStreamWriter(_stream, limits)
        {
            // Off, as the capture has it: every one of the twelve client messages writes its
            // descriptors and strings in full rather than by reference, and reproducing a captured
            // call byte for byte is only possible with a reference-free writer.
            ShareReferences = false,
        };

        // The READING half of an invoker socket is a Java stream from the first byte, so its header is
        // consumed here. A callback socket is different, and the live server said so on 2026-12-11:
        // beta.xmage.today opened the push channel by answering our 04 and then said nothing at all until
        // it had something to send, so reading four header bytes at open timed out and lost the callback
        // channel. There the reader is built when the first bytes actually arrive - see
        // <see cref="TryReadMessage"/>.
        _reader = kind == RemotingSocketKind.Invoker ? NewReader() : null;
    }

    private JavaStreamReader NewReader() => new(_stream, _limits);

    /// <summary>
    /// Writes the four bytes that open a Java stream, on a socket whose header was deliberately held back
    /// at open. Only a callback socket needs this, and only in the order the capture shows: the Bisocket
    /// command and listener id first, the stream header after.
    /// </summary>
    public void WriteStreamHeader()
    {
        EnsureOpen();
        WriteStreamHeaderBytes();
    }

    private void WriteStreamHeaderBytes() => _stream.Write(new byte[] { 0xAC, 0xED, 0x00, 0x05 }, 0, 4);

    /// <summary>
    /// Opens a channel over a connected socket and writes the Java stream header.
    ///
    /// <paramref name="readTimeout"/> is the one detail the reference client gets differently per
    /// socket and for a reason: the invoker socket answers a call within seconds and an eight-second
    /// stall is a failure (<c>xmage-rust/src/wire.rs:18,30</c>), while a callback socket may sit
    /// silent for minutes until the server has something to say, so its timeout is cleared
    /// (<c>xmage-rust/src/wire.rs:312-313</c>). A waiting socket here polls instead
    /// (<see cref="IdlePollWindow"/>), and the reference's thirty-second control-channel timeout is
    /// deliberately not copied: it ends a live session whenever a server happens not to ping.
    /// </summary>
    /// <param name="socket">A connected socket.</param>
    /// <param name="endpoint">What to call this socket in messages.</param>
    /// <param name="kind">Which of the three Bisocket sockets this is, which decides framing and polling.</param>
    /// <param name="readTimeout">The deadline for a socket that waits for an answer rather than for a while.</param>
    /// <param name="limits">The stream limits, or the defaults.</param>
    /// <param name="writeStreamHeader">
    /// Whether the Java header goes out now. True for the invoker socket; false for a callback socket,
    /// whose first bytes are the Bisocket <c>04</c> and the listener id
    /// (<c>wire_client_005718_3_p17179.bin</c>), with <see cref="WriteStreamHeader"/> following it.
    /// </param>
    public static RemotingChannel Open(
        TcpClient socket,
        string endpoint,
        RemotingSocketKind kind,
        TimeSpan? readTimeout = null,
        JavaStreamLimits? limits = null,
        bool writeStreamHeader = true)
    {
        socket.ReceiveTimeout = kind switch
        {
            // A call has a deadline because an unanswered call is a failure. A waiting socket has a poll
            // window instead, because it is expected to hear nothing for minutes.
            RemotingSocketKind.Invoker => (int)Math.Ceiling((readTimeout ?? TimeSpan.FromSeconds(8)).TotalMilliseconds),
            _ => (int)IdlePollWindow.TotalMilliseconds,
        };
        var channel = new RemotingChannel(socket, endpoint, kind, readTimeout, limits, writeStreamHeader);
        channel.ReadTimeoutLabel = kind switch
        {
            RemotingSocketKind.Invoker => $"{(readTimeout ?? TimeSpan.FromSeconds(8)).TotalMilliseconds:0} ms",
            _ => "no deadline of its own - it waits for pushes",
        };
        return channel;
    }

    /// <summary>Where this channel is connected to, for the messages this type puts in exceptions.</summary>
    public string Endpoint => _endpoint;

    /// <summary>The local end of the socket. The bridge advertises exactly this host and port as its callback address; see <see cref="BisocketConnection"/>.</summary>
    public IPEndPoint? LocalEndpoint => _socket.Client?.LocalEndPoint as IPEndPoint;

    /// <summary>True once the socket is finished, either by us or by the server.</summary>
    public bool IsClosed => Volatile.Read(ref _closed) != 0;

    /// <summary>
    /// Writes raw bytes - the Bisocket greeting of a control or callback socket. Only the control
    /// channel and the greeting of a callback socket use this; everything after the greeting on a
    /// callback socket is a Java message.
    /// </summary>
    public void WriteRaw(ReadOnlySpan<byte> bytes)
    {
        EnsureOpen();
        try
        {
            _stream.Write(bytes);
            _stream.Flush();
        }
        catch (IOException error)
        {
            throw new XmageDisconnectedException($"the XMage server closed {_endpoint} while a command was being written", error);
        }
    }

    /// <summary>
    /// Reads one control byte from a channel that carries none of Java's framing - the control channel.
    /// </summary>
    /// <remarks>
    /// <see cref="Bisocket.CreateControlSocket"/> and <see cref="Bisocket.CreateCallbackSocket"/> are
    /// what arrives here (<c>wire_server_005718_2_p17179.bin</c> is the single byte <c>04</c>), so this
    /// reads one byte and nothing else: interpreting those bytes as remoting framing would look for a
    /// <c>77</c> that is never written.
    /// </remarks>
    /// <summary>
    /// Reads one control byte, or returns false if none arrived inside this channel's poll window. This is
    /// how a control-channel loop waits without parking a thread on a read the goodbye then has to wait
    /// for; the window is short enough that a <c>04</c> costs the callback socket a quarter of a second at
    /// most.
    /// </summary>
    public bool TryReadControlByte(out byte command)
    {
        EnsureOpen();
        command = 0;
        Span<byte> one = stackalloc byte[1];
        int read;
        try
        {
            read = _stream.Read(one);
        }
        catch (IOException error) when (_polls && IsTimeout(error))
        {
            return false;
        }
        catch (IOException error)
        {
            throw TimeoutOrClose(error, "while waiting for a control command");
        }

        if (read <= 0)
        {
            throw Ended(new XmageDisconnectedException($"the XMage control channel {_endpoint} closed"));
        }

        command = one[0];
        return true;
    }

    /// <summary>Writes one remoting message: <c>77 01 16</c>, a stream reset, then the object.</summary>
    public void WriteMessage(JavaValue request)
    {
        EnsureOpen();
        try
        {
            JavaWriter.WriteMessage(request);
        }
        catch (IOException error)
        {
            throw new XmageDisconnectedException($"the XMage server closed {_endpoint} while a message was being written", error);
        }
    }

    /// <summary>Writes a bare transport byte as block data (<c>77 01 &lt;byte&gt;</c>), the remoting layer's way of answering without an object.</summary>
    public void WriteVersionByte(byte value)
    {
        EnsureOpen();
        JavaWriter.WriteTransportByte(value);
    }

    /// <summary>
    /// Waits for the next object on this socket, acknowledging transport pings on a callback socket as
    /// they arrive.
    /// </summary>
    /// <exception cref="XmageDisconnectedException">The server ended the stream with its <c>FE</c> marker, or closed the socket.</exception>
    /// <exception cref="XmageProtocolException">A control byte or a class appeared that this transport does not define.</exception>
    public JavaValue ReadMessage()
    {
        // On a call channel a window that elapses means the answer did not come, which is a failure and not
        // an idle poll; HasBytesArrived says so on the strict channel instead of returning false.
        if (TryReadMessage(out var message)) return message;
        throw new XmageProtocolException($"{_endpoint} had no message to give inside its poll window");
    }

    /// <summary>
    /// Reads one remoting message, or returns false if none arrived inside the poll window of a waiting
    /// socket. On the invoker socket a window that elapses is the call's own deadline being missed, which
    /// is a failure and not an idle poll.
    /// </summary>
    public bool TryReadMessage(out JavaValue message)
    {
        message = JavaValue.Null;
        while (true)
        {
            EnsureOpen();

            // The wait for a message to START and the reading of one are two different problems and get
            // two different windows. A waiting socket must notice a shutdown, so it polls in short
            // windows and says "nothing yet"; an invoker call must miss its own deadline. Once bytes are
            // in hand, the read runs under the message window, because a lobby snapshot or a table push is
            // tens of kilobytes over several packets and a quarter-second window would break a perfectly
            // good message in half - and half a message cannot be picked up again, because the reader has
            // already consumed the chunk header of the one it was reading.
            if (!HasBytesArrived())
            {
                if (_polls) return false;
                continue;
            }

            if (_reader is null)
            {
                _reader = WithMessageWindow(NewReader);
                // A callback socket greets with its stream header alone, and the push may follow a moment later. The reader
                // holds no bytes back, so an empty socket means exactly that: waiting goes on, nothing has started yet.
                if (_polls && _socket.Available == 0) continue;
            }

            byte version;
            try
            {
                // On a waiting socket the poll window is over once bytes are here: the version byte belongs to the message.
                version = _polls ? WithMessageWindow(JavaReader.ReadTransportByte) : JavaReader.ReadTransportByte();
            }
            catch (JavaStreamException error) when (error.Failure == JavaStreamFailure.Truncated)
            {
                throw Ended(new XmageDisconnectedException($"{_endpoint} ended in the middle of a remoting message", error));
            }
            catch (IOException error)
            {
                throw Ended(TimeoutOrClose(error, "while waiting for a message"));
            }

            if (version == Bisocket.StreamClosed)
            {
                // Stop here rather than reading on: ReadTransportByte consumed one byte of the closing
                // chunk and left the second one in its buffer, so anything reading this channel again
                // would be told there are "unconsumed bytes in a remoting block" instead of the truth.
                Volatile.Write(ref _closed, 1);
                throw Ended(new XmageDisconnectedException($"the XMage server closed {_endpoint} with its end-of-stream marker"));
            }

            if (version == Bisocket.Ping)
            {
                if (_kind != RemotingSocketKind.Callback)
                {
                    throw new XmageProtocolException(
                        $"{_endpoint} sent a transport acknowledge (01) where a message version was expected; "
                        + "only a callback socket answers those");
                }

                // wire.rs:316-319 - a callback socket echoes the acknowledge and waits for the object.
                WriteVersionByte(Bisocket.Ping);
                continue;
            }

            if (version != JavaStreamWriter.RemotingVersion)
            {
                throw new XmageProtocolException(
                    $"{_endpoint} opened a message with remoting version {version}, expected {JavaStreamWriter.RemotingVersion}");
            }

            try
            {
                message = WithMessageWindow(JavaReader.ReadObject);
            }
            finally
            {
                SetReadWindow(_waitWindow);
            }

            return true;
        }
    }

    /// <summary>
    /// How long a read of a message that has already started may take. Once the first byte of a message is
    /// in hand the socket is not idle any more - it is delivering, and a ServerState answer of 20 KB over a
    /// transatlantic link is a few hundred milliseconds at worst. A peer that stops mid-message is still
    /// caught, just not in a quarter of a second.
    /// </summary>
    internal static readonly TimeSpan MessageReadWindow = TimeSpan.FromSeconds(30);

    /// <summary>The read timeout this channel was opened with, in the words a timeout failure uses.</summary>
    internal string ReadTimeoutLabel { get; set; } = "its timeout";

    /// <summary>
    /// Sets the receive window on the socket, the one knob that separates "waiting for a message" from
    /// "reading one". Setting it to the idle poll window on a call channel is what turns an eight-second
    /// call deadline into a quarter-second one, so the window a waiting read uses is the channel's own
    /// <see cref="_waitWindow"/> and never another kind of socket's.
    /// </summary>
    private void SetReadWindow(TimeSpan window)
        => _socket.ReceiveTimeout = window <= TimeSpan.Zero ? 0 : (int)Math.Ceiling(window.TotalMilliseconds);

    /// <summary>Runs one action under the message window and puts the channel's own wait window back after it.</summary>
    private T WithMessageWindow<T>(Func<T> action)
    {
        SetReadWindow(MessageReadWindow);
        try
        {
            return action();
        }
        finally
        {
            SetReadWindow(_waitWindow);
        }
    }

    /// <summary>
    /// Whether bytes are ready to be read, waiting out one poll window. The poll is what lets a waiting
    /// reader thread notice a shutdown instead of sitting in a read the goodbye then has to wait for. A
    /// channel with a deadline - an invoker socket - keeps polling until that deadline is missed and says
    /// so, so that both kinds answer the same question and differ only in how long they wait.
    /// </summary>
    private bool HasBytesArrived()
    {
        var deadline = Environment.TickCount64 + (long)_waitWindow.TotalMilliseconds;
        while (true)
        {
            EnsureOpen();
            if (_socket.Client.Poll((int)IdlePollWindow.TotalMilliseconds, SelectMode.SelectRead)
                && _socket.Available > 0)
            {
                return true;
            }

            if (_polls) return false;
            if (Environment.TickCount64 >= deadline)
            {
                throw Ended(new XmageProtocolException($"{_endpoint} did not start to answer within {ReadTimeoutLabel}") { TimedOut = true });
            }
        }
    }

    /// <summary>Whether an <see cref="IOException"/> from a read is the receive window firing, as opposed to a socket that went away.</summary>
    private static bool IsTimeout(IOException error)
        => error.InnerException is SocketException { SocketErrorCode: SocketError.TimedOut };

    /// <summary>
    /// Turns a socket <see cref="IOException"/> into the difference a caller cares about: a window that ran
    /// out is a server that is slow or stuck, anything else is a socket that is gone. The two look
    /// identical at the <see cref="IOException"/> level - <c>NetworkStream</c> wraps both - and reporting a
    /// stalled server as "the server closed the connection" sends whoever debugs it after the wrong clue.
    /// </summary>
    private XmageException TimeoutOrClose(IOException error, string phase)
        => IsTimeout(error)
            ? new XmageProtocolException($"{_endpoint} did not answer {phase} within {ReadTimeoutLabel}") { TimedOut = true }
            : new XmageDisconnectedException($"the XMage server closed {_endpoint} {phase}", error);

    /// <summary>Marks the channel finished and hands back the failure to throw, so every path that ends a socket says the same thing and leaves the same state.</summary>
    private XmageException Ended(XmageException error)
    {
        Volatile.Write(ref _closed, 1);
        return error;
    }

    /// <summary>Sends a request and waits for its response on the same socket.</summary>
    public JavaValue Request(JavaValue request)
    {
        WriteMessage(request);
        return ReadMessage();
    }

    /// <summary>
    /// The <c>result</c> of an <c>InvocationResponse</c>, refusing the response when the remoting
    /// version byte is right but the object is not what the transport promised.
    /// </summary>
    /// <remarks>
    /// The nested case is real and not a curiosity: the answer to <c>$PING$</c> is an
    /// <c>InvocationResponse</c> whose <c>result</c> is another <c>InvocationResponse</c> carrying the
    /// lease payload, which is why the reference unwraps twice
    /// (<c>xmage-rust/src/client.rs:139-148</c>) and why
    /// <c>XmageJavaStreamTests.NestedResponseCarriesTheLeasePeriodTheClientHasToKeep</c> pins it.
    /// </remarks>
    public static JavaValue Unwrap(JavaValue response, string? call = null)
    {
        if (response is not JavaObject envelope || envelope.ClassName != "org.jboss.remoting.InvocationResponse")
        {
            throw new XmageProtocolException($"expected an org.jboss.remoting.InvocationResponse, got {response.ClassName}");
        }

        if (envelope.BooleanField("isException"))
        {
            var (thrownClass, detail) = Thrown(envelope.Field("result"));
            throw new XmageRejectException(thrownClass, detail, call);
        }

        return envelope.Field("result");
    }

    /// <summary>
    /// The first throwable that says something, from the outside in. The server calls its methods by reflection, so what it
    /// throws arrives inside a <c>java.lang.reflect.InvocationTargetException</c>, which has no words of its own.
    /// </summary>
    private static (string ClassName, string? Detail) Thrown(JavaValue thrown)
    {
        var at = thrown;
        for (var depth = 0; depth < 8 && at is JavaObject throwable; depth++)
        {
            if (throwable.TryField("detailMessage", out var message) && message is JavaString { Value.Length: > 0 } text)
                return (at.ClassName, text.Value);
            if (throwable.TryField("target", out var target) && target is JavaObject) at = target;
            else if (throwable.TryField("cause", out var cause) && cause is JavaObject && !ReferenceEquals(cause, at)) at = cause;
            else break;
        }

        return (at is JavaObject ? at.ClassName : thrown.ClassName, null);
    }

    /// <summary>Reads a <c>java.lang.Boolean</c> result, refusing anything else by name.</summary>
    public static bool ReadBoolean(JavaValue result, string? call = null)
    {
        if (result is not JavaObject boxed || boxed.ClassName != "java.lang.Boolean")
        {
            throw new XmageProtocolException($"expected a java.lang.Boolean answer{(call is null ? "" : $" from {call}")}, got {result.ClassName}");
        }

        return boxed.BooleanField("value");
    }

    /// <summary>Reads a <c>java.util.UUID</c> result, refusing anything else by name.</summary>
    public static Guid ReadGuid(JavaValue result, string? call = null)
    {
        if (result is JavaObject uuid && uuid.TryGetGuid(out var id)) return id;
        throw new XmageProtocolException($"expected a java.util.UUID answer{(call is null ? "" : $" from {call}")}, got {result.ClassName}");
    }

    /// <summary>Ends the socket. Safe to call twice, and safe to call from a reader thread.</summary>
    public void Dispose()
    {
        Volatile.Write(ref _closed, 1);
        try
        {
            _stream.Dispose();
        }
        catch (IOException)
        {
            // Closing a socket nobody is reading any more cannot tell us anything we need.
        }

        _socket.Dispose();
    }

    /// <summary>The Java writer of a stream-carrying channel, refusing the control channel by name.</summary>
    private JavaStreamWriter JavaWriter => _writer
        ?? throw new XmageProtocolException($" {_endpoint} is a Bisocket control channel, which carries commands and not Java messages");

    /// <summary>The Java reader of a stream-carrying channel, refusing the control channel by name.</summary>
    private JavaStreamReader JavaReader => _reader
        ?? throw new XmageProtocolException($" {_endpoint} is a Bisocket control channel, which carries commands and not Java messages");

    private void EnsureOpen()
    {
        if (IsClosed) throw new XmageDisconnectedException($"the channel to {_endpoint} is closed");
    }
}
