// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.XMage;

namespace TCGEngine.Tests;

/// <summary>
/// The call layer against the bytes a live server accepted.
///
/// THE TEST THAT JUSTIFIES THE FILE reproduces the whole captured client stream - all twelve messages,
/// 12,234 bytes - from <see cref="XmageCalls"/> and <see cref="JavaStreamWriter"/>, and compares it byte
/// for byte. That single assertion covers more of the protocol than any ten smaller ones could: the
/// <c>AC ED 00 05</c> header, the <c>77 01 16 79</c> that opens every message, the descriptor and field
/// order of six nested remoting classes, the block-data payload of every <c>HashMap</c> and
/// <c>ArrayList</c>, the boxed <c>java.lang.Long</c> of the lease period, the two halves of a
/// <c>java.util.UUID</c>, and the difference between a Java <c>null</c> and an empty array. Anything of
/// those that is wrong shows up as a differing byte, and not as a test that agrees with itself.
///
/// It also pins the decision recorded in <see cref="JavaStreamWriter.ShareReferences"/>: the captured
/// client writes no back-references at all, so a writer that shared them could not produce these bytes.
/// </summary>
public sealed class XmageCallReplayTests
{
    private const string ClientInvokerSocket = "wire_client_005718_1_p17171.bin";
    private const string ServerInvokerSocket = "wire_server_005718_1_p17171.bin";

    // The ids of the captured session, read out of it: three session ids that must not be confused with
    // one another (see BisocketConnection.Ids), the lease pinger's id, the callback listener, and the
    // client identity string the reference build sent.
    private const string InvokerId = "93765214-e609-47ba-9ec3-f6fc6239bad9";
    private const string RpcId = "58ff8ace-49f7-41ea-934a-139c003f87b7";
    private const string SessionId = "1f46c16d-e90f-4eb4-8663-615e59c6e0ac";
    private const string LeaseId = "30b9292d-77ac-44b2-a2e9-da302bbb1e19";
    private const string ListenerId = "8f718e05-e7e0-40eb-9d73-8248810e8aa8";
    private const string ClientIdentity = "xmage-rust:06abf216-2de3-44b2-9391-14b712707d5e";
    private const string GuestName = "TCGWireProbe";

    /// <summary>The main room of the captured server, which the client sent back as a parameter.</summary>
    private static readonly Guid MainRoom = new("6a23ef5f-26c0-4049-a237-5d49d9a18bfd");

    /// <summary>
    /// The whole captured client stream, rebuilt through the production call layer.
    /// </summary>
    /// <remarks>
    /// The two <c>$PING$</c> messages carry a wall-clock timestamp, so they are rebuilt with the
    /// captured one (<c>1796947038574</c> and <c>1796947038582</c>, both read from message 0 and 1) rather
    /// than with <c>DateTimeOffset.UtcNow</c>. Everything else is deterministic, and the byte count of a
    /// timestamp is stable across a run, so a test that injected "now" would still pass while hiding the
    /// exact value the server read - which is the value this test is about.
    /// </remarks>
    [Fact]
    public void TheCallLayerRewritesTheCapturedClientStreamByteForByte()
    {
        var bytes = XmageCapture.Read(ClientInvokerSocket);
        Assert.Equal(bytes, WriteCapturedSession());
    }

