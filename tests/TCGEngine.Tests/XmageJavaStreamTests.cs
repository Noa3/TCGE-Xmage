// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.XMage;

namespace TCGEngine.Tests;

/// <summary>
/// Reads the XMage wire capture and checks what the Java-serialization reader makes of it.
///
/// THESE TESTS ARE THE ACCEPTANCE, NOT A SIDESHOW. The bytes in <c>tests/fixtures/xmage/2026-12-11-beta</c>
/// are what a live XMage server sent and what a working XMage client wrote during one guest lobby
/// visit on 2026-12-11 (see <c>tests/fixtures/xmage/README.md</c>). Nothing below asserts against a
/// description of the format: every expected value was read out of those bytes, so a decoder that
/// agrees with this file agrees with the server.
///
/// The fixtures are input. A test that wrote to them could make its own expectation true, which is
/// why everything opens them read-only and checks that the reader consumed the file exactly.
/// </summary>
public sealed class XmageJavaStreamTests
{
    private const string ServerInvokerSocket = "wire_server_005718_1_p17171.bin";
    private const string ClientInvokerSocket = "wire_client_005718_1_p17171.bin";

    /// <summary>
    /// The server answered twelve calls in one Java stream, then closed with the remoting's own bytes.
    /// </summary>
    [Fact]
    public void ServerCaptureIsOneJavaStreamOfTwelveInvocationResponsesAndEndsOnRemotingBytes()
    {
        var bytes = XmageCapture.Read(ServerInvokerSocket);
        var stream = Assert.Single(XmageCapture.ReadAllStreams(ServerInvokerSocket, bytes));
        Assert.Equal(bytes.LongLength, stream.BytesRead);

        var objects = stream.Frames.Where(frame => frame.Kind == JavaStreamFrameKind.Object).ToList();
        var framing = stream.Frames.Where(frame => frame.Kind == JavaStreamFrameKind.Framing).ToList();
        Assert.Equal(12, objects.Count);

        // Twelve version bytes and one chunk more at the tail: 77 02 FE FE at offset 29063, which is
        // the remoting layer talking rather than a Java object. A reader that swallowed it as an
        // object - or that ended the session because it could not parse it - loses the tail of every
        // conversation, so the frame comes through as itself.
        Assert.Equal(13, framing.Count);
        Assert.All(framing.Take(12), frame => Assert.Equal(JavaStreamWriter.RemotingVersion, frame.TransportByte));
        var tail = framing[^1];
        Assert.Null(tail.TransportByte);
        Assert.Equal(new byte[] { 0xFE, 0xFE }, tail.Framing);

        Assert.All(objects, frame =>
            Assert.Equal("org.jboss.remoting.InvocationResponse", frame.Value!.AsObject().ClassName));
    }

    /// <summary>The client half: twelve messages, all of them calls, in the order the session made them.</summary>
    [Fact]
    public void ClientCaptureIsTwelveInvocationRequestsReadToEnd()
    {
        var bytes = XmageCapture.Read(ClientInvokerSocket);
        var stream = Assert.Single(XmageCapture.ReadAllStreams(ClientInvokerSocket, bytes));
        Assert.Equal(bytes.LongLength, stream.BytesRead);
        Assert.All(stream.Frames.Where(frame => frame.Kind == JavaStreamFrameKind.Object), frame =>
            Assert.Equal("org.jboss.remoting.InvocationRequest", frame.Value!.AsObject().ClassName));
        Assert.All(stream.Frames.Where(frame => frame.Kind == JavaStreamFrameKind.Framing),
            frame => Assert.Equal(JavaStreamWriter.RemotingVersion, frame.TransportByte));
        Assert.Equal(12, stream.Frames.Count(frame => frame.Kind == JavaStreamFrameKind.Object));
    }

