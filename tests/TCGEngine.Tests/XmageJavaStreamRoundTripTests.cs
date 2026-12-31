// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.XMage;

namespace TCGEngine.Tests;

/// <summary>
/// Writing XMage calls and reading them back.
///
/// A codec that agrees with itself proves nothing, so each test here is anchored on something the
/// capture shows a real peer doing: the framing that opens a message, the block-data payload of a
/// <c>HashMap</c>, the inherited field order, the sharing of a value written twice. Where a test can
/// compare with the capture's bytes it does; where it cannot - because the capture only ever reads
/// that shape - it says so instead of implying a proof it does not have.
/// </summary>
public sealed class XmageJavaStreamRoundTripTests
{
    /// <summary>
    /// A <c>connectUser</c> call, in the shape message 5 of the captured client stream has it, built
    /// from the class contract, written, and read back.
    /// </summary>
    [Fact]
    public void ConnectCallWrittenFromTheClassContractReadsBackAsTheSameCall()
    {
        var version = JavaObject.WithDefaults(XmageClasses.MageVersion)
            .SetField("major", JavaValue.Int(1))
            .SetField("minor", JavaValue.Int(4))
            .SetField("release", JavaValue.Int(63))
            .SetField("buildTime", JavaValue.Text(""))
            .SetField("releaseInfo", JavaValue.Text("V2"));
        var session = JavaValue.Text("1f46c16d-e90f-4eb4-8663-615e59c6e0ac");
        var invocation = JavaObject.WithDefaults(XmageClasses.NameBasedInvocation)
            .SetField("methodName", JavaValue.Text("connectUser"))
            .SetField("params", new JavaObjectArray(XmageClasses.ObjectArray, new JavaValue[]
            {
                JavaValue.Text("TCGWireProbe"), JavaValue.Text(""), session, JavaValue.Text(""), version,
                JavaValue.Text("TCGEngine:00000000-0000-4000-8000-000000000001"),
            }))
            .SetField("sig", new JavaObjectArray(XmageClasses.StringArray, new JavaValue[]
            {
                JavaValue.Text("java.lang.String"), JavaValue.Text("java.lang.String"),
                JavaValue.Text("java.lang.String"), JavaValue.Text("java.lang.String"),
                JavaValue.Text("mage.utils.MageVersion"), JavaValue.Text("java.lang.String"),
            }));
        var request = JavaObject.WithDefaults(XmageClasses.InvocationRequest)
            .SetField("arg", invocation)
            .SetField("sessionId", JavaValue.Text("58ff8ace-49f7-41ea-934a-139c003f87b7"))
            .SetField("subsystem", JavaValue.Text("MAGE.INTERFACES.MAGESERVER"));

        var read = (JavaObject)RoundTrip(request);

        Assert.Equal("org.jboss.remoting.InvocationRequest", read.ClassName);
        Assert.Equal("MAGE.INTERFACES.MAGESERVER", read.StringField("subsystem"));
        Assert.Equal("58ff8ace-49f7-41ea-934a-139c003f87b7", read.StringField("sessionId"));
        Assert.True(read.Field("locator").IsNull);
        Assert.True(read.Field("requestPayload").IsNull);

        var readInvocation = read.Field("arg").AsObject();
        Assert.Equal("org.jboss.remoting.invocation.NameBasedInvocation", readInvocation.ClassName);
        // The UID is the server's check on the class, so it has to come back as
        // a5b1e8e135d3a1c9 - what tests/fixtures/xmage/xmage-java-classes.txt records.
        Assert.Equal(0xA5B1E8E135D3A1C9UL, readInvocation.Class.SerialVersionUid);
        Assert.Equal("connectUser", readInvocation.StringField("methodName"));
        Assert.Equal(6, readInvocation.Field("params").AsItems().Count);
        Assert.Equal("TCGWireProbe", readInvocation.Field("params").AsItems()[0].AsText());
        Assert.Equal("1f46c16d-e90f-4eb4-8663-615e59c6e0ac", readInvocation.Field("params").AsItems()[2].AsText());
        Assert.Equal(63, (int)readInvocation.Field("params").AsItems()[4].AsObject().IntegerField("release"));
        Assert.Equal("V2", readInvocation.Field("params").AsItems()[4].AsObject().StringField("releaseInfo"));
        Assert.Equal(6, readInvocation.Field("sig").AsItems().Count);
        Assert.Equal("mage.utils.MageVersion", readInvocation.Field("sig").AsItems()[4].AsText());

        // Java writes a class's inherited fields first, and the reader hands them back in that order;
        // a stage that walked the list by index instead of by name would otherwise read `sig` where
        // `params` belongs.
        Assert.Equal(new[] { "methodName", "params", "sig" }, readInvocation.Fields.Select(field => field.Name).ToArray());
        Assert.Equal("org.jboss.remoting.invocation.RemoteInvocation", readInvocation.Class.SuperClass!.Name);
        Assert.Equal(0xB4C7C3284A38B7C4UL, readInvocation.Class.SuperClass!.SerialVersionUid);
    }

