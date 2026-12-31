using System.Buffers.Binary;
using System.Text;

namespace TCGEngine.XMage;

/// <summary>Why a Java stream was refused. Split so a caller can tell its own bug from the network's.</summary>
public enum JavaStreamFailure
{
    /// The bytes are not a stream this reader can make sense of: a wrong token, a handle that was
    /// never assigned, a field of the wrong kind.
    Corrupt,

    /// The stream ended in the middle of a value. Normal on a socket that was closed or a capture
    /// file that stops mid-message; it is still an error to a caller that asked for a whole object.
    Truncated,

    /// A guard limit was reached. This is the refusal a hostile or confused peer is supposed to hit,
    /// so it says so in its own category: nothing was wrong with the shape, only with the size.
    LimitExceeded,

    /// A shape that is legal Java but outside the subset XMage uses (an <c>Externalizable</c>
    /// class, <c>TC_EXCEPTION</c>, an array class that is neither primitives nor references).
    Unsupported,
}

/// <summary>
/// The one exception this codec throws. It carries the byte position where possible, because the
/// only way to work out what a foreign server actually sent is to look at the bytes around the
/// refusal.
/// </summary>
public sealed class JavaStreamException : Exception
{
    public JavaStreamException(string message, JavaStreamFailure failure = JavaStreamFailure.Corrupt)
        : base(message)
    {
        Failure = failure;
    }

    public JavaStreamException(string message, Exception inner, JavaStreamFailure failure = JavaStreamFailure.Corrupt)
        : base(message, inner)
    {
        Failure = failure;
    }

    public JavaStreamFailure Failure { get; }
}

/// <summary>
/// The guards a reader runs with.
///
/// WHY LIMITS AT ALL, WHEN THE REFERENCE CLIENT HAD THEM TOO. Every one of these is reachable from
/// bytes alone: a length field in Java serialization is a plain 32-bit int, and a deserializer that
/// trusts it allocates what a peer asks for. XMage's servers are public, and the bridge connects to
/// whichever one a player types, so these are not theoretical. Each limit is below the point where
/// the allocation it prevents would hurt, and above the largest honest message - the biggest thing
/// this server is known to send is a lobby with every card name in it.
/// </summary>
/// <list type="table">
/// <item><term><c>MaxBytes</c></term><description>
/// Bytes of one message. The reference used 4 MiB
/// (<c>scratch/xmage-bridge/xmage-rust/src/java.rs</c>, <c>MAX_BYTES</c>), which is above the
/// 29 KiB lobby snapshot in <c>tests/fixtures/xmage/2026-12-11-beta/wire_server_005718_1_p17171.bin</c>
/// and below what is worth holding for one reply. Reset at every message, because JBoss Remoting
/// starts each message as its own unit (see <c>TryReadFrame</c>).
/// </description></item>
/// <item><term><c>MaxObjectElements</c></term><description>
/// Elements of one array of objects, or entries of one map. The reference used 32 768
/// (<c>MAX_ITEMS</c>). It is an element count, not a size: 32 768 references are 128 KiB at most,
/// so this bound is about a message that claims a list it cannot pay for.
/// </description></item>
/// <item><term><c>MaxElements</c></term><description>
/// Items one class's custom payload may hold. The reference used 1 048 576 (<c>MAX_ELEMENTS</c>): a
/// <c>HashSet</c> of every card name XMage knows is legal and large, so this only stops a loop that
/// never ends.
/// </description></item>
/// <item><term><c>MaxHandles</c></term><description>
/// Handles between two stream resets. The reference used 1 048 576 (<c>MAX_HANDLES</c>) and said
/// why: one message may hold every card name XMage knows (a "choose a card name" choice carries
/// some 32 000 of them), each with its own handle.
/// </description></item>
/// <item><term><c>MaxDepth</c></term><description>
/// How deep values may nest. The reference used 48 (<c>MAX_DEPTH</c>). Real XMage objects nest a
/// handful deep - an <c>InvocationResponse</c> carrying a <c>ServerState</c> carrying lists of views
/// - and 48 is far above that, while a hostile 100 000-deep chain is stopped before it can cost a
/// stack.
/// </description></item>
/// <item><term><c>MaxNameBytes</c></term><description>
/// Field-name bytes copied into objects since the last reset. The reference used 128 MiB
/// (<c>MAX_NAME_BYTES</c>) and the reason is worth repeating: every object copies its class's field
/// names into itself, so one class with a 64 KiB field name used by 30 000 small objects would turn
/// a 4 MiB message into 2 GiB of strings. The count resets with the handles, because that is when
/// the objects built from those names become unreachable.
/// </description></item>
/// <item><term><c>MaxClassFields</c></term><description>
/// Fields one class descriptor may declare. The reference used 512. The widest class in
/// <c>tests/fixtures/xmage/xmage-java-classes.txt</c> declares 29
/// (<c>mage.game.match.MatchOptions</c>), the next 24 (<c>mage.players.net.UserData</c>), so this is
/// a sanity bound on a count read from a header, not a guess about what real classes need.
/// </description></item>
/// </list>
public sealed class JavaStreamLimits
{
    public JavaStreamLimits(
        int maxBytes = 4 * 1024 * 1024,
        int maxObjectElements = 32_768,
        int maxElements = 1 << 20,
        int maxHandles = 1 << 20,
        int maxDepth = 48,
        long maxNameBytes = 128L * 1024 * 1024,
        int maxClassFields = 512)
    {
        MaxBytes = maxBytes;
        MaxObjectElements = maxObjectElements;
        MaxElements = maxElements;
        MaxHandles = maxHandles;
        MaxDepth = maxDepth;
        MaxNameBytes = maxNameBytes;
        MaxClassFields = maxClassFields;
    }