    /// <summary>
    /// The table list decodes into the lobby the reference client printed from these same bytes.
    /// </summary>
    [Fact]
    public void TableListDecodesIntoTheLobbyTheReferenceClientPrinted()
    {
        var tables = ResultOf(Reply(9)).ListItems().Select(value => value.AsObject()).ToList();

        Assert.Equal(22, tables.Count);
        Assert.All(tables, table => Assert.Equal("mage.view.TableView", table.ClassName));

        // Every table name in the bytes also appears in lobby-snapshot.txt, the human-readable read of
        // the same response, so a decoder that invents or loses a table shows up here.
        var snapshot = XmageCapture.ReadText("lobby-snapshot.txt");
        foreach (var table in tables) Assert.Contains(table.StringField("tableName"), snapshot);

        var bracke = tables.Single(table => table.StringField("tableName") == "Bracke 3");
        Assert.Equal("Commander Free For All", bracke.StringField("gameType"));
        Assert.Equal("Commander", bracke.StringField("deckType"));
        Assert.Equal("2/4", bracke.StringField("seatsInfo"));
        Assert.Equal("Fluxient, Angelic", bracke.StringField("controllerName"));
        Assert.Equal("Wins: 1, Time: 25m, Custom options (1), Rng: ALL", bracke.StringField("additionalInfoShort"));

        var seats = bracke.Field("seats").AsObject().ListItems().Select(value => value.AsObject()).ToList();
        Assert.Equal(4, seats.Count);
        Assert.Equal(new[] { "Fluxient", "Angelic", "", "" }, seats.Select(seat => seat.StringField("playerName")));
        Assert.All(seats, seat =>
            Assert.Equal("mage.players.PlayerType", Assert.IsType<JavaEnum>(seat.Field("playerType")).Class.Name));
        Assert.Equal("mage.view.SeatView", seats[0].ClassName);

        // The table's creation time exists only as block data - java.util.Date declares no fields - so
        // a reader that dropped block chunks would report a table with no timestamp at all.
        Assert.Equal(1_796_946_743_616L, bracke.Field("createTime").AsObject().DateMillis());
    }

    /// <summary>
    /// XMage shares one enum constant across the tables that have the same state, and only one handle
    /// numbering keeps that visible.
    /// </summary>
    [Fact]
    public void SharedEnumConstantsStayEnumsBecauseTheConstantTakesItsHandleBeforeItsName()
    {
        var tables = ResultOf(Reply(9)).ListItems().Select(value => value.AsObject()).ToList();
        var states = tables.Select(table => table.Field("tableState")).ToList();

        Assert.All(states, state => Assert.IsType<JavaEnum>(state));

        // 22 fields, three objects: 19 of them arrived as a TC_REFERENCE to a constant already read.
        // Give the enum's name string the handle first and those 19 resolve to the name instead, so
        // the same bytes read as 22 separate strings and nothing complains.
        Assert.Equal(3, states.Distinct(ReferenceEqualityComparer.Instance).Count());
        Assert.Same(states[0], states[1]);
        Assert.NotSame(states[0], states[7]);

        var waiting = (JavaEnum)states[0];
        Assert.Equal("mage.constants.TableState", waiting.Class.Name);
        Assert.Equal(0UL, waiting.Class.SerialVersionUid);
        Assert.Equal("java.lang.Enum", waiting.Class.SuperClass!.Name);
        Assert.Null(waiting.Class.SuperClass!.SuperClass);
        Assert.True(waiting.Class.IsEnumClass);
        Assert.Equal(
            new Dictionary<string, int> { ["WAITING"] = 7, ["STARTING"] = 1, ["DUELING"] = 14 },
            states.Cast<JavaEnum>().GroupBy(state => state.Name)
                .ToDictionary(group => group.Key, group => group.Count()));
    }

