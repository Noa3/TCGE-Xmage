using System.Buffers.Binary;

namespace TCGEngine.XMage;

/// <summary>
/// Builds the object graphs one JBoss Remoting call to an XMage server is made of.
///
/// WHY A SEPARATE BUILDER INSTEAD OF CALL-SITE CODE. Every call on this wire is the same four nested
/// classes - <c>InvocationRequest</c> over an <c>InternalInvocation</c> or a
/// <c>NameBasedInvocation</c>, over an <c>Object[]</c> of parameters, beside a <c>String[]</c> of
/// their declared types - and getting one field of the wrapper wrong does not produce an error: the
/// server answers a malformed <c>InvocationRequest</c> with a remoting exception at best and with a
/// silently different answer at worst (the <c>subsystem</c> decides which object the method name is
/// looked up on, so a missing one is "no such method" on the remoting layer rather than on XMage).
/// Building the wrapper in one place is what keeps forty calls from becoming forty copies of it.
///
/// EVERY SHAPE HERE IS READ OUT OF THE CAPTURE, not invented. The authority is
/// <c>tests/fixtures/xmage/2026-12-11-beta/wire_client_005718_1_p17171.bin</c> - the twelve messages
/// a working client sent to beta.xmage.today and the server answered - and the reference writer it
/// came from is <c>scratch/xmage-bridge/xmage-rust/src/jwrite.rs</c> (MIT). Where the capture cannot
/// show a shape (it never joined a table), the reference file is cited instead, and the comment says
/// which of the two it was.
///
/// NOTHING HERE WRITES BYTES. The values are <see cref="JavaValue"/> graphs for
/// <see cref="JavaStreamWriter"/>, which is the only place this project knows the wire encoding.
/// </summary>
public static class XmageCalls
{
    /// <summary>
    /// The subsystem a game call is dispatched on. The remoting layer looks the method up on the
    /// object named by this string, so every <c>connectUser</c>/<c>getServerState</c>/<c>roomGetAllTables</c>
    /// call carries it and no remoting-internal call does.
    /// Evidence: messages 5-9 of <c>wire_client_005718_1_p17171.bin</c>.
    /// </summary>
    public const string MageServerSubsystem = "MAGE.INTERFACES.MAGESERVER";

    /// <summary>The subsystem the callback listener is registered and unregistered on, and the one the server's pushes arrive on. Evidence: messages 3, 4 and 10 of the client capture, and <c>wire_server_005718_3_p17179.bin</c>.</summary>
    public const string CallbackSubsystem = "CALLBACK";

    /// <summary>The remoting's own commands, sent as the <c>arg</c> of a request with no invocation in front of them.</summary>
    public const string PingCommand = "$PING$";

    /// <summary>Ends the connection lease. The last message of the captured session, and the only polite way to leave.</summary>
    public const string DisconnectCommand = "$DISCONNECT$";

    /// <summary>The Java class name of a string parameter, as it appears in a <c>NameBasedInvocation.sig</c>.</summary>
    public const string StringSignature = "java.lang.String";

    /// <summary>The Java class name of a <c>java.util.UUID</c> parameter.</summary>
    public const string UuidSignature = "java.util.UUID";

    /// <summary>
    /// One <c>InvocationRequest</c>: the argument, the callback locator (only the listener commands
    /// carry one), the two payload maps, the session id and the subsystem. Passing <c>null</c> writes
    /// a Java <c>null</c>, which is what the capture does for the fields a given call does not use -
    /// the difference between "absent" and "empty map" is visible to the server.
    /// </summary>
    /// <remarks>
    /// Evidence: message 5 (<c>connectUser</c>) has <c>locator</c>, <c>requestPayload</c> and
    /// <c>returnPayload</c> all null; message 3 (<c>addListener</c>) sets locator and requestPayload
    /// and leaves <c>returnPayload</c> null.
    /// </remarks>
    public static JavaObject Request(
        JavaValue? arg,
        JavaValue? locator = null,
        JavaValue? requestPayload = null,
        JavaValue? returnPayload = null,
        string? sessionId = null,
        string? subsystem = null)
        => JavaObject.WithDefaults(XmageClasses.InvocationRequest)
            .SetField("arg", arg ?? JavaValue.Null)
            .SetField("locator", locator ?? JavaValue.Null)
            .SetField("requestPayload", requestPayload ?? JavaValue.Null)
            .SetField("returnPayload", returnPayload ?? JavaValue.Null)
            .SetField("sessionId", sessionId is null ? JavaValue.Null : JavaValue.Text(sessionId))
            .SetField("subsystem", subsystem is null ? JavaValue.Null : JavaValue.Text(subsystem));

