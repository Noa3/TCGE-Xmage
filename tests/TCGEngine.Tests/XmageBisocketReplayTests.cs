// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.XMage;

namespace TCGEngine.Tests;

/// <summary>
/// Replays the Bisocket side of the capture: the control channel and the callback socket on the port the
/// server named, byte for byte.
///
/// THESE BYTES ARE THE ONLY EVIDENCE THERE IS FOR THE SECONDARY PORT. The invoker socket of the same
/// session is a Java stream from first byte to last and is covered by
/// <c>XmageJavaStreamTests</c>; the three files here are not Java streams at all at their start. They are
/// one command byte, a listener id, and - on the callback socket only - a Java stream that begins after
/// that greeting. A connection layer written from the JBoss documentation alone would get the greeting
/// shape wrong (Java's <c>writeUTF</c> length prefix is easy to forget) and would write the Java stream
/// header on a channel that has no use for it, which puts four bytes the server reads as commands in
/// front of the listener id. Nothing below asserts against a description: every expectation was read out
/// of the file it names.
/// </summary>
public sealed class XmageBisocketReplayTests
{
    private const string ControlSocketClient = "wire_client_005718_2_p17179.bin";
    private const string ControlSocketServer = "wire_server_005718_2_p17179.bin";
    private const string CallbackSocketClient = "wire_client_005718_3_p17179.bin";
    private const string CallbackSocketServer = "wire_server_005718_3_p17179.bin";

    /// <summary>The listener id of the captured session, read from the <c>addListener</c> call on the invoker socket.</summary>
    private const string ListenerId = "8f718e05-e7e0-40eb-9d73-8248810e8aa8";

    /// <summary>The XMage session id of the captured session, from the same call.</summary>
    private const string SessionId = "1f46c16d-e90f-4eb4-8663-615e59c6e0ac";

    /// <summary>
    /// The control channel greeting is the command byte and the listener id as Java writes a string -
    /// two-byte length, then modified UTF-8 - and nothing else.
    /// </summary>
    /// <remarks>
    /// Evidence: <c>wire_client_005718_2_p17179.bin</c> is 39 bytes and holds
    /// <c>02 00 24</c> plus the 36-character id. The two bytes are a big-endian length and NOT a
    /// block-data chunk: reading them as <c>77 &lt;len&gt;</c> framing is the mistake this test exists to
    /// prevent, and it is invisible until a server rejects a session it cannot identify.
    /// </remarks>
    [Fact]
    public void ControlSocketOpensWithTheCreateControlSocketCommandAndTheListenerId()
    {
        var bytes = XmageCapture.Read(ControlSocketClient);
        var greeting = BisocketGreeting.Read(bytes);

        Assert.Equal(Bisocket.CreateControlSocket, greeting.Command);
        Assert.Equal(ListenerId, greeting.ListenerId);
        Assert.Equal(39, bytes.Length);
        Assert.Empty(greeting.Rest);

        // The production writer produces the same 39 bytes, which is what lets the connection layer open
        // a control channel without a second implementation of this framing.
        Assert.Equal(bytes, Bisocket.Frame(Bisocket.CreateControlSocket, ListenerId));
    }

    /// <summary>
    /// A callback socket carries the same greeting with command <c>04</c> and then - and only then - the
    /// Java stream header, because that socket is a Java stream where the control channel is not.
    /// </summary>
    /// <remarks>
    /// Evidence: <c>wire_client_005718_3_p17179.bin</c> is 43 bytes:
    /// <c>04 00 24 &lt;id&gt; AC ED 00 05</c>. The four bytes at the end are the whole difference between
    /// the two sockets, and the reason <see cref="RemotingSocketKind"/> exists.
    /// </remarks>
    [Fact]
    public void CallbackSocketCarriesTheSameGreetingWithCommandFourThenOpensAJavaStream()
    {
        var bytes = XmageCapture.Read(CallbackSocketClient);
        var greeting = BisocketGreeting.Read(bytes);

        Assert.Equal(Bisocket.CreateCallbackSocket, greeting.Command);
        Assert.Equal(ListenerId, greeting.ListenerId);
        Assert.Equal(new byte[] { 0xAC, 0xED, 0x00, 0x05 }, greeting.Rest);

        var rebuilt = new List<byte>(Bisocket.Frame(Bisocket.CreateCallbackSocket, ListenerId));
        rebuilt.AddRange(new byte[] { 0xAC, 0xED, 0x00, 0x05 });
        Assert.Equal(bytes, rebuilt.ToArray());
    }

    /// <summary>
    /// The one thing the server wrote on the control channel during the captured visit: a single
    /// <c>04</c>, asking for a callback connection.
    /// </summary>
    /// <remarks>
    /// <c>wire_server_005718_2_p17179.bin</c> is exactly one byte. That is the whole protocol of the
    /// control channel in this direction - no Java, no length, no session id: the identity of the channel
    /// is already established by its greeting, which is the second reason the listener id has to match the
    /// registration exactly.
    /// </remarks>
    [Fact]
    public void TheServerAsksForACallbackSocketWithOneByte()
    {
        var bytes = XmageCapture.Read(ControlSocketServer);
        Assert.Equal(new byte[] { Bisocket.CreateCallbackSocket }, bytes);
    }

