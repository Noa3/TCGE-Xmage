using System.Text;

namespace TCGEngine.XMage;

/// <summary>
/// Writes the Java serialization subset the XMage server expects, into one stream.
///
/// WHAT IT IS FOR. A call to XMage is a Java object graph - an <c>InvocationRequest</c> carrying a
/// <c>NameBasedInvocation</c> carrying the method's parameters - and the server matches it against
/// the classes on its own side by name, serialization UID and declared field list. So this writer
/// takes a class descriptor and a field map rather than a C# type: <c>mage.game.match.MatchOptions</c>
/// has no C# counterpart here and must not need one, and the descriptor it needs
/// (<see cref="XmageClasses.MatchOptions"/>: UID <c>a52b0ce5e5f1cc4a</c>, 29 fields in one fixed
/// order) is copied from <c>tests/fixtures/xmage/xmage-java-classes.txt</c> and checked against it
/// by the contract tests.
///
/// THE HANDLES, AND WHY THEY ARE OPTIONAL. Java keeps a handle table while it writes: a class
/// descriptor, a string, an object or an array takes the next slot as it is written, and a second
/// occurrence of the same value becomes <c>TC_REFERENCE</c> plus that slot instead of a copy. A
/// <c>TC_RESET</c> empties the table, and JBoss Remoting starts every message with one
/// (<c>scratch/xmage-bridge/xmage-rust/src/wire.rs:61-66</c>: "JBoss 2.2 clears serialization handles
/// at the start of every message"). This writer counts slots exactly as <see cref="JavaStreamReader"/>
/// counts them, and the capture proves that counting: 494 back-references in
/// <c>tests/fixtures/xmage/2026-12-11-beta/wire_server_005718_1_p17171.bin</c> all resolve to the
/// right kind of target under it - including the slots taken by the type name that follows every
/// reference field inside a class descriptor, which is the easy one to miss.
///
/// <see cref="ShareReferences"/> is off by default, and that is a decision rather than an omission:
/// <list type="bullet">
///   <item>the client half of the capture - the only XMage client bytes this machine has, and the
///   bytes a live server accepted - writes every descriptor and every string out in full, and
///   <c>execplan/xmage-bridge.md</c> asks that a written connect call reproduce exactly those bytes,
///   which only a reference-free writer can do;</item>
///   <item>references are the smaller, Java-native encoding and its slot numbering is now pinned to
///   the capture on every case this subset writes - including the subtle one, that an enum constant
///   takes its slot before its name string - so whoever enables it has a writer that should already
///   agree with a Java reader, and a live call is what confirms it.</item>
/// </list>
/// Either setting is deterministic: the same graph in the same order produces the same bytes.
/// </summary>
public sealed class JavaStreamWriter
{
    private readonly Stream _output;
    private readonly JavaStreamLimits _limits;

    /// <summary>Handle slots taken so far, the same count a reader would reach reading these bytes.</summary>
    private int _slots;

    /// <summary>Slot per written value, by identity - which is how Java keys its own handle table.</summary>
    private readonly Dictionary<object, int> _handles = new(ReferenceEqualityComparer.Instance);

    private long _position;

    public JavaStreamWriter(Stream output, JavaStreamLimits? limits = null)
    {
        _output = output;
        _limits = limits ?? JavaStreamLimits.Default;
    }

    /// <summary>
    /// Whether a value written a second time becomes <see cref="JavaTypeCode.Reference"/>. Off by
    /// default; see the type summary for the reasoning and what would have to be checked first.
    /// </summary>
    public bool ShareReferences { get; set; }

    /// <summary>Handle slots taken since the last reset.</summary>
    public int HandleCount => _slots;

    /// <summary>How many bytes this writer has produced.</summary>
    public long BytesWritten => _position;

    /// <summary>The JBoss Remoting protocol version, seen as <c>77 01 16</c> in both directions of the capture.</summary>
    public const byte RemotingVersion = 22;

    /// <summary>The four bytes that open a Java stream: <c>AC ED 00 05</c>.</summary>
    public void WriteStreamHeader() => Write(new byte[] { 0xAC, 0xED, 0x00, 0x05 });