    /// <summary>The answer to <c>getServerState</c>: the server's own version and every list a lobby screen draws.</summary>
    [Fact]
    public void ServerStateReplyCarriesTheVersionAndEveryLobbyList()
    {
        var state = ResultOf(Reply(6));

        Assert.Equal("mage.interfaces.ServerState", state.ClassName);
        Assert.Equal(241, state.IntegerField("cardsContentVersion"));
        Assert.Equal(18, state.IntegerField("expansionsContentVersion"));
        Assert.False(state.BooleanField("testMode"));

        var version = state.Field("version").AsObject();
        Assert.Equal("mage.utils.MageVersion", version.ClassName);
        Assert.Equal(1, (int)version.IntegerField("major"));
        Assert.Equal(4, (int)version.IntegerField("minor"));
        Assert.Equal(63, (int)version.IntegerField("release"));
        Assert.Equal("2026-11-17 17:59", version.StringField("buildTime"));
        Assert.Equal("V2", version.StringField("releaseInfo"));

        var deckTypes = state.Field("deckTypes").AsItems();
        Assert.Equal(52, deckTypes.Count);
        Assert.Equal("Constructed - Standard", deckTypes[0].AsText());
        Assert.Equal("Constructed - Modern", deckTypes[4].AsText());

        // 17 game modes and 21 tournament modes, which is what lobby-snapshot.txt counts.
        var gameTypes = state.Field("gameTypes").AsObject().ListItems().Select(value => value.AsObject()).ToList();
        Assert.Equal(17, gameTypes.Count);
        Assert.Equal("Two Player Duel", gameTypes[0].StringField("name"));
        Assert.Equal("Commander Free For All", gameTypes[3].StringField("name"));
        Assert.Equal("mage.view.GameTypeView", gameTypes[0].ClassName);
        var tournamentTypes = state.Field("tournamentTypes").AsObject().ListItems().ToList();
        Assert.Equal(21, tournamentTypes.Count);
        Assert.Equal("Constructed Elimination", tournamentTypes[0].AsObject().StringField("name"));

        // An array of enum constants: a different shape from the lists above, because the element type
        // comes from the array class name and every element is a TC_ENUM.
        var playerTypes = state.Field("playerTypes");
        Assert.Equal("[Lmage.players.PlayerType;", playerTypes.ClassName);
        Assert.Equal(new[] { "HUMAN", "COMPUTER_DRAFT_BOT" },
            playerTypes.AsItems().Cast<JavaEnum>().Select(constant => constant.Name));
    }

    /// <summary>
    /// The reply to <c>getSecondaryInvokerLocator</c> names the control-channel port. This is the byte
    /// evidence for the plan's rule that a bridge must not derive that port from the first one.
    /// </summary>
    [Fact]
    public void SecondaryLocatorNamesTheControlPortInsteadOfLettingTheClientGuessIt()
    {
        var locator = ResultOf(Reply(2));

        Assert.Equal("org.jboss.remoting.InvokerLocator", locator.ClassName);
        Assert.Equal(17_179, (int)locator.IntegerField("port"));
        Assert.Equal("beta.xmage.today", locator.StringField("host"));
        Assert.Equal("null://beta.xmage.today:17179/?", locator.StringField("originalURL"));
        Assert.Equal("", locator.StringField("path"));
        Assert.True(locator.Field("protocol").IsNull);

        var homes = locator.Field("homes").AsObject().ListItems().ToList();
        var connectHomes = locator.Field("connectHomes").AsObject().ListItems().ToList();
        var homeInUse = locator.Field("homeInUse");

        // One Home object written once and reached from three fields by handle. That identity is the
        // thing a decoder can get wrong without noticing: three equal but separate Homes read the same
        // and are not the same graph.
        Assert.Single(homes);
        Assert.Same(homes[0], homeInUse);
        Assert.Same(homes[0], connectHomes[0]);
        Assert.Equal("org.jboss.remoting.Home", homeInUse.AsObject().ClassName);
        Assert.Equal(17_179, (int)homeInUse.AsObject().IntegerField("port"));
        Assert.Equal("beta.xmage.today", homeInUse.AsObject().StringField("host"));

        // A TreeMap arrives with a declared comparator field and an empty payload: a reader that counts
        // the comparator as an entry sees a map that is not there.
        var parameters = locator.Field("parameters").AsObject();
        Assert.Equal("java.util.TreeMap", parameters.ClassName);
        Assert.True(parameters.Field("comparator").IsNull);
        Assert.Empty(parameters.MapEntries());
    }