    /// <summary>
    /// Every message of that stream opens with the remoting's own bytes, and only the stream header comes
    /// before the first of them.
    /// </summary>
    /// <remarks>
    /// A smaller view of the same reproduction, because the pattern is what a connection layer has to get
    /// right on every single message: <c>77 01 16</c> (block data, one byte, version 22) then
    /// <c>79</c> (<c>TC_RESET</c>, which empties the handle table). A missing reset does not fail on the
    /// first message; it fails on the second, when a handle from the first one resolves against the wrong
    /// object.
    /// </remarks>
    [Fact]
    public void EachMessageOfTheSessionOpensWithTheVersionByteAndAReset()
    {
        var bytes = WriteCapturedSession();
        Assert.Equal(new byte[] { 0xAC, 0xED, 0x00, 0x05 }, bytes[..4]);

        // The four bytes that open a message. Asserting them as raw bytes rather than only through the
        // reader, because the reset is the part a reader happily swallows: TC_RESET is consumed while
        // looking for the next object, so a stream that lost its resets would still read fine here and
        // then break on a live server, where the handle table has to be empty at each message boundary.
        var framing = 0;
        for (var offset = 0; offset + 4 <= bytes.Length; offset++)
        {
            if (bytes[offset] == JavaTypeCode.BlockData && bytes[offset + 1] == 0x01
                && bytes[offset + 2] == JavaStreamWriter.RemotingVersion && bytes[offset + 3] == JavaTypeCode.Reset)
            {
                framing++;
            }
        }

        Assert.Equal(12, framing);

        // And the reader agrees: twelve objects, one stream, every byte consumed.
        var stream = Assert.Single(XmageCapture.ReadAllStreams("(bytes) rebuilt", bytes));
        Assert.Equal(12, stream.Frames.Count(frame => frame.Kind == JavaStreamFrameKind.Object));
        Assert.Equal(bytes.LongLength, stream.BytesRead);
    }

    /// <summary>
    /// The nested answer of <c>$PING$</c>, read the way <see cref="RemotingChannel.Unwrap"/> reads it: an
    /// <c>InvocationResponse</c> inside an <c>InvocationResponse</c>, with the granted lease period boxed
    /// in a <c>java.lang.Long</c>.
    /// </summary>
    [Fact]
    public void TheLeaseAnswerUnwrapsTwiceAndYieldsThePeriodTheClientHasToRenewWith()
    {
        var answer = RemotingChannel.Unwrap(Reply(0), "$PING$ lease");
        Assert.Equal("org.jboss.remoting.InvocationResponse", answer.ClassName);
        Assert.True(RemotingChannel.ReadBoolean(RemotingChannel.Unwrap(answer, "$PING$ lease")));

        var lease = (JavaObject)answer;
        var period = lease.Field("payload").AsObject().MapValue("clientLeasePeriod");
        Assert.Equal("java.lang.Long", period.ClassName);
        Assert.Equal(12_000L, period.AsObject().IntegerField("value"));
    }

    /// <summary>
    /// The server state and the table list, through the lobby readers, against the values
    /// <c>lobby-snapshot.txt</c> shows for the same bytes.
    /// </summary>
    [Fact]
    public void TheLobbyRepliesReadIntoTheLobbyTheReferenceClientPrinted()
    {
        var state = XmageLobby.ReadServerState(RemotingChannel.Unwrap(Reply(6)));
        Assert.Equal(XmageWireVersion.Oldest.ToString(), state.ProtocolVersion);
        Assert.Equal("2026-11-17 17:59", state.BuildTime);
        Assert.Equal(52, state.DeckTypes.Count);
        Assert.Equal(23, state.DraftCubes.Count);
        Assert.Equal(17, state.GameModes.Count);
        Assert.Equal(21, state.TournamentModes.Count);
        Assert.Equal(new[] { "HUMAN", "COMPUTER_DRAFT_BOT" }, state.PlayerTypes);
        Assert.Equal("Commander Free For All", state.GameModes[3].Name);
        Assert.Equal(XmageWireVersion.Oldest, state.RequireVersion());

        var tables = XmageLobby.ReadTables(RemotingChannel.Unwrap(Reply(9)));
        Assert.Equal(22, tables.Count);

        var bracke = Assert.Single(tables, table => table.Name == "Bracke 3");
        Assert.Equal("Commander Free For All", bracke.GameType);
        Assert.Equal("Commander", bracke.DeckType);
        Assert.Equal("2/4", bracke.SeatsInfo);
        Assert.Equal("WAITING", bracke.State);
        Assert.Equal("Fluxient, Angelic", bracke.ControllerName);
        Assert.Equal(4, bracke.Seats.Count);
        Assert.Equal(new[] { "Fluxient", "Angelic", "", "" }, bracke.Seats.Select(seat => seat.PlayerName));
        Assert.Equal(2, bracke.Seats.Count(seat => seat.IsTaken));
        Assert.All(bracke.Seats.Take(2), seat => Assert.NotNull(seat.PlayerId));
        Assert.All(bracke.Seats.Skip(2), seat => Assert.Null(seat.PlayerId));
        Assert.Equal((long?)1_796_946_743_616L, bracke.CreatedMillis);

        // The two numbers a lobby filter compares against arrive as TEXT in a TableView ("100", "0")
        // while UserData declares both as int. A reader that insisted on one type throws here, on a reply
        // that is entirely well formed.
        Assert.Equal((int?)100, bracke.QuitRatio);
        Assert.Equal((int?)0, bracke.MinimumRating);
        Assert.Equal("CASUAL", bracke.SkillLevel);
    }