    public int MaxBytes { get; }

    public int MaxObjectElements { get; }

    public int MaxElements { get; }

    public int MaxHandles { get; }

    public int MaxDepth { get; }

    public long MaxNameBytes { get; }

    public int MaxClassFields { get; }

    /// <summary>The limits a reader or writer runs with unless the caller says otherwise.</summary>
    public static JavaStreamLimits Default { get; } = new();
}

/// <summary>What one step at message level produced: the remoting's own bytes, or one Java object.</summary>
public enum JavaStreamFrameKind
{
    /// Nothing is left to read.
    EndOfStream,

    /// Block data the remoting layer wrote between messages. The first byte of a message is always
    /// one of these: the JBoss Remoting protocol version, 22.
    Framing,

    /// One Java object.
    Object,
}

/// <summary>
/// One frame of a stream. Kept explicit instead of silently skipping the framing, because the
/// remoting layer does put meaning in those bytes: the version byte opens every message, and the
/// server ends the invoker socket with a two-byte chunk <c>FE FE</c> that is not a Java object at
/// all (offset 29063 of <c>wire_server_005718_1_p17171.bin</c>).
/// </summary>
public readonly struct JavaStreamFrame
{
    internal JavaStreamFrame(JavaStreamFrameKind kind, byte[]? framing, JavaValue? value)
    {
        Kind = kind;
        Framing = framing;
        Value = value;
    }

    public JavaStreamFrameKind Kind { get; }

    /// <summary>The bytes of a block-data chunk, when <see cref="Kind"/> is <see cref="JavaStreamFrameKind.Framing"/>.</summary>
    public byte[]? Framing { get; }

    /// <summary>The object, when <see cref="Kind"/> is <see cref="JavaStreamFrameKind.Object"/>.</summary>
    public JavaValue? Value { get; }

    /// <summary>The single byte of a one-byte framing chunk: the remoting version, usually 22.</summary>
    public byte? TransportByte => Framing is { Length: 1 } ? Framing[0] : null;
}