    /// <summary>
    /// The main room id: the server sends it as a <c>java.util.UUID</c>, the client sends the same one
    /// back as a parameter, and Java's two big-endian halves become the id a player would recognise.
    /// </summary>
    [Fact]
    public void MainRoomIdRoundTripsThroughBothDirectionsOfTheCapture()
    {
        var expected = new Guid("6a23ef5f-26c0-4049-a237-5d49d9a18bfd");

        var answer = ResultOf(Reply(8));
        Assert.Equal("java.util.UUID", answer.ClassName);
        Assert.Equal(7_648_219_784_156_299_337L, answer.IntegerField("mostSigBits"));
        Assert.Equal(-6_757_830_144_080_901_123L, answer.IntegerField("leastSigBits"));
        Assert.True(answer.TryGetGuid(out var roomId));
        Assert.Equal(expected, roomId);

        var call = InvocationOf(Call(9));
        Assert.Equal("roomGetAllTables", call.StringField("methodName"));
        var argument = call.Field("params").AsItems()[0].AsObject();
        Assert.Equal("java.util.UUID", argument.ClassName);
        Assert.True(argument.TryGetGuid(out var sent));
        Assert.Equal(expected, sent);
    }

    /// <summary>The calls the client made, in the order the session made them.</summary>
    [Fact]
    public void ClientCaptureCarriesTheCallSequenceOfOneLobbyVisit()
    {
        var calls = XmageCapture.ObjectsOf(ClientInvokerSocket).Cast<JavaObject>().ToList();
        Assert.Equal(12, calls.Count);

        Assert.Equal(
            new[]
            {
                "$PING$", "$PING$", "getSecondaryInvokerLocator", "addListener", "(none)", "connectUser",
                "getServerState", "connectSetUserData", "serverGetMainRoomId", "roomGetAllTables",
                "removeListener", "$DISCONNECT$",
            },
            calls.Select(NameOf).ToArray());

        var connect = calls.Single(call => NameOf(call) == "connectUser");
        var invoke = InvocationOf(connect);
        Assert.Equal("MAGE.INTERFACES.MAGESERVER", connect.StringField("subsystem"));
        Assert.Equal("58ff8ace-49f7-41ea-934a-139c003f87b7", connect.StringField("sessionId"));
        Assert.True(connect.Field("locator").IsNull);
        Assert.True(connect.Field("requestPayload").IsNull);

        // The guest name, the password the protocol sends in clear, the session id, an empty fourth
        // argument, and the client's version object - the shape every XMage game call is wrapped in.
        Assert.Equal(new[]
        {
            "TCGWireProbe", "", "1f46c16d-e90f-4eb4-8663-615e59c6e0ac", "", "mage.utils.MageVersion",
            "xmage-rust:06abf216-2de3-44b2-9391-14b712707d5e",
        }, invoke.Field("params").AsItems().Select(Describe).ToArray());
        Assert.Equal(new[]
        {
            "java.lang.String", "java.lang.String", "java.lang.String", "java.lang.String",
            "mage.utils.MageVersion", "java.lang.String",
        }, invoke.Field("sig").AsItems().Select(value => value.AsText()).ToArray());

        var clientVersion = invoke.Field("params").AsItems()[4].AsObject();
        Assert.Equal("mage.utils.MageVersion", clientVersion.ClassName);
        Assert.Equal(1, (int)clientVersion.IntegerField("major"));
        Assert.Equal(4, (int)clientVersion.IntegerField("minor"));
        Assert.Equal(63, (int)clientVersion.IntegerField("release"));
        Assert.Equal("", clientVersion.StringField("buildTime"));
        Assert.Equal("V2", clientVersion.StringField("releaseInfo"));

        // The callback registration is where the client names the socket the server should call back
        // to, which is the reason M1b needs callback sockets at all.
        var listen = calls.Single(call => NameOf(call) == "addListener");
        Assert.Equal("CALLBACK", listen.StringField("subsystem"));
        var callback = listen.Field("locator").AsObject();
        Assert.Equal(60_050, (int)callback.IntegerField("port"));
        Assert.Equal("127.0.0.1", callback.StringField("host"));
        Assert.Equal("bisocket", callback.StringField("protocol"));
        Assert.Equal("/callback", callback.StringField("path"));
        Assert.Equal(
            "bisocket://127.0.0.1:60050/callback?callbackServerHost=127.0.0.1&callbackServerPort=60050"
            + "&callbackServerProtocol=bisocket&isCallbackServer=true",
            callback.StringField("uri"));
        var metadata = listen.Field("requestPayload").AsObject();
        Assert.Equal("127.0.0.1", metadata.MapValue("callbackServerHost").AsText());
        Assert.Equal("60050", metadata.MapValue("callbackServerPort").AsText());
        Assert.Equal("true", metadata.MapValue("isCallbackServer").AsText());
        Assert.Equal(36, metadata.MapValue("listenerId").AsText().Length);

        // The lease pings are Java maps whose keys and values sit in the custom payload behind a block
        // chunk. Both pings, and what they carry, only decode if that chunking is understood.
        var ping = calls[1];
        Assert.Equal("$PING$", ping.Field("arg").AsText());
        var holders = ping.Field("requestPayload").AsObject().MapValue("ClientHolderKey").AsObject();
        var holder = holders.MapValue("1f46c16d-e90f-4eb4-8663-615e59c6e0ac").AsObject();
        Assert.Equal("org.jboss.remoting.ClientHolder", holder.ClassName);
        Assert.Equal(12_000L, holder.IntegerField("leasePeriod"));
        Assert.Equal("true", holder.Field("config").AsObject().MapValue("enableLease").AsText());
    }