    /// <summary>
    /// One JBoss Remoting message: the version byte as block data, a stream reset, then the object.
    /// That is the prefix every one of the twelve messages in the captured client stream uses, and
    /// the reset is what puts the handle table back to empty for the message that follows.
    /// </summary>
    public void WriteMessage(JavaValue value, byte remotingVersion = RemotingVersion)
    {
        WriteTransportByte(remotingVersion);
        WriteReset();
        WriteValue(value);
        _output.Flush();
    }

    /// <summary>Opens a message the way the remoting layer does: <c>77 01</c> then the version byte.</summary>
    public void WriteTransportByte(byte version) => Write(new byte[] { JavaTypeCode.BlockData, 0x01, version });

    /// <summary>
    /// A stream reset, which also empties this writer's handle table. A handle means nothing across a
    /// reset, which is exactly why the reader clears its own on the same byte.
    /// </summary>
    public void WriteReset()
    {
        WriteByte(JavaTypeCode.Reset);
        ResetHandles();
    }

    /// <summary>Empties the handle table without writing the reset byte, for a caller that framed it itself.</summary>
    public void ResetHandles()
    {
        _handles.Clear();
        _slots = 0;
    }

    /// <summary>One value: an object, a string, an array, an enum constant, a class, null, or block data.</summary>
    public void WriteValue(JavaValue value) => WriteValue(value, 0);

    /// <summary>
    /// A run of block data: <c>77 len</c> up to 255 bytes, <c>7A int32</c> beyond it.
    ///
    /// Java splits its own block data at 255 bytes; this writes one chunk and leaves the splitting to
    /// the caller, because the caller is the one who knows whether the bytes are one value (a
    /// <c>Date</c>'s milliseconds) or a sequence (the entries of a map).
    /// </summary>
    public void WriteBlockData(ReadOnlySpan<byte> bytes)
    {
        if (bytes.Length <= byte.MaxValue)
        {
            Span<byte> shortHeader = stackalloc byte[2];
            shortHeader[0] = JavaTypeCode.BlockData;
            shortHeader[1] = (byte)bytes.Length;
            Write(shortHeader);
            Write(bytes);
            return;
        }

        var header = new byte[5];
        header[0] = JavaTypeCode.BlockDataLong;
        WriteUInt32To(header, 1, (uint)bytes.Length);
        Write(header);
        Write(bytes);
    }

    /// <summary>A Java string as a value, choosing <c>TC_STRING</c> or <c>TC_LONGSTRING</c> by encoded length.</summary>
    public void WriteString(string value)
    {
        WriteValue(JavaValue.Text(value));
    }