/// <summary>
/// Reads the Java serialization subset XMage's server speaks, from one stream.
///
/// WHAT "SUBSET" MEANS HERE. Serialization is a format with a decade of optional corners. This
/// reader covers the corners the real bytes use - class descriptors with their inherited fields,
/// strings, primitives, arrays of both, enums, back-references, stream resets, block data, and the
/// custom payload of classes like <c>HashMap</c> and <c>ArrayList</c> - and refuses the rest loudly.
/// Ported from <c>scratch/xmage-bridge/xmage-rust/src/java.rs</c> (MIT, attribution kept in
/// <c>TCGEngine.XMage.csproj</c>).
///
/// THE TRAP THIS READER IS BUILT AROUND. Java does not write an object as one neat record. A class
/// whose own <c>writeObject</c> exists writes its declared fields raw, then a run of block data,
/// then objects, then more block data, then <c>TC_ENDBLOCKDATA</c> - so block-data headers appear
/// *inside* what looks like one object, and their number depends on how the writer's 255-byte buffer
/// happened to fill. Evidence in <c>tests/fixtures/xmage/2026-12-11-beta/wire_server_005718_1_p17171.bin</c>
/// around offset 172: a <c>java.util.HashMap</c> is written as its class descriptor, then the raw
/// declared fields <c>loadFactor</c> (0.75f) and <c>threshold</c>, then <c>77 08</c> followed by
/// capacity 16 and size 0, then <c>78</c>. Treating that <c>77 08</c> as a field value, or as
/// corruption, is what breaks a naive reader. So block data is read as a value in its own right
/// (<see cref="JavaBlockData"/>) and the collection helpers on <see cref="JavaObject"/> pick the
/// content back out of it.
///
/// ONE STREAM, MANY MESSAGES. JBoss Remoting keeps a single Java stream open for the whole session
/// and separates messages with a block-data version byte and a <c>TC_RESET</c>, which clears the
/// handle table - so a handle is only valid inside one message, and a reader that never resets would
/// resolve later messages against earlier objects.
/// Evidence: <c>wire_client_005718_1_p17171.bin</c> opens every one of its 12 messages with
/// <c>77 01 16 79</c>.
/// </summary>
public sealed class JavaStreamReader
{
    /// <summary>A handle whose value is still being read: the target of a cycle.</summary>
    private static readonly object Pending = new();

    private readonly Stream _input;
    private readonly JavaStreamLimits _limits;
    private readonly List<(SlotKind Kind, object? Value)> _handles = new();

    private long _budget;
    private long _nameBytes;
    private int _leftoverBlockBytes;
    private long _position;

    /// <summary>Reads from <paramref name="input"/>, consuming and checking the four-byte stream header.</summary>
    public JavaStreamReader(Stream input, JavaStreamLimits? limits = null)
    {
        _input = input;
        _limits = limits ?? JavaStreamLimits.Default;
        _budget = _limits.MaxBytes;
        var header = Bytes(4);
        if (header[0] != 0xAC || header[1] != 0xED || header[2] != 0x00 || header[3] != 0x05)
        {
            throw new JavaStreamException(
                $"not a Java serialization stream: header was {header[0]:X2} {header[1]:X2} {header[2]:X2} {header[3]:X2}, expected AC ED 00 05");
        }
    }

    private enum SlotKind { Pending, Value, Class }

    /// <summary>How many bytes of the stream have been read.</summary>
    public long BytesRead => _position;

    /// <summary>Handles assigned since the last stream reset, which is what a <c>TC_REFERENCE</c> counts into.</summary>
    public int HandleCount => _handles.Count;

    /// <summary>
    /// The JBoss Remoting framing byte that opens the next message.
    ///
    /// Reads (and consumes) block-data chunks until one has a byte to give, and consumes stream
    /// resets on the way. If a chunk holds more than the one byte taken here, the rest is kept and
    /// <see cref="ReadObject"/> refuses to read on past it - the reference reader had the same
    /// invariant, and it is what turns a server that suddenly frames differently into an error
    /// instead of a silently wrong object.
    /// </summary>
    public byte ReadTransportByte()
    {
        _budget = _limits.MaxBytes;
        while (true)
        {
            if (_leftoverBlockBytes > 0)
            {
                _leftoverBlockBytes--;
                return Byte();
            }

            var token = Byte();
            switch (token)
            {
                case JavaTypeCode.BlockData:
                    // TC_BLOCKDATA counts its bytes in one byte, TC_BLOCKDATALONG in four. Reading
                    // the short form as a long would eat the version byte it is about to return and
                    // read three bytes of the next message as a length.
                    _leftoverBlockBytes = Byte();
                    break;
                case JavaTypeCode.BlockDataLong:
                    _leftoverBlockBytes = Length(_limits.MaxBytes);
                    break;
                case JavaTypeCode.Reset:
                    Reset();
                    break;
                default:
                    throw new JavaStreamException(
                        $"expected remoting framing before an object, found Java token {token:X2} at offset {_position - 1}");
            }
        }
    }