    /// <summary>
    /// Every message opens the way the capture opens its twenty-four: the stream header once, then a
    /// block-data version byte and a stream reset before each object.
    /// </summary>
    [Fact]
    public void MessageFramingMatchesTheCapturedPrefixByteForByte()
    {
        var bytes = Write(writer =>
        {
            writer.WriteMessage(JavaValue.Text("$PING$"));
            writer.WriteMessage(JavaValue.Text("$DISCONNECT$"));
        });

        Assert.Equal(new byte[] { 0xAC, 0xED, 0x00, 0x05, 0x77, 0x01, 0x16, 0x79 }, bytes[..8]);

        // The second message opens with the same four bytes. The reset between them is what empties
        // the handle table, so a handle from the first message cannot be pointed at from the second.
        var second = IndexOf(bytes, new byte[] { 0x77, 0x01, 0x16, 0x79 }, 8);
        Assert.True(second > 8, "the second message carries no framing of its own");

        var reader = new JavaStreamReader(new MemoryStream(bytes));
        Assert.Equal(JavaStreamWriter.RemotingVersion, reader.ReadTransportByte());
        Assert.Equal("$PING$", reader.ReadObject().AsText());
        Assert.Equal(JavaStreamWriter.RemotingVersion, reader.ReadTransportByte());
        Assert.Equal("$DISCONNECT$", reader.ReadObject().AsText());
        Assert.False(reader.TryReadObject(out var rest));
        Assert.Null(rest);
        Assert.Equal(bytes.LongLength, reader.BytesRead);
    }

    /// <summary>The same graph, written twice, must produce the same bytes: nothing here may depend on hash order.</summary>
    [Fact]
    public void WritingTheSameGraphTwiceProducesTheSameBytes()
    {
        Assert.Equal(Write(w => w.WriteMessage(LobbySnapshotCall())), Write(w => w.WriteMessage(LobbySnapshotCall())));

        // And in the sharing mode, whose handle numbering has to agree with a reader: handles are
        // assigned in write order, so this is deterministic too - and it is smaller, which is the
        // whole reason it exists.
        byte[] Shared() => Write(w =>
        {
            w.ShareReferences = true;
            w.WriteMessage(LobbySnapshotCall());
        });
        Assert.Equal(Shared(), Shared());

        // This call holds no value twice, so sharing changes nothing about it - the mode adds no
        // references where there is nothing to reference, and the byte-exact reproduction of a
        // captured call is unaffected by it.
        Assert.Equal(Write(w => w.WriteMessage(LobbySnapshotCall())), Shared());
    }