    /// <summary>
    /// A remoting-internal call (<c>getSecondaryInvokerLocator</c>, <c>addListener</c>,
    /// <c>removeListener</c>, <c>handleCallback</c>): an <c>InternalInvocation</c>, which is the
    /// <c>RemoteInvocation</c> fields and nothing else - no parameter array, no signature array.
    /// </summary>
    /// <remarks>
    /// Evidence: message 2 of the client capture writes <c>getSecondaryInvokerLocator</c> as an
    /// <c>InternalInvocation</c> whose <c>params</c> is null; the server sends
    /// <c>handleCallback</c> the same way (<c>wire_server_005718_3_p17179.bin</c>).
    /// </remarks>
    public static JavaObject Internal(string method)
        => JavaObject.WithDefaults(XmageClasses.InternalInvocation)
            .SetField("methodName", JavaValue.Text(method))
            .SetField("params", JavaValue.Null);

    /// <summary>
    /// A named XMage call: the method, its parameters, and the Java type name of each one.
    /// </summary>
    /// <remarks>
    /// The two lists are not symmetrical, and both halves of the asymmetry are in the capture:
    /// <list type="bullet">
    ///   <item><c>getServerState</c> (message 6) has NO <c>params</c> at all - a Java <c>null</c> -
    ///   while its <c>sig</c> is a real, empty <c>String[]</c>. Writing an empty array where the
    ///   reference writes null, or no array where it writes an empty one, is the kind of difference
    ///   a server is free to read as a different overload;</item>
    ///   <item>the signature names are the <c>java.lang.String</c> form with dots, not the field
    ///   descriptor form with slashes that a class descriptor uses - <c>jwrite.rs:409-422</c>.</item>
    /// </list>
    /// </remarks>
    public static JavaObject NameBased(string method, params (JavaValue Value, string Signature)[] args)
    {
        var values = new JavaValue[args.Length];
        var signatures = new JavaValue[args.Length];
        for (var index = 0; index < args.Length; index++)
        {
            values[index] = args[index].Value;
            signatures[index] = JavaValue.Text(args[index].Signature);
        }

        var invocation = JavaObject.WithDefaults(XmageClasses.NameBasedInvocation)
            .SetField("methodName", JavaValue.Text(method))
            // An empty parameter list is null, an empty signature list is an empty array. See the
            // summary above: this is the capture's shape for getServerState, not a shortcut.
            .SetField("params", args.Length == 0
                ? JavaValue.Null
                : new JavaObjectArray(XmageClasses.ObjectArray, values))
            .SetField("sig", new JavaObjectArray(XmageClasses.StringArray, signatures));
        return invocation;
    }