    /// <summary>
    /// One object, the strict form: nothing may be left over from the framing block, and leading
    /// stream resets are consumed (clearing the handles) before the object is read.
    /// </summary>
    public JavaValue ReadObject()
    {
        if (_leftoverBlockBytes != 0)
        {
            throw new JavaStreamException(
                $"{_leftoverBlockBytes} bytes are left in a remoting block before the next object; "
                + "read them with ReadTransportByte, or replay the stream with TryReadFrame");
        }

        _budget = _limits.MaxBytes;
        var token = Byte();
        while (token == JavaTypeCode.Reset)
        {
            Reset();
            token = Byte();
        }

        return Value(token, 0);
    }

    /// <summary>
    /// The next frame of the stream, or <see cref="JavaStreamFrameKind.EndOfStream"/> once it is
    /// exhausted. This is the form for replaying a capture: it walks past framing and resets and
    /// never mistakes one for an object.
    /// </summary>
    public bool TryReadFrame(out JavaStreamFrame frame)
    {
        while (true)
        {
            if (_leftoverBlockBytes > 0)
            {
                var rest = Bytes(_leftoverBlockBytes);
                _leftoverBlockBytes = 0;
                frame = new JavaStreamFrame(JavaStreamFrameKind.Framing, rest, null);
                return true;
            }

            _budget = _limits.MaxBytes;
            int token;
            try
            {
                token = Byte();
            }
            catch (JavaStreamException error) when (error.Failure == JavaStreamFailure.Truncated)
            {
                frame = new JavaStreamFrame(JavaStreamFrameKind.EndOfStream, null, null);
                return false;
            }

            switch (token)
            {
                case JavaTypeCode.BlockData:
                case JavaTypeCode.BlockDataLong:
                {
                    var length = token == JavaTypeCode.BlockData ? Byte() : Length(_limits.MaxBytes);
                    frame = new JavaStreamFrame(JavaStreamFrameKind.Framing, Bytes(length), null);
                    return true;
                }

                case JavaTypeCode.Reset:
                    Reset();
                    continue;

                default:
                    frame = new JavaStreamFrame(JavaStreamFrameKind.Object, null, Value((byte)token, 0));
                    return true;
            }
        }
    }

    /// <summary>
    /// The next object, skipping whatever framing and resets lie in front of it, or false at the end
    /// of the stream. Framing is not surfaced here; use <see cref="TryReadFrame"/> when the bytes
    /// between messages matter.
    /// </summary>
    public bool TryReadObject(out JavaValue? value)
    {
        while (TryReadFrame(out var frame))
        {
            if (frame.Kind != JavaStreamFrameKind.Object) continue;
            value = frame.Value;
            return true;
        }

        value = null;
        return false;
    }

    /// <summary>A stream reset: the handles and the name budget start again.</summary>
    public void ResetStream() => Reset();

    private void Reset()
    {
        _handles.Clear();
        _nameBytes = 0;
    }

    // ---- values ---------------------------------------------------------