    /// <summary>
    /// The response the remoting layer wraps an answer in: an <c>InvocationResponse</c> inside an
    /// <c>InvocationResponse</c>, with the lease period the client has to keep in a boxed long.
    /// </summary>
    [Fact]
    public void NestedResponseCarriesTheLeasePeriodTheClientHasToKeep()
    {
        var outer = Reply(0).AsObject();
        var inner = outer.Field("result").AsObject();

        Assert.Equal("org.jboss.remoting.InvocationResponse", inner.ClassName);
        Assert.False(inner.BooleanField("isException"));
        Assert.Equal("93765214-e609-47ba-9ec3-f6fc6239bad9", inner.StringField("sessionId"));
        Assert.True(inner.Field("result").AsObject().BooleanField("value"));

        // java.lang.Long declares only `value`, under java.lang.Number which declares nothing, so the
        // eight bytes of the long follow an empty inherited field list.
        var lease = inner.Field("payload").AsObject().MapValue("clientLeasePeriod").AsObject();
        Assert.Equal("java.lang.Long", lease.ClassName);
        Assert.Equal("java.lang.Number", lease.Class.SuperClass!.Name);
        Assert.Equal(12_000L, lease.IntegerField("value"));

        // The same session id, referenced rather than written twice.
        Assert.Same(outer.Field("sessionId"), inner.Field("sessionId"));
    }

    /// <summary>The <c>result</c> of the nth server reply, where XMage puts the answer.</summary>
    private static JavaObject ResultOf(JavaValue reply) => reply.AsObject().Field("result").AsObject();

    private static JavaValue Reply(int index) => XmageCapture.ObjectsOf(ServerInvokerSocket)[index];

    private static JavaValue Call(int index) => XmageCapture.ObjectsOf(ClientInvokerSocket)[index];