    private void WriteValue(JavaValue value, int depth)
    {
        if (depth > _limits.MaxDepth)
        {
            throw new JavaStreamException(
                $"a Java object graph nested deeper than {_limits.MaxDepth} levels; an object that points back at itself would loop here forever",
                JavaStreamFailure.LimitExceeded);
        }

        switch (value)
        {
            case JavaNull:
                WriteByte(JavaTypeCode.Null);
                return;

            case JavaBlockData block:
                // Block data is not a value Java tracks: it has no handle, and a reader that meets it
                // where a value belongs keeps it as content (see JavaBlockData).
                WriteBlockData(block.Value);
                return;

            case JavaOpaque:
                throw new JavaStreamException(
                    "a cyclic reference read from a stream cannot be written back; replace it with a real value first",
                    JavaStreamFailure.Unsupported);

            case JavaString text:
                if (TryWriteReference(text)) return;
                WriteStringToken(text.Value);
                Assign(text);
                return;

            case JavaObject obj:
                if (TryWriteReference(obj)) return;
                WriteByte(JavaTypeCode.Object);
                WriteClassDescriptor(obj.Class);
                // The object's own slot comes before its field values, so an object can be referenced
                // from inside itself. Java depends on that, and a writer that took the slot
                // afterwards would number everything in between one too low.
                Assign(obj);
                WriteFieldValues(obj, depth + 1);
                return;

            case JavaObjectArray array:
                if (TryWriteReference(array)) return;
                WriteByte(JavaTypeCode.Array);
                WriteClassDescriptor(array.Class);
                Assign(array);
                WriteInt(array.Items.Count);
                foreach (var item in array.Items) WriteValue(item, depth + 1);
                return;

            case JavaBytes bytes:
                if (TryWriteReference(bytes)) return;
                WriteByte(JavaTypeCode.Array);
                WriteClassDescriptor(XmageClasses.ByteArray);
                Assign(bytes);
                WriteInt(bytes.Value.Length);
                Write(bytes.Value);
                return;

            case JavaPrimitiveArray numbers:
                if (TryWriteReference(numbers)) return;
                WriteByte(JavaTypeCode.Array);
                WriteClassDescriptor(numbers.Class);
                Assign(numbers);
                WriteInt(numbers.Count);
                WritePrimitiveArrayElements(numbers);
                return;

            case JavaEnum constant:
                if (TryWriteReference(constant)) return;
                WriteByte(JavaTypeCode.Enum);
                WriteClassDescriptor(constant.Class);
                // Descriptor, then the constant's slot, then the slot of its name string.
                //
                // That order is settled by the capture, not guessed. XMage shares one enum constant
                // across the objects that mention it and refers to it again by handle, and 19 of the
                // 22 tables in wire_server_005718_1_p17171.bin carry their tableState that way.
                // Numbering the name string first resolves those references against the name instead
                // of the constant, so the tables read as plain strings - no error raised, wrong
                // answer. XmageJavaStreamTests pins the difference on a table whose state has to come
                // back as an enum.
                Assign(constant);
                WriteStringToken(constant.Name);
                ReserveSlot();
                return;

            case JavaClassValue cls:
                WriteByte(JavaTypeCode.Class);
                WriteClassDescriptor(cls.Descriptor);
                Assign(cls);
                return;

            default:
                // A bare primitive is not a value in Java. It is the content of a declared field, and
                // WriteFieldValue writes it, because only the field knows its type.
                throw new JavaStreamException(
                    $"a {value.Kind} cannot stand alone in a Java stream; a primitive needs the field it belongs to",
                    JavaStreamFailure.Unsupported);
        }
    }

    /// <summary>
    /// The declared fields in Java's order - the outermost superclass's first - and then the custom
    /// payload of a class that declares one.
    /// </summary>
    private void WriteFieldValues(JavaObject obj, int depth)
    {
        var declared = new HashSet<string>(StringComparer.Ordinal);
        foreach (var field in obj.Class.AllFields)
        {
            declared.Add(field.Name);
            if (!obj.TryField(field.Name, out var value))
            {
                throw new JavaStreamException(
                    $"{obj.Class.Name} cannot be written without its field '{field.Name}'; build the object with "
                    + "JavaObject.WithDefaults to get Java's default for the fields you do not set");
            }

            WriteFieldValue(field, value, obj.Class.Name, depth);
        }

        foreach (var field in obj.Fields)
        {
            if (declared.Contains(field.Name)) continue;
            // Refusing an undeclared field is the cheap defence against the likeliest mistake in this
            // protocol: a name retyped from a table of 40-character identifiers. The server would
            // silently ignore it, and the missing value would only show up as a null three calls later.
            throw new JavaStreamException($"{obj.Class.Name} declares no field '{field.Name}', so the server would not read it");
        }

        if (obj.Class.HasWriteObject)
        {
            foreach (var item in obj.Custom) WriteValue(item, depth);
            WriteByte(JavaTypeCode.EndBlockData);
        }
        else if (obj.Custom.Count > 0)
        {
            throw new JavaStreamException(
                $"{obj.Class.Name} has no writeObject, so its custom payload would never reach the server",
                JavaStreamFailure.Unsupported);
        }
    }