    private JavaValue Value(byte token, int depth)
    {
        if (depth > _limits.MaxDepth)
        {
            throw Limit($"Java values nest deeper than {_limits.MaxDepth} levels at offset {_position}");
        }

        switch (token)
        {
            case JavaTypeCode.Null:
                return JavaValue.Null;

            case JavaTypeCode.Reference:
            {
                var index = Reference();
                var (kind, target) = _handles[index];
                return kind switch
                {
                    SlotKind.Value => (JavaValue)target!,
                    // The reference names the object that is still being read: a cycle. Report it as
                    // opaque rather than recursing forever, and let the caller decide what to do with
                    // a value it cannot reach.
                    SlotKind.Pending => JavaValue.Opaque,
                    _ => throw new JavaStreamException(
                        $"handle {index} is a class descriptor where an object was referenced, at offset {_position}"),
                };
            }

            case JavaTypeCode.Object:
            {
                var cls = Class(depth) ?? throw new JavaStreamException($"object without a class at offset {_position}");
                var index = Reserve();
                var fields = new List<JavaField>();
                var custom = new List<JavaValue>();
                ReadFields(cls, fields, custom, depth + 1);
                return Save(index, new JavaObject(cls, fields, custom));
            }

            case JavaTypeCode.String:
            case JavaTypeCode.LongString:
            {
                var index = Reserve();
                // A long string's length is a signed 64-bit count; the four-byte reader would take
                // half of it and read the string's own first bytes as the rest of the object.
                var length = token == JavaTypeCode.String ? UInt16() : LongLength();
                return Save(index, new JavaString(JavaModifiedUtf8.Decode(Bytes(unchecked((int)length)))));
            }

            case JavaTypeCode.Array:
            {
                var cls = Class(depth) ?? throw new JavaStreamException($"array without a class at offset {_position}");
                var index = Reserve();
                var element = cls.ArrayElementCode
                    ?? throw new JavaStreamException($"array class '{cls.Name}' has no element type");
                JavaValue array = element switch
                {
                    JavaFieldType.Byte => new JavaBytes(Bytes((int)Length(_limits.MaxBytes))),
                    JavaFieldType.Object or JavaFieldType.Array => ReadObjectArray(cls, depth + 1),
                    _ => ReadPrimitiveArray(cls, element, depth),
                };
                return Save(index, array);
            }

            case JavaTypeCode.Class:
            {
                // A class object as a value. The descriptor is read (it takes a handle, which later
                // references count against) and then dropped: nothing in XMage's subset carries one.
                _ = Class(depth) ?? throw new JavaStreamException($"class value without a descriptor at offset {_position}");
                return Save(Reserve(), JavaValue.Opaque);
            }

            case JavaTypeCode.BlockData:
            case JavaTypeCode.BlockDataLong:
            {
                var length = token == JavaTypeCode.BlockData ? Byte() : Length(_limits.MaxBytes);
                return new JavaBlockData(Bytes(length));
            }

            case JavaTypeCode.Enum:
            {
                var cls = Class(depth) ?? throw new JavaStreamException($"enum without a class at offset {_position}");
                // The constant takes its handle before its name string is read, and the capture says
                // so: XMage shares one enum constant across the objects that mention it, 19 of the 22
                // tables in wire_server_005718_1_p17171.bin carry their tableState as a TC_REFERENCE,
                // and only this numbering resolves all 22 of them to an enum instead of to the name
                // string that happens to sit next to it.
                var index = Reserve();
                var name = Value(Byte(), depth + 1).AsText();
                return Save(index, new JavaEnum(cls, name));
            }

            default:
                throw new JavaStreamException(
                    $"unsupported Java serialization token {token:X2} at offset {_position - 1}",
                    JavaStreamFailure.Unsupported);
        }
    }

    private JavaValue ReadObjectArray(JavaClassDesc cls, int depth)
    {
        var length = (int)Length(_limits.MaxObjectElements);
        var items = new List<JavaValue>(length);
        for (var index = 0; index < length; index++) items.Add(Value(Byte(), depth + 1));
        return new JavaObjectArray(cls, items);
    }

    private JavaValue ReadPrimitiveArray(JavaClassDesc cls, char element, int depth)
    {
        var width = JavaFieldType.WidthOf(element);
        var length = (int)Length(_limits.MaxObjectElements);
        // Check the bytes before allocating from the count: this is the single place in the format
        // where four attacker-controlled bytes become an allocation, and the reference reader got it
        // right by draining the bytes first (java.rs, the b'Z'|b'C'|… arm).
        var bytes = Bytes(checked(length * width));
        var values = new long[length];
        for (var index = 0; index < length; index++)
        {
            // Java writes big-endian; BitConverter reads in the host's order, which on x86 is the
            // other way round - 16777216 where the stream said 1.
            values[index] = width switch
            {
                1 => bytes[index],
                2 => BinaryPrimitives.ReadUInt16BigEndian(bytes.AsSpan(index * 2)),
                4 => BinaryPrimitives.ReadInt32BigEndian(bytes.AsSpan(index * 4)),
                _ => BinaryPrimitives.ReadInt64BigEndian(bytes.AsSpan(index * 8)),
            };
        }

        var kind = JavaFieldType.KindOf(element)
            ?? throw new JavaStreamException($"array class '{cls.Name}' is neither primitives nor references",
                JavaStreamFailure.Unsupported);
        return new JavaPrimitiveArray(cls, kind, values);
    }