    /// <summary>
    /// A <c>java.util.HashMap</c> the way this wire writes one: the two declared fields, then block
    /// data holding the bucket count and the entry count, then key and value as separate objects.
    /// </summary>
    /// <remarks>
    /// The eight payload bytes - and the <c>threshold</c> that goes to zero for an empty map - are
    /// read out of <c>wire_client_005718_1_p17171.bin</c>: the three-entry lease ping carries
    /// <c>77 08 00000010 00000003</c>, the empty <c>returnPayload</c> carries
    /// <c>00000010 00000000</c> with <c>threshold</c> 0. The same rule is in
    /// <c>jwrite.rs:424-439</c>. Bucket count 16 is Java's default and is written even by an empty
    /// map, which is why reading a map's capacity from its declared fields (there are none) fails.
    /// </remarks>
    public static JavaObject HashMap(IReadOnlyList<(string Key, JavaValue Value)> entries)
    {
        var map = JavaObject.WithDefaults(XmageClasses.HashMap)
            .SetField("loadFactor", JavaValue.Float(0.75f))
            .SetField("threshold", JavaValue.Int(entries.Count == 0 ? 0 : 12));
        map.AddCustom(JavaValue.Block(CapacityAndSize(16, entries.Count)));
        foreach (var entry in entries)
        {
            map.AddCustom(JavaValue.Text(entry.Key));
            map.AddCustom(entry.Value);
        }

        return map;
    }

    /// <summary>A <c>java.util.HashMap</c> with one entry, the shape every remoting metadata map in this protocol starts from.</summary>
    public static JavaObject HashMap(params (string Key, JavaValue Value)[] entries) => HashMap((IReadOnlyList<(string, JavaValue)>)entries);

    /// <summary>
    /// A <c>java.util.ArrayList</c>: the size declared as a field, the same size again in block data,
    /// then the elements. Both counts have to agree or <see cref="JavaObject.ListItems"/> refuses the
    /// list, because a short list read as a full one is a table that quietly is not there.
    /// </summary>
    /// <remarks>
    /// Evidence: the <c>connectHomes</c> list of the callback locator in message 3 of the client
    /// capture, and the 22-table list of message 9 of the server capture.
    /// </remarks>
    public static JavaObject ArrayList(IReadOnlyList<JavaValue> items)
    {
        var list = JavaObject.WithDefaults(XmageClasses.ArrayList)
            .SetField("size", JavaValue.Int(items.Count));
        list.AddCustom(JavaValue.Block(Int32Bytes(items.Count)));
        foreach (var item in items) list.AddCustom(item);
        return list;
    }

    /// <summary>The metadata map the remoting layer keys a callback listener by. <paramref name="listenerId"/> is only present on <c>addListener</c>/<c>removeListener</c>, not inside the locator's own <c>parameters</c>.</summary>
    /// <remarks>
    /// Evidence: message 3 of the client capture - <c>callbackServerHost</c>,
    /// <c>callbackServerPort</c> (as TEXT, not a number), <c>callbackServerProtocol=bisocket</c>,
    /// <c>isCallbackServer=true</c>, plus <c>listenerId</c>.
    /// </remarks>
    public static JavaObject CallbackMetadata(string host, int port, string? listenerId)
    {
        var entries = new List<(string, JavaValue)>
        {
            ("callbackServerHost", JavaValue.Text(host)),
            ("callbackServerPort", JavaValue.Text(port.ToString())),
            ("callbackServerProtocol", JavaValue.Text("bisocket")),
            ("isCallbackServer", JavaValue.Text("true")),
        };
        if (listenerId is not null) entries.Add(("listenerId", JavaValue.Text(listenerId)));
        return HashMap(entries);
    }

    /// <summary>The URI half of a callback locator: the path the remoting layer appends is <c>/callback</c> and the query repeats the metadata (capture message 3).</summary>
    public static string CallbackLocatorUri(string host, int port)
    {
        var query = $"callbackServerHost={host}&callbackServerPort={port}&callbackServerProtocol=bisocket&isCallbackServer=true";
        return $"bisocket://{host}:{port}/callback?{query}";
    }