    /// <summary>The invocation carried in <c>arg</c>: the method name, the parameters, and their types.</summary>
    private static JavaObject InvocationOf(JavaValue request) => request.AsObject().Field("arg").AsObject();

    /// <summary>The method name of a call, the remoting's own marker, or <c>(none)</c> for an empty request.</summary>
    private static string NameOf(JavaObject request) => request.Field("arg") switch
    {
        JavaNull => "(none)",
        JavaString marker => marker.Value,
        JavaObject invocation => invocation.StringField("methodName"),
        var other => throw new InvalidOperationException($"unexpected remoting argument {other.Kind}"),
    };

    /// <summary>How a parameter reads: its text, its class name, or nothing.</summary>
    private static string Describe(JavaValue parameter) => parameter switch
    {
        JavaString text => text.Value,
        JavaObject boxed => boxed.ClassName,
        JavaNull => "",
        var other => throw new InvalidOperationException($"unexpected parameter kind {other.Kind}"),
    };
}

/// <summary>
/// How the tests reach the captured bytes. Everything is read-only, and streams are found by reading
/// one after another from the front of the file rather than by searching for <c>AC ED 00 05</c>:
/// those four bytes can also appear inside a payload - a gzip stream inside a
/// <c>ZippedObjectImpl</c>, for instance - and a search would cut a stream in half on a false lead.
/// </summary>
internal static class XmageCapture
{
    internal sealed record CapturedStream(string Name, long BytesRead, IReadOnlyList<JavaStreamFrame> Frames);

    /// <summary>The absolute path of a file under <c>Fixtures/Xmage</c> beside the test assembly.</summary>
    internal static string PathOf(string name)
        => Path.Combine(AppContext.BaseDirectory, "Fixtures/Xmage", name);

    /// <summary>
    /// A capture is 29 KiB and every test reads the same one, so the parsed streams are kept. The
    /// cache is per test run and the fixtures are never written, so a test cannot see another's
    /// expectation - only the same bytes, parsed once.
    /// </summary>
    private static readonly Dictionary<string, IReadOnlyList<CapturedStream>> Parsed = new(StringComparer.Ordinal);

    internal static byte[] Read(string name) => File.ReadAllBytes(PathOf(name));

    internal static string ReadText(string name) => File.ReadAllText(PathOf(name));

    /// <summary>Every Java stream in a capture file, each read to the end of what the file holds.</summary>
    internal static IReadOnlyList<CapturedStream> ReadAllStreams(string name, byte[] bytes)
    {
        if (Parsed.TryGetValue(name, out var cached)) return cached;
        var streams = new List<CapturedStream>();
        var offset = 0;
        while (offset < bytes.Length)
        {
            using var slice = new MemoryStream(bytes, offset, bytes.Length - offset, writable: false);
            var reader = new JavaStreamReader(slice);
            var frames = new List<JavaStreamFrame>();
            while (reader.TryReadFrame(out var frame) && frame.Kind != JavaStreamFrameKind.EndOfStream)
            {
                frames.Add(frame);
            }

            streams.Add(new CapturedStream(name, reader.BytesRead, frames));
            offset += (int)reader.BytesRead;
        }

        if (!name.StartsWith("(bytes)", StringComparison.Ordinal)) Parsed[name] = streams;
        return streams;
    }

    /// <summary>The objects a named capture file carries, in order, with framing and resets left out.</summary>
    internal static IReadOnlyList<JavaValue> ObjectsOf(string name) => Objects(Read(name), name);

    /// <summary>The objects some bytes carry, in order. Used for a truncated copy, which is not cached.</summary>
    internal static IReadOnlyList<JavaValue> Objects(byte[] bytes, string name = "(bytes)")
        => ReadAllStreams(name, bytes).SelectMany(stream => stream.Frames)
            .Where(frame => frame.Kind == JavaStreamFrameKind.Object)
            .Select(frame => frame.Value!)
            .ToList();
}