    /// <summary>
    /// A class descriptor, or null for <c>TC_NULL</c> (no class), or the one a <c>TC_REFERENCE</c>
    /// names. Field values are read by the reader of an object, not here: this only builds the
    /// layout, including the superclass's layout, which is where an inherited field's value comes
    /// from.
    /// </summary>
    private JavaClassDesc? Class(int depth)
    {
        if (depth > _limits.MaxDepth)
        {
            throw Limit($"Java class descriptors nest deeper than {_limits.MaxDepth} levels at offset {_position}");
        }

        var token = Byte();
        switch (token)
        {
            case JavaTypeCode.Null:
                return null;

            case JavaTypeCode.Reference:
            {
                var index = Reference();
                var (kind, target) = _handles[index];
                if (kind != SlotKind.Class)
                {
                    // "Not yet" and "never" are different faults: a slot still being read would mean a
                    // class descriptor that refers back to itself, which no Java writer produces.
                    throw new JavaStreamException(
                        $"handle {index} is {(kind == SlotKind.Pending ? "a class descriptor still being read" : "an object")} where a class descriptor was referenced, at offset {_position}");
                }

                return (JavaClassDesc)target!;
            }

            case JavaTypeCode.ClassDescriptor:
            {
                var name = Unicode();
                var uid = UInt64();
                var index = Reserve();
                var flags = Byte();
                var count = UInt16();
                if (count > _limits.MaxClassFields)
                {
                    throw Limit($"class '{name}' declares {count} fields, more than the limit {_limits.MaxClassFields}");
                }

                var fields = new List<JavaFieldDesc>(count);
                for (var field = 0; field < count; field++)
                {
                    var typeCode = (char)Byte();
                    var fieldName = Unicode();
                    string? typeName = null;
                    if (JavaFieldType.IsReference(typeCode))
                    {
                        // Java writes the field's type right here, as a string that takes a handle
                        // of its own. Reading it any other way shifts every later handle by the
                        // number of object fields seen so far, and the references in
                        // wire_server_005718_1_p17171.bin (494 of them) stop resolving.
                        typeName = Value(Byte(), depth + 1).AsText();
                    }

                    fields.Add(new JavaFieldDesc(typeCode, fieldName, typeName));
                }

                Annotations(depth);
                var superClass = Class(depth + 1);
                var cls = new JavaClassDesc(name, uid, flags, fields, superClass);
                _handles[index] = (SlotKind.Class, cls);
                return cls;
            }

            default:
                throw new JavaStreamException(
                    $"expected a class descriptor, found token {token:X2} at offset {_position - 1}");
        }
    }

    /// <summary>
    /// The fields of a class and its superclasses, outermost first, followed by the payload of every
    /// class in that chain that has its own <c>writeObject</c>.
    /// </summary>
    private void ReadFields(JavaClassDesc cls, List<JavaField> fields, List<JavaValue> custom, int depth)
    {
        if (depth > _limits.MaxDepth)
        {
            throw Limit($"a class's superclass chain is deeper than {_limits.MaxDepth} at offset {_position}");
        }

        if (cls.SuperClass is { } parent) ReadFields(parent, fields, custom, depth + 1);
        if (cls.IsExternalizable)
        {
            // An Externalizable class writes its own bytes with no field list to follow, so there is
            // nothing reliable left to read. XMage does not send one (java.rs refuses it too).
            throw new JavaStreamException(
                $"class '{cls.Name}' is Externalizable, which this reader does not support",
                JavaStreamFailure.Unsupported);
        }

        foreach (var field in cls.Fields)
        {
            JavaValue value;
            if (field.IsReference)
            {
                value = Value(Byte(), depth + 1);
            }
            else
            {
                // Raw, with no block-data header in front of it: Java writes declared fields with its
                // block-data mode switched off precisely so a fixed-layout field needs no framing.
                value = JavaFieldType.KindOf(field.TypeCode) switch
                {
                    JavaKind.Boolean => JavaValue.Bool(Byte() != 0),
                    JavaKind.Byte => new JavaInteger(JavaKind.Byte, unchecked((sbyte)Byte())),
                    JavaKind.Char => new JavaInteger(JavaKind.Char, UInt16()),
                    JavaKind.Short => new JavaInteger(JavaKind.Short, unchecked((short)UInt16())),
                    JavaKind.Int32 => new JavaInteger(JavaKind.Int32, Int32()),
                    JavaKind.Int64 => new JavaInteger(JavaKind.Int64, Int64()),
                    JavaKind.Single => JavaReal.FromBits(JavaKind.Single, (uint)Int32()),
                    JavaKind.Double => JavaReal.FromBits(JavaKind.Double, Int64()),
                    _ => throw new JavaStreamException($"field '{field.Name}' of '{cls.Name}' has type code '{field.TypeCode}'"),
                };
            }

            _nameBytes += field.Name.Length;
            if (_nameBytes > _limits.MaxNameBytes)
            {
                throw Limit($"field names copied since the last stream reset pass {_limits.MaxNameBytes} bytes");
            }

            fields.Add(new JavaField(field.Name, value));
        }

        if (cls.HasWriteObject) custom.AddRange(Annotations(depth));
    }