    /// <summary>
    /// Both socket greetings name the listener the <c>addListener</c> call registered, which is what ties
    /// the three sockets into one session.
    /// </summary>
    /// <remarks>
    /// Cross-file on purpose: the registration lives in
    /// <c>wire_client_005718_1_p17171.bin</c> (message 3) and the greetings live on the secondary port, so
    /// the assertion is the actual invariant - a connection that used a different id on the control socket
    /// than in its registration would open channels the server has no listener for.
    /// </remarks>
    [Fact]
    public void EverySocketOfTheSessionNamesTheListenerTheRegistrationRegistered()
    {
        var register = XmageCapture.ObjectsOf("wire_client_005718_1_p17171.bin")[3].AsObject();
        Assert.Equal("addListener", register.Field("arg").AsObject().StringField("methodName"));
        var registered = register.Field("requestPayload").AsObject().MapValue("listenerId").AsText();

        Assert.Equal(36, registered.Length);
        Assert.Equal(registered, BisocketGreeting.Read(XmageCapture.Read(ControlSocketClient)).ListenerId);
        Assert.Equal(registered, BisocketGreeting.Read(XmageCapture.Read(CallbackSocketClient)).ListenerId);
    }

    /// <summary>
    /// The push the server sent: a lobby chat line, wrapped four deep, with its payload gzipped inside the
    /// Java stream.
    /// </summary>
    /// <remarks>
    /// Evidence: <c>wire_server_005718_3_p17179.bin</c>. Reading it through the production decoder is the
    /// proof that <see cref="XmageCallbacks.Read"/> and <see cref="XmageCallbacks.Inflate"/> match what a
    /// live server produced - the nesting being <c>InvocationRequest</c> →
    /// <c>OnewayInvocation</c> → <c>InternalInvocation(handleCallback)</c> → <c>Callback</c> →
    /// <c>ClientCallback</c> → <c>ZippedObjectImpl</c> → gzip → <c>mage.view.ChatMessage</c>.
    /// </remarks>
    [Fact]
    public void TheCapturedPushDecodesToTheChatLineTheServerSent()
    {
        var push = XmageCallbacks.Read(ServerJavaStream(XmageCapture.Read(CallbackSocketServer)).Single());

        Assert.Equal("CHATMESSAGE", push.Method);
        Assert.Equal(1, push.MessageId);
        Assert.True(push.OnewayInvocation, "the captured push is wrapped in an OnewayInvocation, so the client owes no answer");
        Assert.True(push.OnewayPayload, "and its payload says oneway=true");
        Assert.Equal("mage.view.ChatMessage", push.PayloadClass);

        // The session id of a push is the game session and the listener joined by '+': the answer to
        // "which registration is this for", sent with the push rather than inferred from the socket.
        Assert.Equal($"{SessionId}+{ListenerId}", push.SessionId);

        // The chat session, not the main room: 959689e9-… against the room's 6a23ef5f-…. A bridge that
        // routed chat by room id would drop every line.
        Assert.Equal(new Guid("959689e9-2fa3-4805-8689-632260fd4b6b"), push.ObjectId);

        var message = XmageLobby.ReadChatMessage(push.Payload!);
        Assert.Equal("TCGWireProbe has joined", message.Message);
        Assert.Equal("STATUS", message.Kind);
        Assert.Equal("BLUE", message.Color);
        Assert.Equal("", message.Sender);
        Assert.Null(message.Sound);
        Assert.Null(message.Turn);
        // The date block bytes of that message, 00 00 01 A2 62 63 D1 A2, big-endian - the only way to
        // read a java.util.Date, which has no fields at all.
        Assert.Equal(1_796_947_038_626L, message.SentMillis);
    }

    /// <summary>
    /// The compressed payload is a gzip stream inside the Java stream, and it inflates to another Java
    /// stream - a nested codec rather than a nested field.
    /// </summary>
    /// <remarks>
    /// Evidence: the <c>data</c> field of the <c>ZippedObjectImpl</c> in
    /// <c>wire_server_005718_3_p17179.bin</c> is 304 bytes starting <c>1F 8B</c> and inflates to 503 bytes
    /// starting <c>AC ED 00 05</c>. Inflation is <c>System.IO.Compression.GZipStream</c> and nothing else,
    /// which the plan named as the approach and the bytes confirm.
    /// </remarks>
    [Fact]
    public void ThePushPayloadIsGzipInsideTheJavaStream()
    {
        var request = ServerJavaStream(XmageCapture.Read(CallbackSocketServer)).Single();
        var clientCallback = ClientCallbackOf(request);
        var zipped = clientCallback.Field("data").AsObject();

        Assert.Equal("mage.remote.traffic.ZippedObjectImpl", zipped.ClassName);
        Assert.True(zipped.TryGetZippedPayload(out var compressed));
        Assert.Equal(304, compressed!.Length);
        Assert.Equal(0x1F, compressed[0]);
        Assert.Equal(0x8B, compressed[1]);

        var inflated = Inflate(compressed);
        Assert.Equal(503, inflated.Length);
        Assert.Equal(new byte[] { 0xAC, 0xED, 0x00, 0x05 }, inflated[..4]);

        // The payload of the payload: one object, no remoting framing in front of it. A caller that
        // reached for a transport byte here would consume the object's own TC_OBJECT.
        var reader = new JavaStreamReader(new MemoryStream(inflated, writable: false));
        var message = reader.ReadObject().AsObject();
        Assert.Equal("mage.view.ChatMessage", message.ClassName);
        Assert.Equal((long)inflated.Length, reader.BytesRead);
    }