    /// <summary>
    /// The <c>org.jboss.remoting.InvokerLocator</c> that registers this client as a callback server.
    /// </summary>
    /// <remarks>
    /// SHAPE: <c>jwrite.rs:468-495</c> - the same <c>Home</c> object in <c>homeInUse</c>,
    /// <c>homes</c> and <c>connectHomes</c>, <c>parameters</c> the metadata without a listener id,
    /// <c>path</c> "/callback", <c>protocol</c> "bisocket", and <c>originalURL</c> equal to
    /// <c>uri</c>. The capture's own callback locator (<c>wire_server_005718_3_p17179.bin</c>, the
    /// <c>server_locator</c> the server sends back) has the identical field set, which is the closest
    /// thing to a second witness that this is how a locator is meant to look.
    ///
    /// WHAT HOST AND PORT MEAN HERE is the one question this layer must not get wrong, and the answer
    /// is in <see cref="BisocketConnection"/>: for the bisocket transport these two fields are an
    /// identity the server keys the listener by, not an address it dials.
    /// </remarks>
    public static JavaObject CallbackLocator(string host, int port)
    {
        var home = JavaObject.WithDefaults(XmageClasses.Home)
            .SetField("port", JavaValue.Int(port))
            .SetField("host", JavaValue.Text(host));
        var homes = ArrayList(new JavaValue[] { home });
        var uri = CallbackLocatorUri(host, port);
        return JavaObject.WithDefaults(XmageClasses.InvokerLocator)
            .SetField("port", JavaValue.Int(port))
            .SetField("connectHomes", homes)
            .SetField("homeInUse", home)
            .SetField("homes", homes)
            .SetField("host", JavaValue.Text(host))
            .SetField("originalURL", JavaValue.Text(uri))
            .SetField("parameters", CallbackMetadata(host, port, listenerId: null))
            .SetField("path", JavaValue.Text("/callback"))
            .SetField("protocol", JavaValue.Text("bisocket"))
            .SetField("query", JavaValue.Text(uri[(uri.IndexOf('?') + 1)..]))
            .SetField("uri", JavaValue.Text(uri));
    }

    /// <summary>
    /// The <c>java.util.UUID</c> a call hands back to the server (a room id, a table id).
    /// </summary>
    /// <remarks>
    /// The two halves are Java's big-endian pair, so this is the exact inverse of
    /// <see cref="JavaObject.TryGetGuid"/> - and it round-trips against the capture's own value:
    /// message 8 sends <c>6a23ef5f-26c0-4049-a237-5d49d9a18bfd</c> as
    /// <c>mostSigBits=7648219784156299337</c>, <c>leastSigBits=-6757830144080901123</c>
    /// (<c>XmageJavaStreamTests.MainRoomIdRoundTripsThroughBothDirectionsOfTheCapture</c>).
    /// </remarks>
    public static JavaObject Uuid(Guid id)
    {
        var bytes = id.ToByteArray();
        // A Guid's first three parts are little-endian in memory and Java's mostSigBits is those same
        // bytes read big-endian, so the parts are converted individually; the trailing eight bytes
        // already are the RFC order and go over as one big-endian long.
        var most = ((ulong)BinaryPrimitives.ReadUInt32LittleEndian(bytes.AsSpan(0, 4)) << 32)
            | ((ulong)BinaryPrimitives.ReadUInt16LittleEndian(bytes.AsSpan(4, 2)) << 16)
            | BinaryPrimitives.ReadUInt16LittleEndian(bytes.AsSpan(6, 2));
        var least = BinaryPrimitives.ReadInt64BigEndian(bytes.AsSpan(8, 8));
        return JavaObject.WithDefaults(XmageClasses.Uuid)
            .SetField("mostSigBits", JavaValue.Long(unchecked((long)most)))
            .SetField("leastSigBits", JavaValue.Long(least));
    }

    /// <summary>
    /// The <c>mage.utils.MageVersion</c> that <c>connectUser</c> sends as its fifth parameter. It has to equal the
    /// server's own, so it is the version <c>getServerState</c> answered with (see <see cref="XmageWireVersion"/>).
    /// </summary>
    /// <remarks>
    /// The version is sent as four fields plus an empty <c>buildTime</c>; the capture's message 5 has
    /// <c>1.4.63 + buildTime "" + releaseInfo "V2"</c>, i.e. the string "1.4.63-V2" split at the dash.
    /// </remarks>
    public static JavaObject MageVersion(XmageWireVersion version)
        => JavaObject.WithDefaults(XmageClasses.MageVersion)
            .SetField("major", JavaValue.Int(version.Major))
            .SetField("minor", JavaValue.Int(version.Minor))
            .SetField("release", JavaValue.Int(version.Release))
            .SetField("buildTime", JavaValue.Text(""))
            .SetField("releaseInfo", JavaValue.Text(version.Info));