    /// <summary>
    /// A run of values ending at <c>TC_ENDBLOCKDATA</c>: the custom payload of a class with
    /// <c>writeObject</c>, and also the (empty) class annotation Java leaves between a class
    /// descriptor's field list and its superclass.
    /// </summary>
    private List<JavaValue> Annotations(int depth)
    {
        var values = new List<JavaValue>();
        while (true)
        {
            var token = Byte();
            if (token == JavaTypeCode.EndBlockData) return values;
            if (values.Count >= _limits.MaxElements)
            {
                throw Limit($"more than {_limits.MaxElements} items in one Java payload at offset {_position}");
            }

            values.Add(Value(token, depth + 1));
        }
    }

    // ---- handles and bytes ---------------------------------------------

    private int Reserve()
    {
        var index = _handles.Count;
        if (index >= _limits.MaxHandles)
        {
            throw Limit($"more than {_limits.MaxHandles} Java handles in one message");
        }

        _handles.Add((SlotKind.Pending, null));
        return index;
    }

    private JavaValue Save(int index, JavaValue value)
    {
        _handles[index] = (SlotKind.Value, value);
        return value;
    }

    private int Reference()
    {
        var handle = (long)UInt32();
        if (handle < JavaTypeCode.BaseHandle)
        {
            throw new JavaStreamException($"Java handle {handle:X8} is below the handle base {JavaTypeCode.BaseHandle:X8}");
        }

        var index = (int)(handle - JavaTypeCode.BaseHandle);
        if (index >= _handles.Count)
        {
            throw new JavaStreamException(
                $"Java handle {handle:X8} names an object that was never read ({_handles.Count} assigned)");
        }

        return index;
    }

    /// <summary>A length bounded by the byte budget, read as the eight-byte count Java uses for long strings.</summary>
    private int LongLength()
    {
        var length = Int64();
        if (length < 0 || length > _limits.MaxBytes)
        {
            throw Limit($"a Java length of {length} exceeds the limit {_limits.MaxBytes} at offset {_position - 8}");
        }

        return (int)length;
    }

    private int Length(long bound)
    {
        var length = UInt32();
        if (length > bound)
        {
            throw Limit($"a Java length of {length} exceeds the limit {bound} at offset {_position - 4}");
        }

        return (int)length;
    }

    private JavaStreamException Limit(string message) => new(message, JavaStreamFailure.LimitExceeded);

    private byte[] Bytes(int length)
    {
        Spend(length);
        var buffer = new byte[length];
        try
        {
            _input.ReadExactly(buffer);
        }
        catch (EndOfStreamException error)
        {
            throw new JavaStreamException(
                $"the stream ended {length} bytes before offset {_position + length}", error, JavaStreamFailure.Truncated);
        }

        _position += length;
        return buffer;
    }

    private void Spend(int count)
    {
        if (count > _budget)
        {
            throw Limit($"one Java message would read more than {_limits.MaxBytes} bytes at offset {_position}");
        }

        _budget -= count;
    }

    private byte Byte() => Bytes(1)[0];

    private ushort UInt16() => (ushort)((Byte() << 8) | Byte());

    private int Int32() => unchecked((int)UInt32());

    private uint UInt32()
    {
        var bytes = Bytes(4);
        return ((uint)bytes[0] << 24) | ((uint)bytes[1] << 16) | ((uint)bytes[2] << 8) | bytes[3];
    }