    /// <summary>The server's own version is the one spoken: the known ones, and a newer one too, marked as untested.</summary>
    [Theory]
    [InlineData("1.4.63-V2", false)]
    [InlineData("1.4.64-V1", false)]
    [InlineData("1.4.64-V2", true)]
    [InlineData("1.4.65-V1", true)]
    [InlineData("1.5.0-V1-beta3", true)]
    public void TheServersOwnVersionIsSpoken(string reported, bool untested)
    {
        var state = XmageLobby.ReadServerState(RemotingChannel.Unwrap(Reply(6))) with { ProtocolVersion = reported };
        var version = state.RequireVersion();
        Assert.Equal(reported, version.ToString());
        Assert.Equal(untested, version.IsUntested);
    }

    /// <summary>A server older than every version this layer has the class numbers of is refused, in words a player can read.</summary>
    [Theory]
    [InlineData("1.4.63-V1")]
    [InlineData("1.4.62-V1")]
    [InlineData("0.9.99-V9")]
    [InlineData("unknown")]
    public void AServerThatIsTooOldIsRefusedBeforeTheLogin(string reported)
    {
        var state = XmageLobby.ReadServerState(RemotingChannel.Unwrap(Reply(6))) with { ProtocolVersion = reported };
        var error = Assert.Throws<XmageVersionMismatchException>(() => state.RequireVersion());
        Assert.Equal(reported, error.ServerVersion);
        Assert.False(error.ServerIsNewer);
        Assert.Contains(reported, error.Message);
    }

    /// <summary>
    /// A refusal arrives as <c>isException</c> plus a serialized throwable, and comes back as the server's
    /// own sentence - not as a dump of a Java stack trace.
    /// </summary>
    /// <remarks>
    /// The capture contains no refusal (the visit was accepted throughout), so the throwable here is built
    /// through the same class contract the server writes its own with: the shape of
    /// <c>java.lang.Throwable</c>'s <c>detailMessage</c> field is what
    /// <c>xmage-rust/src/client.rs:76-86</c> reads, and this is the C# counterpart of that read.
    /// </remarks>
    [Fact]
    public void AServerRefusalBecomesATypedErrorCarryingTheServersMessage()
    {
        var thrown = JavaObject.WithDefaults(XmageClasses.HashMap)
            .SetField("detailMessage", JavaValue.Text("Wrong password."));
        var response = JavaObject.WithDefaults(XmageClasses.InvocationResponse)
            .SetField("isException", JavaValue.Bool(true))
            .SetField("result", thrown)
            .SetField("sessionId", JavaValue.Text(InvokerId));

        var error = Assert.Throws<XmageRejectException>(() => RemotingChannel.Unwrap(response, "connectUser"));
        Assert.Equal("Wrong password.", error.ServerMessage);
        Assert.Equal("connectUser", error.Call);
        Assert.Equal("java.util.HashMap", error.ServerClassName);
        Assert.Contains("Wrong password.", error.Message);
        Assert.DoesNotContain("detailMessage", error.Message);
    }