    /// <summary>
    /// The <c>org.jboss.remoting.ClientHolder</c> that carries a lease renewal: the lease period in
    /// milliseconds, <c>enableLease=true</c>, and the session id the server is renewing.
    /// </summary>
    /// <remarks>
    /// Evidence: message 1 of the client capture, whose holder declares
    /// <c>leasePeriod=12000</c> - the value message 0 of the server capture handed back as
    /// <c>clientLeasePeriod</c>. The period is a <c>long</c> field, so an <c>int</c> here is refused
    /// by the writer rather than truncated.
    /// </remarks>
    public static JavaObject ClientHolder(string sessionId, long leasePeriodMillis)
        => JavaObject.WithDefaults(XmageClasses.ClientHolder)
            .SetField("leasePeriod", JavaValue.Long(leasePeriodMillis))
            .SetField("config", HashMap(("enableLease", JavaValue.Text("true"))))
            .SetField("sessionId", JavaValue.Text(sessionId));

    /// <summary>
    /// A boxed <c>java.lang.Integer</c>, the third parameter of <c>sendPlayerInteger</c>. The interface
    /// declares <c>Integer</c> and not <c>int</c>
    /// (<c>scratch/xmage-bridge/mage-src/Mage.Common/src/main/java/mage/interfaces/MageServer.java:119</c>),
    /// so an answer goes out as an object of that class rather than as a bare four-byte field.
    /// </summary>
    public static JavaObject Boxed(int value)
        => JavaObject.WithDefaults(XmageClasses.Integer).SetField("value", JavaValue.Int(value));

    /// <summary>
    /// An enum constant of a class this catalog knows, the form every <c>PlayerAction</c> and
    /// <c>ManaType</c> argument takes. Java writes a constant as its class plus its name, not its
    /// ordinal, so a renamed constant is visible on the wire and a new one is not.
    /// </summary>
    public static JavaEnum Enumerate(JavaClassDesc enumClass, string constant)
    {
        if (!enumClass.IsEnumClass)
        {
            throw new JavaStreamException($"{enumClass.Name} is not an enum class, so it has no constant '{constant}'");
        }

        return new JavaEnum(enumClass, constant);
    }

    /// <summary>A <c>java.lang.Boolean</c>. XMage answers most of its boolean calls with a boxed one, and its <c>ping</c> and <c>connectSetUserData</c> calls expect the server to be able to read one back.</summary>
    public static JavaObject Boxed(bool value)
        => JavaObject.WithDefaults(XmageClasses.Boolean).SetField("value", JavaValue.Bool(value));