    private long Int64()
    {
        var bytes = Bytes(8);
        long value = 0;
        for (var index = 0; index < 8; index++) value = (value << 8) | bytes[index];
        return value;
    }

    private ulong UInt64()
    {
        var bytes = Bytes(8);
        ulong value = 0;
        for (var index = 0; index < 8; index++) value = (value << 8) | bytes[index];
        return value;
    }

    /// <summary>A modified-UTF-8 string, as Java's <c>writeUTF</c> wrote it: two-byte length, then the bytes.</summary>
    private string Unicode()
    {
        var length = UInt16();
        return JavaModifiedUtf8.Decode(Bytes(length));
    }
}

/// <summary>
/// Java's modified UTF-8, the encoding every name and string in a Java stream uses.
/// It differs from UTF-8 in two ways that matter: U+0000 is written as the two bytes
/// <c>C0 80</c> (a bare zero byte never appears), and a surrogate pair is written as its two
/// code units, three bytes each - so a Java string can hold a lone surrogate, which C# allows but
/// strict UTF-8 forbids. Both directions are written here rather than borrowed, because
/// <see cref="Encoding.UTF8"/> would refuse or "fix" either case instead of reproducing bytes.
/// </summary>
internal static class JavaModifiedUtf8
{
    /// <summary>Decodes bytes Java produced with <c>writeUTF</c>. Lone surrogates become U+FFFD.</summary>
    public static string Decode(byte[] bytes)
    {
        var units = new char[bytes.Length];
        var count = 0;
        var index = 0;
        while (index < bytes.Length)
        {
            var first = bytes[index++];
            switch (first)
            {
                case >= 0x01 and <= 0x7F:
                    units[count++] = (char)first;
                    break;

                case >= 0xC0 and <= 0xDF:
                {
                    var second = Continuation(bytes, ref index);
                    var unit = (char)(((first & 0x1F) << 6) | second);
                    if (unit != 0 && unit < 0x80) throw new JavaStreamException("modified UTF-8 uses an overlong form");
                    units[count++] = unit;
                    break;
                }

                case >= 0xE0 and <= 0xEF:
                {
                    var second = Continuation(bytes, ref index);
                    var third = Continuation(bytes, ref index);
                    var unit = (char)(((first & 0x0F) << 12) | (second << 6) | third);
                    if (unit < 0x800) throw new JavaStreamException("modified UTF-8 uses an overlong form");
                    units[count++] = unit;
                    break;
                }

                default:
                    throw new JavaStreamException($"modified UTF-8 byte {first:X2} is not a valid lead byte");
            }
        }

        return new string(units, 0, count);
    }

    /// <summary>Appends the <c>writeUTF</c> bytes of a string, without its length prefix.</summary>
    public static void Encode(StringBuilder output, string value)
    {
        foreach (var unit in value)
        {
            switch (unit)
            {
                case >= (char)0x01 and <= (char)0x7F:
                    output.Append((char)unit);
                    break;

                case <= (char)0x7FF:
                    output.Append((char)(0xC0 | (unit >> 6)));
                    output.Append((char)(0x80 | (unit & 0x3F)));
                    break;

                default:
                    output.Append((char)(0xE0 | (unit >> 12)));
                    output.Append((char)(0x80 | ((unit >> 6) & 0x3F)));
                    output.Append((char)(0x80 | (unit & 0x3F)));
                    break;
            }
        }
    }

    /// <summary>How many bytes <see cref="Encode"/> would produce, needed before the length prefix.</summary>
    public static int EncodedLength(string value)
    {
        var length = 0;
        foreach (var unit in value)
        {
            length += unit switch
            {
                >= (char)0x01 and <= (char)0x7F => 1,
                <= (char)0x7FF => 2,
                _ => 3,
            };
        }

        return length;
    }

    private static int Continuation(byte[] bytes, ref int index)
    {
        if (index >= bytes.Length) throw new JavaStreamException("modified UTF-8 ends mid character", JavaStreamFailure.Truncated);
        var next = bytes[index++];
        if ((next & 0xC0) != 0x80) throw new JavaStreamException($"modified UTF-8 continuation byte {next:X2} is not 10xxxxxx");
        return next & 0x3F;
    }
}