    /// <summary>
    /// A wrong class where a response belongs is a protocol error naming both classes, because the usual
    /// cause is a call answered on a different subsystem than the one it was sent on.
    /// </summary>
    [Fact]
    public void AnAnswerThatIsNotAnInvocationResponseIsRefusedByClassName()
    {
        var error = Assert.Throws<XmageProtocolException>(
            () => RemotingChannel.Unwrap(JavaValue.Text("not a response"), "getServerState"));
        Assert.Contains("org.jboss.remoting.InvocationResponse", error.Message);
        Assert.Contains("java.lang.String", error.Message);
    }

    /// <summary>
    /// The callback locator names the socket this client opened, and says bisocket on the path
    /// <c>/callback</c> - the shape the capture's <c>addListener</c> message carries.
    /// </summary>
    [Fact]
    public void TheCallbackLocatorDescribesThisClientsOwnSocket()
    {
        var locator = XmageCalls.CallbackLocator("127.0.0.1", 60_050);
        Assert.Equal(60_050, (int)locator.IntegerField("port"));
        Assert.Equal("127.0.0.1", locator.StringField("host"));
        Assert.Equal("bisocket", locator.StringField("protocol"));
        Assert.Equal("/callback", locator.StringField("path"));
        Assert.Equal(
            "bisocket://127.0.0.1:60050/callback?callbackServerHost=127.0.0.1&callbackServerPort=60050"
            + "&callbackServerProtocol=bisocket&isCallbackServer=true",
            locator.StringField("uri"));
        Assert.Same(locator.Field("homeInUse"), locator.Field("homes").AsObject().ListItems().Single());

        // The port is written as text in the metadata and as a number in the locator's own field, which is
        // what the server's parser expects in each place.
        Assert.Equal("60050", locator.Field("parameters").AsObject().MapValue("callbackServerPort").AsText());
        Assert.Equal(60_050, (int)locator.IntegerField("port"));

        // The listener id belongs to the metadata of addListener and not to the locator: the registration
        // carries it, the locator describes the socket.
        Assert.False(locator.Field("parameters").AsObject().TryMapValue("listenerId", out _));
        Assert.Equal(ListenerId, XmageCalls.CallbackMetadata("127.0.0.1", 60_050, ListenerId).MapValue("listenerId").AsText());
    }

    /// <summary>
    /// A room id survives the Java halves of a <c>java.util.UUID</c> in both directions, which is the only
    /// way the lobby calls can quote an id back to the server.
    /// </summary>
    [Fact]
    public void AUuidIsWrittenAsTheTwoHalvesJavaReadsBack()
    {
        var uuid = XmageCalls.Uuid(MainRoom);
        Assert.Equal("java.util.UUID", uuid.ClassName);

        // The exact numbers message 8 of the server capture sent for the same room.
        Assert.Equal(7_648_219_784_156_299_337L, uuid.IntegerField("mostSigBits"));
        Assert.Equal(-6_757_830_144_080_901_123L, uuid.IntegerField("leastSigBits"));
        Assert.True(uuid.TryGetGuid(out var read));
        Assert.Equal(MainRoom, read);
    }

    /// <summary>The protocol version splits into the four fields <c>connectUser</c> sends.</summary>
    [Fact]
    public void TheProtocolVersionSplitMatchesTheVersionObjectOfTheCapture()
    {
        var version = XmageCalls.MageVersion(XmageWireVersion.Oldest);
        Assert.Equal(1, (int)version.IntegerField("major"));
        Assert.Equal(4, (int)version.IntegerField("minor"));
        Assert.Equal(63, (int)version.IntegerField("release"));
        Assert.Equal("", version.StringField("buildTime"));
        Assert.Equal("V2", version.StringField("releaseInfo"));

        // A version that does not read MAJOR.MINOR.RELEASE-INFO is a bug in this build, and saying so
        // beats sending a half-built version object to a server that would answer with a class mismatch.
        Assert.Throws<ArgumentException>(() => XmageWireVersion.Parse("1.4.63"));
        Assert.Throws<ArgumentException>(() => XmageWireVersion.Parse("1.4.63-"));
        Assert.Throws<ArgumentException>(() => XmageWireVersion.Parse("one-two-three-V9"));
    }