    /// <summary>
    /// The <c>mage.players.net.UserData</c> a guest sends with <c>connectSetUserData</c>.
    /// </summary>
    /// <remarks>
    /// These are the values message 7 of the client capture actually sent for a guest -
    /// <c>groupId=2</c>, <c>avatarId=10</c>, <c>autoTargetLevel=1</c>, <c>flagName="world"</c>, empty
    /// history strings, an empty <c>requestedHandPlayersList</c>, and priority stops at Main 1 and
    /// Main 2 of both turns and nowhere else. They are copied rather than invented because a guest's
    /// preferences are the one thing the server happily remembers, and a lobby visitor has no
    /// opinion worth asserting about them.
    /// <para>
    /// One value is not the capture's: <c>manaPoolAutomaticRestricted</c> is off. With it on, mana that was in the
    /// pool before a spell was announced pays nothing until its symbol is clicked (<c>ManaPool.pay</c>), while XMage
    /// still lists the spell as castable with it - a payment nobody at this client could finish.
    /// </para>
    /// </remarks>
    public static JavaObject GuestUserData(XmageWireVersion version)
    {
        var turnStops = JavaObject.WithDefaults(XmageClasses.In(version, XmageClasses.SkipPrioritySteps))
            .SetField("main1", JavaValue.Bool(true))
            .SetField("main2", JavaValue.Bool(true));
        var steps = JavaObject.WithDefaults(XmageClasses.In(version, XmageClasses.UserSkipPrioritySteps))
            .SetField("stopOnAllEndPhases", JavaValue.Bool(true))
            .SetField("stopOnAllMainPhases", JavaValue.Bool(true))
            .SetField("stopOnDeclareAttackers", JavaValue.Bool(true))
            .SetField("stopOnDeclareBlockersWithAnyPermanents", JavaValue.Bool(true))
            .SetField("stopOnStackNewObjects", JavaValue.Bool(true))
            .SetField("opponentTurn", turnStops)
            .SetField("yourTurn", turnStops);
        return JavaObject.WithDefaults(XmageClasses.In(version, XmageClasses.UserData))
            .SetField("allowRequestShowHandCards", JavaValue.Bool(true))
            .SetField("autoOrderTrigger", JavaValue.Bool(true))
            .SetField("autoTargetLevel", JavaValue.Int(1))
            .SetField("avatarId", JavaValue.Int(10))
            .SetField("confirmEmptyManaPool", JavaValue.Bool(true))
            .SetField("groupId", JavaValue.Int(2))
            .SetField("manaPoolAutomatic", JavaValue.Bool(true))
            .SetField("manaPoolAutomaticRestricted", JavaValue.Bool(false))
            .SetField("useSameSettingsForReplacementEffects", JavaValue.Bool(true))
            .SetField("flagName", JavaValue.Text("world"))
            .SetField("matchHistory", JavaValue.Text(""))
            .SetField("requestedHandPlayersList", HashMap())
            .SetField("tourneyHistory", JavaValue.Text(""))
            .SetField("userIdStr", JavaValue.Text(""))
            .SetField("userSkipPrioritySteps", steps);
    }

    /// <summary>
    /// An <c>InvocationResponse</c> handed back over a callback socket, for the case where the server
    /// asked for one.
    /// </summary>
    /// <remarks>
    /// A callback arrives as an <c>InvocationRequest</c> on a socket we own, and JBoss expects an
    /// answer unless the request says otherwise: <c>wire.rs:333-342</c> sends this response when the
    /// request is not one-way, and only a bare version byte when its payload says
    /// <c>oneway=true</c>. The captured push does say <c>oneway=true</c>, which is why the client half
    /// of that socket (<c>wire_client_005718_3_p17179.bin</c>) is 43 bytes and holds nothing after
    /// the stream header.
    /// </remarks>
    public static JavaObject Response(string? sessionId)
        => JavaObject.WithDefaults(XmageClasses.InvocationResponse)
            .SetField("isException", JavaValue.Bool(false))
            .SetField("payload", JavaValue.Null)
            .SetField("result", JavaValue.Null)
            .SetField("sessionId", sessionId is null ? JavaValue.Null : JavaValue.Text(sessionId));

    /// <summary>A <c>uuid</c> parameter ready for a <c>NameBased</c> call: the value and the type name it must declare.</summary>
    public static (JavaValue Value, string Signature) UuidArgument(Guid id) => (Uuid(id), UuidSignature);

    /// <summary>A string parameter ready for a <c>NameBased</c> call.</summary>
    public static (JavaValue Value, string Signature) StringArgument(string value) => (JavaValue.Text(value), StringSignature);

    private static byte[] CapacityAndSize(int capacity, int size)
    {
        var bytes = new byte[8];
        Int32To(bytes, 0, capacity);
        Int32To(bytes, 4, size);
        return bytes;
    }

    private static byte[] Int32Bytes(int value)
    {
        var bytes = new byte[4];
        Int32To(bytes, 0, value);
        return bytes;
    }

    private static void Int32To(byte[] target, int offset, int value) => BinaryPrimitives.WriteInt32BigEndian(target.AsSpan(offset, 4), value);
}