    /// <summary>
    /// A value written twice is written twice by default - what the captured client bytes do and what
    /// a live server accepted - and becomes one handle when sharing is on.
    /// </summary>
    [Fact]
    public void AValueWrittenTwiceSharesOneHandleOnlyWhenSharingIsOn()
    {
        var session = JavaValue.Text("93765214-e609-47ba-9ec3-f6fc6239bad9");
        var inner = JavaObject.WithDefaults(XmageClasses.InvocationResponse)
            .SetField("sessionId", session)
            .SetField("result", JavaObject.WithDefaults(XmageClasses.Boolean).SetField("value", JavaValue.Bool(true)));
        var outer = JavaObject.WithDefaults(XmageClasses.InvocationResponse)
            .SetField("result", inner)
            .SetField("sessionId", session);

        var unshared = (JavaObject)RoundTrip(outer);
        var shared = (JavaObject)RoundTrip(outer, share: true);

        // Read back through the handle table the writer used. Sharing has to arrive as one object
        // again and not as two equal ones: the capture's own nested response is one session id reached
        // from two fields, and a bridge that sees two copies cannot tell them apart later.
        Assert.NotSame(unshared.Field("sessionId"), unshared.Field("result").AsObject().Field("sessionId"));
        Assert.Same(shared.Field("sessionId"), shared.Field("result").AsObject().Field("sessionId"));

        // A reference is an absolute handle: TC_REFERENCE followed by 0x7E0000 and the index.
        var withReferences = Write(w =>
        {
            w.ShareReferences = true;
            w.WriteMessage(outer);
        });
        var plain = Write(w => w.WriteMessage(outer));
        Assert.True(IndexOf(withReferences, new byte[] { 0x71, 0x00, 0x7E, 0x00 }, 0) > 0);
        Assert.True(IndexOf(plain, new byte[] { 0x71, 0x00, 0x7E, 0x00 }, 0) < 0);
        Assert.True(withReferences.Length < plain.Length, "sharing wrote more bytes, not fewer");
    }

    /// <summary>
    /// A <c>HashMap</c>, written the way the capture shows Java writing one: the two declared fields
    /// raw, then eight bytes of block data - bucket count and entry count - and only then the entries.
    /// Not the twelve bytes the JDK's <c>writeObject</c> alone would suggest: the load factor is
    /// already a declared field, and both maps in the server's own bytes carry eight.
    /// </summary>
    [Fact]
    public void HashMapTravelsWithItsSizeInBlockDataAndItsEntriesAfterIt()
    {
        var map = HashMap(("timeStamp", JavaValue.Text("1796947038574")), ("timeout", JavaValue.Text("8000")));

        var bytes = Write(w => w.WriteMessage(map));

        // 77 08: one block-data chunk of eight bytes - bucket count sixteen, entry count two - which
        // is exactly the shape both maps in the server's own reply carry.
        Assert.True(IndexOf(bytes, new byte[] { 0x77, 0x08, 0x00, 0x00, 0x00, 0x10, 0x00, 0x00, 0x00, 0x02 }, 0) > 0,
            "the map's payload is not the block-data chunk the capture shows");

        var read = (JavaObject)RoundTrip(map);
        Assert.Equal("java.util.HashMap", read.ClassName);
        Assert.Equal(0.75f, (float)read.Field("loadFactor").AsNumber());

        // Both maps in the server's reply declare threshold 12 - sixteen buckets at the default load
        // factor - whatever they hold, so the value written here is that constant and not a guess.
        Assert.Equal(12, (int)read.IntegerField("threshold"));
        Assert.Equal("1796947038574", read.MapValue("timeStamp").AsText());
        Assert.Equal("8000", read.MapValue("timeout").AsText());
        Assert.Equal(2, read.MapEntries().Count());

        // The block chunk stays visible as content, because that is what it is: the same chunk is how
        // an ArrayList says how many elements it wrote.
        var block = Assert.IsType<JavaBlockData>(read.Custom[0]);
        Assert.Equal(new byte[] { 0x00, 0x00, 0x00, 0x10, 0x00, 0x00, 0x00, 0x02 }, block.Value);
    }

    /// <summary>
    /// An <c>ArrayList</c> of enum constants - the shape XMage's <c>playerTypes</c> has - keeps its
    /// declared size, its block-data count and its enum types through a round trip.
    /// </summary>
    [Fact]
    public void ArrayListOfEnumsRoundTripsWithItsDeclaredSize()
    {
        var list = ArrayList(
            new JavaEnum(XmageClasses.PlayerType, "HUMAN"),
            new JavaEnum(XmageClasses.PlayerType, "COMPUTER_DRAFT_BOT"));

        var read = (JavaObject)RoundTrip(list);
        Assert.Equal("java.util.ArrayList", read.ClassName);
        Assert.Equal(2, (int)read.IntegerField("size"));
        var constants = read.ListItems().Cast<JavaEnum>().ToList();
        Assert.Equal(new[] { "HUMAN", "COMPUTER_DRAFT_BOT" }, constants.Select(value => value.Name));
        Assert.Equal("mage.players.PlayerType", constants[0].Class.Name);
        Assert.Equal("java.lang.Enum", constants[0].Class.SuperClass!.Name);
        Assert.True(constants[0].Class.IsEnumClass);
        Assert.Equal(new byte[] { 0x00, 0x00, 0x00, 0x02 }, Assert.IsType<JavaBlockData>(read.Custom[0]).Value);
    }