    /// <summary>One field's content, encoded by the type code its class descriptor declares.</summary>
    private void WriteFieldValue(JavaFieldDesc field, JavaValue value, string className, int depth)
    {
        if (field.IsReference)
        {
            WriteValue(value, depth);
            return;
        }

        var kind = JavaFieldType.KindOf(field.TypeCode)
            ?? throw new JavaStreamException($"field '{field.Name}' of '{className}' declares type code '{field.TypeCode}'");
        if (kind == JavaKind.Boolean)
        {
            if (value is not JavaBoolean flag) throw FieldType(field, className, value);
            WriteByte((byte)(flag.Value ? 1 : 0));
            return;
        }

        if (kind is JavaKind.Single or JavaKind.Double)
        {
            // A float field carries its IEEE 754 bits, not its decimal point; converting here is the
            // only place that reinterpretation happens on the way out.
            if (value is not JavaReal number || number.Kind != kind) throw FieldType(field, className, value);
            if (kind == JavaKind.Single) WriteInt(unchecked((int)number.RawBits));
            else WriteInt64(number.RawBits);
            return;
        }

        if (value is not JavaInteger integer || integer.Kind != kind) throw FieldType(field, className, value);
        switch (kind)
        {
            case JavaKind.Byte:
                WriteByte(unchecked((byte)integer.Value));
                break;
            case JavaKind.Char:
            case JavaKind.Short:
                WriteUInt16((ushort)integer.Value);
                break;
            case JavaKind.Int32:
                WriteInt(unchecked((int)integer.Value));
                break;
            default:
                WriteInt64(integer.Value);
                break;
        }
    }

    private static JavaStreamException FieldType(JavaFieldDesc field, string className, JavaValue value)
        => new($"field '{className}.{field.Name}' declares type '{field.TypeCode}' and cannot hold a {value.Kind}");

    private void WritePrimitiveArrayElements(JavaPrimitiveArray array)
    {
        switch (array.ElementKind)
        {
            case JavaKind.Boolean:
            {
                var bytes = new byte[array.Count];
                for (var index = 0; index < array.Count; index++) bytes[index] = (byte)(array.BooleanAt(index) ? 1 : 0);
                Write(bytes);
                break;
            }

            case JavaKind.Char or JavaKind.Short:
            {
                var bytes = new byte[checked(array.Count * 2)];
                for (var index = 0; index < array.Count; index++) WriteUInt16To(bytes, index * 2, (ushort)array.RawAt(index));
                Write(bytes);
                break;
            }

            case JavaKind.Int32 or JavaKind.Single:
            {
                var bytes = new byte[checked(array.Count * 4)];
                for (var index = 0; index < array.Count; index++) WriteUInt32To(bytes, index * 4, (uint)array.RawAt(index));
                Write(bytes);
                break;
            }

            case JavaKind.Int64 or JavaKind.Double:
            {
                var bytes = new byte[checked(array.Count * 8)];
                for (var index = 0; index < array.Count; index++) WriteUInt64To(bytes, index * 8, (ulong)array.RawAt(index));
                Write(bytes);
                break;
            }

            default:
                throw new JavaStreamException($"primitive arrays of {array.ElementKind} are not written", JavaStreamFailure.Unsupported);
        }
    }

    /// <summary>
    /// A class descriptor, or a reference to one already written.
    ///
    /// The byte order and the slot order are Java's: the token, the name, the UID, the descriptor's
    /// own slot, the flags, the field table (every reference field followed by its type name, which
    /// takes a slot of its own), the empty class annotation, and then the superclass.
    /// Evidence: <c>wire_server_005718_1_p17171.bin</c> around offset 172 writes
    /// <c>java.util.HashMap</c> as exactly that and ends it <c>… 78 70</c> - class annotation over,
    /// no superclass - and writes its second map as <c>73 71 00 7E 00 05</c>, an object whose
    /// descriptor is a reference to the first one.
    /// </summary>
    private void WriteClassDescriptor(JavaClassDesc cls)
    {
        if (TryWriteReference(cls)) return;
        WriteByte(JavaTypeCode.ClassDescriptor);
        WriteUnicode(cls.Name);
        WriteInt64(unchecked((long)cls.SerialVersionUid));
        Assign(cls);
        WriteByte(cls.Flags);
        if (cls.Fields.Count > ushort.MaxValue)
        {
            throw new JavaStreamException($"{cls.Name} declares {cls.Fields.Count} fields, more than a class descriptor can count");
        }

        WriteUInt16((ushort)cls.Fields.Count);
        foreach (var field in cls.Fields)
        {
            WriteByte((byte)field.TypeCode);
            WriteUnicode(field.Name);
            if (!field.IsReference) continue;
            var typeName = field.TypeName
                ?? throw new JavaStreamException(
                    $"field '{cls.Name}.{field.Name}' is declared as a reference but carries no type name");
            // Java writes this name as a fresh TC_STRING every time - never as a reference - and it
            // still takes a slot. Skipping either the string or the slot shifts every later handle,
            // which is how a naive writer corrupts a stream that looks fine until the first
            // back-reference.
            WriteStringToken(typeName);
            ReserveSlot();
        }

        WriteByte(JavaTypeCode.EndBlockData);
        if (cls.SuperClass is { } parent) WriteClassDescriptor(parent);
        else WriteByte(JavaTypeCode.Null);
    }