    /// <summary>
    /// A callback socket carries no answer when the push was one-way, which is what the client half of the
    /// captured socket shows.
    /// </summary>
    /// <remarks>
    /// This is the assertion that keeps a future "let's always answer" change honest:
    /// <c>wire_client_005718_3_p17179.bin</c> ends after the stream header, so a working client wrote
    /// nothing back to this push. The reference client answers only a request that is not one-way
    /// (<c>xmage-rust/src/wire.rs:333-342</c>), and <see cref="BisocketConnection"/> does the same.
    /// </remarks>
    [Fact]
    public void AOneWayPushIsAnsweredWithNothingAtAll()
    {
        var push = XmageCallbacks.Read(ServerJavaStream(XmageCapture.Read(CallbackSocketServer)).Single());
        Assert.True(push.OnewayInvocation);

        var greeting = BisocketGreeting.Read(XmageCapture.Read(CallbackSocketClient));
        Assert.Equal(new byte[] { 0xAC, 0xED, 0x00, 0x05 }, greeting.Rest);
    }

    // ---- helpers ---------------------------------------------------------

    /// <summary>
    /// The objects a server half of a socket carries: a Java stream from the first byte.
    /// </summary>
    /// <remarks>
    /// The greeting direction is worth pinning. Only the client identifies a socket - it writes
    /// <c>02</c> or <c>04</c> plus the listener id - and the server's answer on the same socket is plain
    /// Java from byte zero (<c>wire_server_005718_3_p17179.bin</c> opens <c>AC ED 00 05 77 01 16 79</c>,
    /// exactly like the invoker socket does). A reader that skipped a greeting on the server's half would
    /// drop the header and then complain that the stream is not a Java stream at all.
    /// </remarks>
    private static IReadOnlyList<JavaValue> ServerJavaStream(byte[] bytes)
    {
        Assert.Equal(new byte[] { 0xAC, 0xED, 0x00, 0x05 }, bytes[..4]);
        return XmageCapture.Objects(bytes);
    }

    /// <summary>The <c>ClientCallback</c> inside the nesting a callback socket carries.</summary>
    private static JavaObject ClientCallbackOf(JavaValue request)
        => request.AsObject()
            .Field("arg").AsObject()                                  // OnewayInvocation
            .Field("params").AsItems()[0].AsObject()                  // InternalInvocation(handleCallback)
            .Field("params").AsItems()[0].AsObject()                  // org.jboss.remoting.callback.Callback
            .Field("arg").AsObject();                                 // mage.interfaces.callback.ClientCallback

    private static byte[] Inflate(byte[] compressed)
    {
        using var gzip = new System.IO.Compression.GZipStream(
            new MemoryStream(compressed, writable: false), System.IO.Compression.CompressionMode.Decompress);
        using var output = new MemoryStream();
        gzip.CopyTo(output);
        return output.ToArray();
    }
}

/// <summary>
/// The greeting one Bisocket socket writes when it opens: a command byte and the listener id, with Java's
/// two-byte string length in front of it.
/// </summary>
/// <param name="Command">One of <see cref="Bisocket.CreateControlSocket"/> and <see cref="Bisocket.CreateCallbackSocket"/>.</param>
/// <param name="ListenerId">The listener the channel belongs to.</param>
/// <param name="Rest">Whatever followed the greeting, which is a Java stream header on a callback socket and empty on a control channel.</param>
internal readonly record struct BisocketGreeting(byte Command, string ListenerId, byte[] Rest)
{
    internal static BisocketGreeting Read(byte[] bytes)
    {
        if (bytes.Length < 3) throw new ArgumentException("a Bisocket greeting is at least a command byte and a length", nameof(bytes));
        var length = (bytes[1] << 8) | bytes[2];
        if (bytes.Length < 3 + length) throw new ArgumentException($"the greeting promises {length} bytes of id and holds {bytes.Length - 3}", nameof(bytes));
        return new BisocketGreeting(
            bytes[0],
            System.Text.Encoding.UTF8.GetString(bytes, 3, length),
            bytes[(3 + length)..]);
    }
}