    /// <summary>
    /// A collection whose declared size disagrees with what it carries is refused rather than
    /// shortened in silence: the two arrive separately, so only a check can notice.
    /// </summary>
    [Fact]
    public void ArrayListWhoseDeclaredSizeDisagreesWithItsElementsIsRefused()
    {
        var list = JavaObject.WithDefaults(XmageClasses.ArrayList).SetField("size", JavaValue.Int(3));
        list.AddCustom(JavaValue.Block(Be(2)));
        list.AddCustom(new JavaEnum(XmageClasses.PlayerType, "HUMAN"));

        var read = (JavaObject)RoundTrip(list);
        var error = Assert.Throws<JavaStreamException>(() => read.ListItems().ToList());
        Assert.Contains("says 3 elements and carries 1", error.Message, StringComparison.Ordinal);
    }

    /// <summary>
    /// Arrays of primitives and bytes. The reader decodes what Java packed - the reference port left
    /// these opaque - and the writer takes the descriptor from the caller, because the class contract
    /// lists only the array classes XMage is known to send.
    /// </summary>
    [Fact]
    public void PrimitiveArraysAndByteArraysRoundTrip()
    {
        var numbers = new JavaPrimitiveArray(
            new JavaClassDesc("[I", 0, JavaClassFlag.Serializable, Array.Empty<JavaFieldDesc>()),
            JavaKind.Int32,
            new[] { 1L, -2L, 2_000_000_000L, unchecked((long)uint.MaxValue) });
        var read = (JavaPrimitiveArray)RoundTrip(numbers);
        Assert.Equal(JavaKind.Int32, read.ElementKind);
        Assert.Equal(4, read.Count);
        Assert.Equal(1, read.Int32At(0));
        Assert.Equal(-2, read.Int32At(1));
        Assert.Equal(2_000_000_000, read.Int32At(2));
        Assert.Equal(-1, read.Int32At(3));

        // A byte[] is the one array class whose serialization UID is known from bytes rather than
        // from the class contract: acf317f8060854e0, which the server itself wrote as the class of a
        // ZippedObjectImpl payload in wire_server_005718_3_p17179.bin.
        var payload = new byte[] { 0x1F, 0x8B, 0x08, 0x00, 0xFF, 0xFE };
        var bytes = (JavaBytes)RoundTrip(JavaValue.Bytes(payload));
        Assert.Equal("[B", bytes.ClassName);
        Assert.Equal(payload, bytes.Value);

        var flags = new JavaPrimitiveArray(
            new JavaClassDesc("[Z", 0, JavaClassFlag.Serializable, Array.Empty<JavaFieldDesc>()),
            JavaKind.Boolean,
            new[] { 1L, 0L, 1L });
        var readFlags = (JavaPrimitiveArray)RoundTrip(flags);
        Assert.True(readFlags.BooleanAt(0));
        Assert.False(readFlags.BooleanAt(1));
        Assert.True(readFlags.BooleanAt(2));
    }

    /// <summary>A class that inherits its fields, written with the parent's descriptor and no repeated field list.</summary>
    [Fact]
    public void InternalInvocationWritesItsParentsFieldsAndItsOwnUid()
    {
        var call = JavaObject.WithDefaults(XmageClasses.InternalInvocation)
            .SetField("methodName", JavaValue.Text("getSecondaryInvokerLocator"));

        var read = (JavaObject)RoundTrip(call);
        Assert.Equal("org.jboss.remoting.invocation.InternalInvocation", read.ClassName);
        Assert.Equal(0x247E6A9D8A5C88E0UL, read.Class.SerialVersionUid);
        Assert.Empty(read.Class.Fields);
        Assert.Equal(new[] { "methodName", "params" }, read.Fields.Select(field => field.Name).ToArray());
        Assert.Equal("getSecondaryInvokerLocator", read.StringField("methodName"));
        Assert.True(read.Field("params").IsNull);
    }