    /// <summary>A guest name is checked before it reaches a server, with the reference client's rule.</summary>
    [Theory]
    [InlineData("TCGBridgeTest")]
    [InlineData("a")]
    [InlineData("Name_with_9_and_underscore")]
    public void AGuestNameXmageWouldAcceptIsAccepted(string guestName) => XmageSession.ValidateGuest(guestName);

    [Theory]
    [InlineData("")]
    [InlineData("has space")]
    [InlineData("umlaut_ö")]
    [InlineData("way_too_long_for_an_xmage_guest_name_1234567890_abcdefgh")]
    public void AGuestNameXmageWouldRejectIsRefusedLocally(string guestName)
        => Assert.Throws<ArgumentException>(() => XmageSession.ValidateGuest(guestName));

    /// <summary>A dial target is refused before the socket, so a typo in an address is not a mystery later.</summary>
    [Fact]
    public void AnAddressIsResolvedToTheIpv4EndpointTheSessionDials()
    {
        var endpoint = BisocketConnection.Resolve("127.0.0.1", 17171);
        Assert.Equal(17_171, endpoint.Port);
        Assert.Equal(System.Net.IPAddress.Loopback, endpoint.Address);

        Assert.Throws<ArgumentOutOfRangeException>(() => BisocketConnection.Resolve("127.0.0.1", 0));
        Assert.Throws<ArgumentOutOfRangeException>(() => BisocketConnection.Resolve("127.0.0.1", 70_000));
        Assert.Throws<XmageProtocolException>(() => BisocketConnection.Resolve("::1", 17_171));
    }

    /// <summary>The Bisocket greeting: a command byte and the listener id with Java's two-byte length.</summary>
    [Fact]
    public void AControlCommandCarriesTheListenerIdWithATwoByteLength()
    {
        var frame = Bisocket.Frame(Bisocket.CreateControlSocket, ListenerId);
        Assert.Equal(39, frame.Length);
        Assert.Equal(Bisocket.CreateControlSocket, frame[0]);
        Assert.Equal(0x00, frame[1]);
        Assert.Equal(0x24, frame[2]);
        Assert.Equal(ListenerId, System.Text.Encoding.UTF8.GetString(frame, 3, 36));
    }

    // ---- the captured session, rebuilt ------------------------------------

    /// <summary>
    /// The preferences the captured client sent. This client sends the same ones but for a single value, on purpose
    /// (see <see cref="XmageCalls.GuestUserData"/>), and that value is asserted here rather than ignored.
    /// </summary>
    private static JavaObject CapturedUserData()
    {
        var sent = XmageCalls.GuestUserData(XmageWireVersion.Oldest);
        Assert.False(sent.BooleanField("manaPoolAutomaticRestricted"));
        return sent.SetField("manaPoolAutomaticRestricted", JavaValue.Bool(true));
    }