    /// <summary>
    /// A bare string token, without a slot: the caller takes it, because only the caller knows whether
    /// the string is a value someone may point at (and so gets an identity in the table) or an
    /// anonymous type name that only occupies its place in the numbering.
    /// </summary>
    private void WriteStringToken(string value)
    {
        var encoded = JavaModifiedUtf8.EncodedLength(value);
        if (encoded <= ushort.MaxValue)
        {
            WriteByte(JavaTypeCode.String);
            WriteUInt16((ushort)encoded);
        }
        else
        {
            // Past 65535 encoded bytes the two-byte length no longer fits, and Java switches the
            // whole token to TC_LONGSTRING with an eight-byte length.
            WriteByte(JavaTypeCode.LongString);
            WriteInt64(encoded);
        }

        WriteUnicodeBody(value);
    }

    private int ReserveSlot()
    {
        if (_slots >= _limits.MaxHandles)
        {
            throw new JavaStreamException(
                $"one Java message would take more than {_limits.MaxHandles} handles", JavaStreamFailure.LimitExceeded);
        }

        return _slots++;
    }

    private void Assign(object value)
    {
        var slot = ReserveSlot();
        if (ShareReferences) _handles[value] = slot;
    }

    private bool TryWriteReference(object value)
    {
        if (!ShareReferences || !_handles.TryGetValue(value, out var slot)) return false;
        WriteByte(JavaTypeCode.Reference);
        WriteUInt32(unchecked((uint)(JavaTypeCode.BaseHandle + slot)));
        return true;
    }

    // ---- primitive output ----------------------------------------------

    private void WriteUnicode(string value)
    {
        WriteUInt16((ushort)JavaModifiedUtf8.EncodedLength(value));
        WriteUnicodeBody(value);
    }

    private void WriteUnicodeBody(string value)
    {
        // Modified UTF-8 is one to three bytes per UTF-16 code unit and never wider than three, so
        // building it as chars and narrowing afterwards is exact, not a lucky fit.
        var builder = new StringBuilder(JavaModifiedUtf8.EncodedLength(value));
        JavaModifiedUtf8.Encode(builder, value);
        var bytes = new byte[builder.Length];
        for (var index = 0; index < builder.Length; index++) bytes[index] = (byte)builder[index];
        Write(bytes);
    }

    private void WriteByte(byte value)
    {
        Span<byte> single = stackalloc byte[1];
        single[0] = value;
        Write(single);
    }

    private void WriteInt(int value) => WriteUInt32(unchecked((uint)value));

    private void WriteUInt32(uint value)
    {
        var bytes = new byte[4];
        WriteUInt32To(bytes, 0, value);
        Write(bytes);
    }

    private void WriteUInt16(ushort value)
    {
        Span<byte> bytes = stackalloc byte[2];
        WriteUInt16To(bytes, 0, value);
        Write(bytes);
    }

    private void WriteInt64(long value)
    {
        var bytes = new byte[8];
        WriteUInt64To(bytes, 0, unchecked((ulong)value));
        Write(bytes);
    }

    private static void WriteUInt16To(Span<byte> target, int offset, ushort value)
    {
        target[offset] = (byte)(value >> 8);
        target[offset + 1] = (byte)value;
    }

    private static void WriteUInt32To(byte[] target, int offset, uint value)
    {
        target[offset] = (byte)(value >> 24);
        target[offset + 1] = (byte)(value >> 16);
        target[offset + 2] = (byte)(value >> 8);
        target[offset + 3] = (byte)value;
    }

    private static void WriteUInt64To(byte[] target, int offset, ulong value)
    {
        for (var index = 0; index < 8; index++) target[offset + index] = (byte)(value >> (8 * (7 - index)));
    }

    private void Write(ReadOnlySpan<byte> bytes)
    {
        _output.Write(bytes);
        _position += bytes.Length;
    }
}