    /// <summary>A string past the two-byte length of <c>TC_STRING</c> switches the token, not just the count.</summary>
    [Fact]
    public void LongStringSwitchesToTheLongLengthToken()
    {
        var text = new string('n', 70_000);
        var bytes = Write(w => w.WriteMessage(JavaValue.Text(text)));
        Assert.Equal(JavaTypeCode.LongString, bytes[8]);

        var read = RoundTrip(JavaValue.Text(text));
        Assert.Equal(text, Assert.IsType<JavaString>(read).Value);
    }

    /// <summary>Names travel modified UTF-8, which is not quite UTF-8.</summary>
    [Fact]
    public void TableNamesSurviveModifiedUtf8()
    {
        // Java writes U+0000 as the two bytes C0 80 and never as a bare zero, so a name with a zero in
        // it has to come back as one character - and the em dash and the crab are the three-byte form.
        var name = "Bracke 3\0 — 🦀";
        var bytes = Write(w => w.WriteMessage(JavaValue.Text(name)));
        Assert.True(IndexOf(bytes, new byte[] { 0xC0, 0x80 }, 0) > 0);
        Assert.Equal(name, Assert.IsType<JavaString>(RoundTrip(JavaValue.Text(name))).Value);
    }

    // ---- writer refusals -------------------------------------------------

    /// <summary>The field-name typo that would otherwise cost a day: a value no field of that class is named for.</summary>
    [Fact]
    public void UndeclaredFieldIsRefusedBeforeItReachesAServerThatWouldIgnoreIt()
    {
        var call = JavaObject.WithDefaults(XmageClasses.NameBasedInvocation)
            .SetField("methoName", JavaValue.Text("connectUser"));

        var error = Assert.Throws<JavaStreamException>(() => Write(w => w.WriteMessage(call)));
        Assert.Contains("declares no field 'methoName'", error.Message, StringComparison.Ordinal);
    }

    /// <summary>A field whose type does not match its descriptor is refused, because Java's would reinterpret the bytes.</summary>
    [Fact]
    public void FieldOfTheWrongTypeIsRefused()
    {
        var version = JavaObject.WithDefaults(XmageClasses.MageVersion).SetField("major", JavaValue.Long(1));
        var error = Assert.Throws<JavaStreamException>(() => Write(w => w.WriteMessage(version)));
        Assert.Contains("cannot hold a Int64", error.Message, StringComparison.Ordinal);

        var text = JavaObject.WithDefaults(XmageClasses.MageVersion).SetField("major", JavaValue.Text("1"));
        Assert.Contains("cannot hold a String",
            Assert.Throws<JavaStreamException>(() => Write(w => w.WriteMessage(text))).Message,
            StringComparison.Ordinal);
    }

    /// <summary>A missing field is refused rather than guessed at, since the writer cannot emit a field it does not have.</summary>
    [Fact]
    public void MissingDeclaredFieldIsRefusedWithTheWayToFixIt()
    {
        var response = new JavaObject(XmageClasses.InvocationResponse);
        var error = Assert.Throws<JavaStreamException>(() => Write(w => w.WriteMessage(response)));
        Assert.Contains("JavaObject.WithDefaults", error.Message, StringComparison.Ordinal);
    }

    /// <summary>Custom payload on a class with no <c>writeObject</c> would be dropped on the floor, so it is refused.</summary>
    [Fact]
    public void CustomPayloadOnAClassWithoutWriteObjectIsRefused()
    {
        var request = JavaObject.WithDefaults(XmageClasses.InvocationRequest)
            .AddCustom(JavaValue.Block(new byte[] { 1, 2, 3 }));
        Assert.Contains("has no writeObject",
            Assert.Throws<JavaStreamException>(() => Write(w => w.WriteMessage(request))).Message,
            StringComparison.Ordinal);
    }