    /// <summary>
    /// The twelve messages of <c>wire_client_005718_1_p17171.bin</c>, in order, written the way
    /// <see cref="BisocketConnection"/> writes them.
    /// </summary>
    /// <remarks>
    /// This is a replay script, not a copy of the production sequence: it builds each request through the
    /// same <see cref="XmageCalls"/> the connection uses, with the captured ids and timestamps, so what it
    /// proves is the encoding - the part a wrong field order or a stray reference would break. The
    /// connection itself is what the live test exercises.
    /// </remarks>
    private static byte[] WriteCapturedSession()
    {
        var requests = new List<JavaObject>
        {
            // 0. The lease, opened with a timeout as text and an empty return payload - a map, not null,
            // which is how the capture writes this one call and not the others.
            XmageCalls.Request(
                JavaValue.Text(XmageCalls.PingCommand),
                requestPayload: XmageCalls.HashMap(
                    ("timeStamp", JavaValue.Text("1796947038574")),
                    ("leasePingerId", JavaValue.Text(LeaseId)),
                    ("timeout", JavaValue.Text("8000"))),
                returnPayload: XmageCalls.HashMap(),
                sessionId: InvokerId),

            // 1. The first renewal, whose ClientHolderKey map holds this session's holder and its granted
            // period. The order of the three keys is the capture's order.
            XmageCalls.Request(
                JavaValue.Text(XmageCalls.PingCommand),
                requestPayload: XmageCalls.HashMap(
                    ("ClientHolderKey", XmageCalls.HashMap((SessionId, XmageCalls.ClientHolder(SessionId, 12_000)))),
                    ("leasePingerId", JavaValue.Text(LeaseId)),
                    ("timeStamp", JavaValue.Text("1796947038582"))),
                sessionId: InvokerId),

            // 2. The question that names the secondary port, with nothing else set.
            XmageCalls.Request(XmageCalls.Internal("getSecondaryInvokerLocator")),

            // 3. The callback registration: locator plus metadata, the metadata carrying the listener id.
            XmageCalls.Request(
                XmageCalls.Internal("addListener"),
                locator: XmageCalls.CallbackLocator("127.0.0.1", 60_050),
                requestPayload: XmageCalls.CallbackMetadata("127.0.0.1", 60_050, ListenerId),
                sessionId: SessionId,
                subsystem: XmageCalls.CallbackSubsystem),

            // 4. The callback session, an empty request on the CALLBACK subsystem.
            XmageCalls.Request(arg: null, sessionId: SessionId, subsystem: XmageCalls.CallbackSubsystem),

            // 5. The guest login.
            XmageCalls.Request(
                XmageCalls.NameBased(
                    "connectUser",
                    XmageCalls.StringArgument(GuestName),
                    XmageCalls.StringArgument(""),
                    XmageCalls.StringArgument(SessionId),
                    XmageCalls.StringArgument(""),
                    (XmageCalls.MageVersion(XmageWireVersion.Oldest), "mage.utils.MageVersion"),
                    XmageCalls.StringArgument(ClientIdentity)),
                sessionId: RpcId,
                subsystem: XmageCalls.MageServerSubsystem),

            // 6. A call with no parameters at all, which is a null array and an empty signature array.
            XmageCalls.Request(
                XmageCalls.NameBased("getServerState"), sessionId: RpcId, subsystem: XmageCalls.MageServerSubsystem),

            // 7. The guest's preferences.
            XmageCalls.Request(
                XmageCalls.NameBased(
                    "connectSetUserData",
                    XmageCalls.StringArgument(SessionId),
                    (CapturedUserData(), "mage.players.net.UserData"),
                    XmageCalls.StringArgument(XmageWireVersion.Oldest.ToString()),
                    XmageCalls.StringArgument(ClientIdentity)),
                sessionId: RpcId,
                subsystem: XmageCalls.MageServerSubsystem),

            // 8. The room every later call is about.
            XmageCalls.Request(
                XmageCalls.NameBased("serverGetMainRoomId"), sessionId: RpcId, subsystem: XmageCalls.MageServerSubsystem),

            // 9. The table list, the first call that quotes a room id back as a java.util.UUID.
            XmageCalls.Request(
                XmageCalls.NameBased("roomGetAllTables", XmageCalls.UuidArgument(MainRoom)),
                sessionId: RpcId,
                subsystem: XmageCalls.MageServerSubsystem),

            // 10. Forget the listener, then 11. close the lease.
            XmageCalls.Request(
                XmageCalls.Internal("removeListener"),
                locator: XmageCalls.CallbackLocator("127.0.0.1", 60_050),
                requestPayload: XmageCalls.CallbackMetadata("127.0.0.1", 60_050, ListenerId),
                sessionId: SessionId,
                subsystem: XmageCalls.CallbackSubsystem),
            XmageCalls.Request(JavaValue.Text(XmageCalls.DisconnectCommand), sessionId: InvokerId),
        };

        using var buffer = new MemoryStream();
        var writer = new JavaStreamWriter(buffer) { ShareReferences = false };
        writer.WriteStreamHeader();
        foreach (var request in requests) writer.WriteMessage(request);
        return buffer.ToArray();
    }

    private static JavaValue Reply(int index) => XmageCapture.ObjectsOf(ServerInvokerSocket)[index];
}