    /// <summary>
    /// What the reader produces is what the writer accepts: a decoded server object can be sent on
    /// again without being rebuilt, which is what the bridge will do when it forwards a call.
    /// </summary>
    [Fact]
    public void AValueReadFromTheServerCanBeWrittenBackWithoutBeingRebuilt()
    {
        var state = XmageCapture.ObjectsOf("wire_server_005718_1_p17171.bin")[6]
            .AsObject().Field("result").AsObject();
        var version = state.Field("version").AsObject();

        var round = (JavaObject)RoundTrip(version);
        Assert.Equal(version.ClassName, round.ClassName);
        Assert.Equal(version.StringField("buildTime"), round.StringField("buildTime"));
        Assert.Equal((int)version.IntegerField("release"), (int)round.IntegerField("release"));
        Assert.Equal(version.Class.SerialVersionUid, round.Class.SerialVersionUid);
    }

    // ---- helpers ---------------------------------------------------------

    /// <summary>Writes the stream header plus whatever the body writes, and hands back the bytes.</summary>
    private static byte[] Write(Action<JavaStreamWriter> body)
    {
        var buffer = new MemoryStream();
        var writer = new JavaStreamWriter(buffer);
        writer.WriteStreamHeader();
        body(writer);
        return buffer.ToArray();
    }

    /// <summary>Writes one message and reads it back, asserting the stream held nothing else.</summary>
    private static JavaValue RoundTrip(JavaValue value, bool share = false)
    {
        var bytes = Write(writer =>
        {
            writer.ShareReferences = share;
            writer.WriteMessage(value);
        });
        var reader = new JavaStreamReader(new MemoryStream(bytes));
        Assert.True(reader.TryReadObject(out var read));
        Assert.False(reader.TryReadObject(out var extra));
        Assert.Null(extra);
        return read!;
    }

    /// <summary>A <c>roomGetAllTables</c> call: enough of a real message to be worth writing twice.</summary>
    private static JavaValue LobbySnapshotCall()
    {
        var room = JavaObject.WithDefaults(XmageClasses.Uuid)
            .SetField("mostSigBits", JavaValue.Long(7_648_219_784_156_299_337L))
            .SetField("leastSigBits", JavaValue.Long(-6_757_830_144_080_901_123L));
        var invocation = JavaObject.WithDefaults(XmageClasses.NameBasedInvocation)
            .SetField("methodName", JavaValue.Text("roomGetAllTables"))
            .SetField("params", new JavaObjectArray(XmageClasses.ObjectArray, new JavaValue[] { room }))
            .SetField("sig", new JavaObjectArray(XmageClasses.StringArray, new JavaValue[] { JavaValue.Text("java.util.UUID") }));
        return JavaObject.WithDefaults(XmageClasses.InvocationRequest)
            .SetField("arg", invocation)
            .SetField("sessionId", JavaValue.Text("1f46c16d-e90f-4eb4-8663-615e59c6e0ac"));
    }

    /// <summary>A <c>java.util.HashMap</c> the way the capture writes one: two declared fields, the two counts in block data, then the entries.</summary>
    private static JavaObject HashMap(params (string Key, JavaValue Value)[] entries)
    {
        var map = JavaObject.WithDefaults(XmageClasses.HashMap)
            .SetField("loadFactor", JavaValue.Float(0.75f))
            .SetField("threshold", JavaValue.Int(12));
        map.AddCustom(JavaValue.Block(Be(16).Concat(Be(entries.Length)).ToArray()));
        foreach (var (key, value) in entries)
        {
            map.AddCustom(JavaValue.Text(key));
            map.AddCustom(value);
        }

        return map;
    }

    /// <summary>A <c>java.util.ArrayList</c> the way the capture writes one: the size declared, the size again in block data, then the elements.</summary>
    private static JavaObject ArrayList(params JavaValue[] items)
    {
        var list = JavaObject.WithDefaults(XmageClasses.ArrayList).SetField("size", JavaValue.Int(items.Length));
        list.AddCustom(JavaValue.Block(Be(items.Length)));
        foreach (var item in items) list.AddCustom(item);
        return list;
    }

    private static byte[] Be(int value)
        => new[] { (byte)(value >> 24), (byte)(value >> 16), (byte)(value >> 8), (byte)value };

    private static int IndexOf(byte[] haystack, byte[] needle, int from)
    {
        for (var index = from; index <= haystack.Length - needle.Length; index++)
        {
            var found = true;
            for (var offset = 0; offset < needle.Length; offset++)
            {
                if (haystack[index + offset] != needle[offset])
                {
                    found = false;
                    break;
                }
            }

            if (found) return index;
        }

        return -1;
    }
}
