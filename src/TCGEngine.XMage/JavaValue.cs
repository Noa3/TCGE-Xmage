using System.Buffers.Binary;

namespace TCGEngine.XMage;

/// <summary>
/// The kinds a value read from (or written to) a Java serialization stream can have.
///
/// The split between the integer kinds and the real kinds is what the field's declared type code
/// decides, so a <c>float</c> field never arrives as the raw bits its Java writer used: the reader
/// reinterprets them once, here, instead of leaving every caller to remember that <c>F</c> means
/// bits. That is a deliberate difference from the reference port
/// (<c>scratch/xmage-bridge/xmage-rust/src/java.rs</c>, which stores everything as an integer and
/// converts in its JSON writer).
/// </summary>
public enum JavaKind
{
    /// <see cref="JavaValue.Null"/>: a <c>TC_NULL</c> in the stream, or a field Java left unset.
    Null,

    /// A <c>boolean</c> field or a <c>boolean[]</c> element.
    Boolean,

    /// A <c>byte</c> field. Java's <c>byte</c> is signed; <see cref="JavaInteger.Value"/> keeps the sign.
    Byte,

    /// A <c>char</c> field, stored as its UTF-16 code unit.
    Char,

    /// A <c>short</c> field.
    Short,

    /// An <c>int</c> field.
    Int32,

    /// A <c>long</c> field.
    Int64,

    /// A <c>float</c> field. <see cref="JavaReal.Value"/> is the number, not the bits.
    Single,

    /// A <c>double</c> field.
    Double,

    /// A <c>java.lang.String</c> (<c>TC_STRING</c> or <c>TC_LONGSTRING</c>).
    String,

    /// A class object written as a value (<c>TC_CLASSDESC</c> / <c>TC_CLASS</c> where a value belongs).
    Class,

    /// An instance of a class: its descriptor, its declared fields, and any custom payload its own
    /// <c>writeObject</c> wrote.
    Object,

    /// An array of objects (<c>[Ljava…;</c>, <c>[[…;</c>) including arrays of enum constants.
    ObjectArray,

    /// An array of primitives (<c>[I</c>, <c>[J</c>, …). Byte arrays are <see cref="Bytes"/>.
    PrimitiveArray,

    /// A <c>byte[]</c>. XMage's compressed payloads ride in one of these
    /// (<c>mage.remote.traffic.ZippedObjectImpl.data</c>).
    Bytes,

    /// An enum constant: the enum's class plus the constant's name.
    Enum,

    /// Raw bytes the remoting layer or a class's <c>writeObject</c> wrote as block data. These are
    /// content, not padding: an <c>ArrayList</c>'s element count and a <c>Date</c>'s milliseconds
    /// are only in here.
    BlockData,

    /// A back-reference to a value that was not finished yet (a cycle). See
    /// <see cref="JavaValue.Opaque"/>.
    Opaque,
}

/// <summary>
/// The one-byte type codes a Java stream is made of (<c>java.io.ObjectStreamConstants.TC_*</c>).
/// The reader matches on these and the writer emits them, so the set lives in one place.
/// </summary>
/// <remarks>
/// Only the codes the XMage subset needs are named. <c>TC_EXCEPTION</c> (0x7B) is deliberately
/// absent: the reference port has no case for it either, and a stream that carries a serialized
/// exception is refused as an unsupported token rather than half-read.
/// </remarks>
public static class JavaTypeCode
{
    public const byte Null = 0x70;
    public const byte Reference = 0x71;
    public const byte ClassDescriptor = 0x72;
    public const byte Object = 0x73;
    public const byte String = 0x74;
    public const byte Array = 0x75;
    public const byte Class = 0x76;
    public const byte BlockData = 0x77;
    public const byte EndBlockData = 0x78;
    public const byte Reset = 0x79;
    public const byte BlockDataLong = 0x7A;
    public const byte LongString = 0x7C;
    public const byte Enum = 0x7E;

    /// <summary>
    /// First handle of Java's handle table. A <c>TC_REFERENCE</c> carries an absolute handle, so
    /// every handle in the stream is this plus the index the reader assigned.
    /// Evidence: <c>tests/fixtures/xmage/2026-12-11-beta/wire_server_005718_1_p17171.bin</c>
    /// references 0x7E0000 and up (the first is at offset 247).
    /// </summary>
    public const int BaseHandle = 0x7E0000;
}

/// <summary>The <c>SC_*</c> bits of a class descriptor's flag byte.</summary>
public static class JavaClassFlag
{
    /// The class has its own <c>writeObject</c>, so its declared fields are followed by a custom
    /// payload that ends at <see cref="JavaTypeCode.EndBlockData"/>. HashMap (0x03) and ArrayList
    /// (0x03) in the capture set it; <c>InvocationResponse</c> (0x02) does not.
    public const byte WriteMethod = 0x01;

    /// An ordinary serializable class.
    public const byte Serializable = 0x02;

    /// The class implements <c>Externalizable</c>; its field list is not the data, so it is refused.
    public const byte Externalizable = 0x04;

    /// Only meaningful together with <see cref="Externalizable"/> (version-3 external form).
    public const byte BlockData = 0x08;

    /// An enum class. Java writes <c>java.lang.Enum</c> and every XMage enum with 0x12
    /// (= Enum | Serializable) and UID 0, seen for <c>mage.constants.TableState</c> in the capture.
    public const byte Enum = 0x10;
}

/// <summary>
/// The one-character field type codes a class descriptor declares. Also used as the element marker
/// of an array class name (<c>"[Ljava.lang.String;"</c> has element code <c>L</c>).
/// </summary>
public static class JavaFieldType
{
    public const char Boolean = 'Z';
    public const char Byte = 'B';
    public const char Char = 'C';
    public const char Double = 'D';
    public const char Float = 'F';
    public const char Int32 = 'I';
    public const char Int64 = 'J';
    public const char Object = 'L';
    public const char Short = 'S';
    public const char Array = '[';

    /// <summary>Whether a field of this type holds a reference, and so is followed by a value token.</summary>
    public static bool IsReference(char typeCode) => typeCode is Object or Array;

    /// <summary>The kind a field of this type code reads as, or <c>null</c> for a reference type.</summary>
    public static JavaKind? KindOf(char typeCode) => typeCode switch
    {
        Boolean => JavaKind.Boolean,
        Byte => JavaKind.Byte,
        Char => JavaKind.Char,
        Short => JavaKind.Short,
        Int32 => JavaKind.Int32,
        Int64 => JavaKind.Int64,
        Float => JavaKind.Single,
        Double => JavaKind.Double,
        _ => null,
    };

    /// <summary>The width in bytes Java wrote this primitive with.</summary>
    public static int WidthOf(char typeCode) => typeCode switch
    {
        Boolean or Byte => 1,
        Char or Short => 2,
        Int32 or Float => 4,
        Int64 or Double => 8,
        _ => throw new ArgumentException($"field type '{typeCode}' is not a primitive", nameof(typeCode)),
    };
}

/// <summary>
/// A field a class descriptor declares: its type code, its name, and for a reference field the
/// type name Java wrote after it (e.g. <c>"Ljava/util/Map;"</c>).
/// </summary>
/// <remarks>
/// The type name is kept because it is on the wire and costs nothing to keep, and because a later
/// stage that answers a call has to write a field whose declared type is <c>java.util.List</c> but
/// whose value is an <c>ArrayList</c> - the declared name is what says that is allowed.
/// </remarks>
public readonly record struct JavaFieldDesc(char TypeCode, string Name, string? TypeName = null)
{
    public bool IsReference => JavaFieldType.IsReference(TypeCode);
}

/// <summary>
/// A serialized class: its name, its serialization UID, its flags and its declared fields, with the
/// superclass it inherits its field layout from.
/// </summary>
/// <remarks>
/// WHY THE UID AND THE FIELD LIST ARE CARRIED AROUND INSTEAD OF LOOKED UP IN A C# TYPE. The server
/// matches a stream against the class it has on its own side: a wrong UID or a missing field is a
/// rejected call, not a warning. So the writer needs to emit a class the bridge does not have at
/// all - <c>mage.game.match.MatchOptions</c> has no C# counterpart and must not need one - and the
/// reader needs to report what it actually saw, including the UIDs the server chose (several
/// <c>mage.view.*</c> classes are pinned to 1 or 2 in the capture, which no C# type could guess).
///
/// Instances are compared by identity when handles are assigned and reused, exactly as Java
/// compares its <c>ObjectStreamClass</c> objects: the same descriptor object written twice becomes a
/// <c>TC_REFERENCE</c>, two equal-but-distinct objects become two descriptors.
/// </remarks>
public sealed class JavaClassDesc
{
    public JavaClassDesc(
        string name,
        ulong serialVersionUid,
        byte flags,
        IReadOnlyList<JavaFieldDesc> fields,
        JavaClassDesc? superClass = null)
    {
        Name = name;
        SerialVersionUid = serialVersionUid;
        Flags = flags;
        Fields = fields;
        SuperClass = superClass;
    }

    public string Name { get; }

    public ulong SerialVersionUid { get; }

    public byte Flags { get; }

    /// <summary>The fields this class declares itself, in the order Java wrote them.</summary>
    public IReadOnlyList<JavaFieldDesc> Fields { get; }

    public JavaClassDesc? SuperClass { get; }

    /// <summary>True when the class writes its own payload after its declared fields.</summary>
    public bool HasWriteObject => (Flags & JavaClassFlag.WriteMethod) != 0;

    /// <summary>The same class under another <c>serialVersionUID</c>: what a release that changed only that number expects.</summary>
    public JavaClassDesc WithUid(ulong serialVersionUid)
        => new(Name, serialVersionUid, Flags, Fields, SuperClass) { IsPartial = IsPartial };

    public bool IsEnumClass => (Flags & JavaClassFlag.Enum) != 0;

    public bool IsExternalizable => (Flags & JavaClassFlag.Externalizable) != 0;

    /// <summary>True for an array class, whose name starts with <c>[</c>.</summary>
    public bool IsArray => Name.Length > 0 && Name[0] == '[';

    /// <summary>
    /// The element code of an array class name, or <c>null</c> for a normal class.
    /// <c>"[Ljava.lang.String;"</c> gives <c>L</c>, <c>"[[I"</c> gives <c>I</c>.
    /// </summary>
    public char? ArrayElementCode => Name.Length > 1 ? Name[1] : null;

    /// <summary>
    /// Every field this class and its superclasses declare, in the order Java writes them: the
    /// outermost superclass first. Evidence: in the capture a
    /// <c>mage.players.net.UserData</c> object is followed by its own field values only, because
    /// its declared superclass list is empty, while <c>java.lang.Integer</c> writes the
    /// <c>java.lang.Number</c> descriptor first and then <c>value</c>.
    /// </summary>
    public IEnumerable<JavaFieldDesc> AllFields
    {
        get
        {
            if (SuperClass is { } parent)
            {
                foreach (var declared in parent.AllFields) yield return declared;
            }

            foreach (var declared in Fields) yield return declared;
        }
    }

    /// <summary>Finds a declared field by name, superclass first, so a shadowing field wins.</summary>
    public bool TryField(string name, out JavaFieldDesc field)
    {
        var found = false;
        field = default;
        foreach (var candidate in AllFields)
        {
            if (candidate.Name != name) continue;
            field = candidate;
            found = true;
        }

        return found;
    }

    /// <summary>
    /// True for a class the bridge writes with only the fields it needs, marked <c>partial</c> in
    /// <c>tests/fixtures/xmage/xmage-java-classes.txt</c>. Java gives the fields left out their
    /// default values on the receiving side, so a partial write is legal - and it must stay visible
    /// as a deliberate choice, because the same class read back carries every field it declares.
    /// </summary>
    public bool IsPartial { get; init; }

    /// <summary>A plain serializable class with no superclass.</summary>
    public static JavaClassDesc Serializable(string name, ulong serialVersionUid, params JavaFieldDesc[] fields)
        => new(name, serialVersionUid, JavaClassFlag.Serializable, fields);

    /// <summary>A class with its own <c>writeObject</c>, so its payload is followed by block data.</summary>
    public static JavaClassDesc WithWriteObject(string name, ulong serialVersionUid, params JavaFieldDesc[] fields)
        => new(name, serialVersionUid, JavaClassFlag.Serializable | JavaClassFlag.WriteMethod, fields);

    /// <summary>An enum class: UID 0, flags 0x12, under <c>java.lang.Enum</c>.</summary>
    public static JavaClassDesc EnumClass(string name, JavaClassDesc javaLangEnum)
        => new(name, 0, JavaClassFlag.Serializable | JavaClassFlag.Enum, Array.Empty<JavaFieldDesc>(), javaLangEnum);

    public override string ToString() => Name;
}

/// <summary>A field of an object, in the order Java wrote it (the superclass's fields come first).</summary>
public readonly record struct JavaField(string Name, JavaValue Value);

/// <summary>One entry of a Java map.</summary>
public readonly record struct JavaMapEntry(JavaValue Key, JavaValue Value);

/// <summary>
/// One value of a Java object graph.
///
/// WHAT THIS IS FOR. Reading an XMage reply and writing an XMage call use the same vocabulary, on
/// purpose: one descriptor model and one value model means a value read from a server reply can be
/// handed straight back to the writer, and a test can build a graph, write it, read it and compare
/// it. A second vocabulary on the write side would be a second thing to keep in sync with a protocol
/// nobody is going to fix for us.
/// </summary>
public abstract class JavaValue
{
    /// <summary>The Java <c>null</c> reference. One instance is enough; it carries no state.</summary>
    public static JavaNull Null { get; } = new();

    /// <summary>
    /// A back-reference to something that was not finished when it was referenced - a cycle. Java
    /// allows these (an object pointing back at a field of itself) and a reader must not fail on
    /// them, but it cannot produce a value that is not built yet either.
    /// Evidence that XMage does not lean on this: every back-reference in
    /// <c>tests/fixtures/xmage/2026-12-11-beta/wire_server_005718_1_p17171.bin</c> and
    /// <c>wire_client_005718_1_p17171.bin</c> resolves to a finished value (494 of them on the
    /// server side), so an XMage graph that reaches <see cref="Opaque"/> is unusual, not routine.
    /// </summary>
    public static JavaOpaque Opaque { get; } = new();

    /// <summary>The kind of this value, for a switch.</summary>
    public abstract JavaKind Kind { get; }

    /// <summary>The Java class name of an object-like value, and a plain label for the rest.</summary>
    public virtual string ClassName => Kind.ToString();

    public bool IsNull => Kind == JavaKind.Null;

    public static JavaBoolean Bool(bool value) => value ? JavaBoolean.True : JavaBoolean.False;

    public static JavaInteger Byte(byte value) => new(JavaKind.Byte, value);

    public static JavaInteger Short(short value) => new(JavaKind.Short, value);

    public static JavaInteger Char(char value) => new(JavaKind.Char, value);

    public static JavaInteger Int(int value) => new(JavaKind.Int32, value);

    public static JavaInteger Long(long value) => new(JavaKind.Int64, value);

    /// <summary>A Java <c>float</c>. The kind travels with it, because the field it is written into
    /// decides whether four bytes or eight carry the value.</summary>
    public static JavaReal Float(float value) => new(value, JavaKind.Single);

    public static JavaReal Double(double value) => new(value);

    public static JavaString Text(string value) => new(value);

    public static JavaBytes Bytes(byte[] value) => new(value);

    public static JavaBlockData Block(byte[] value) => new(value);

    /// <summary>The text of a string or the name of an enum constant.</summary>
    public string AsText() => this switch
    {
        JavaString text => text.Value,
        JavaEnum constant => constant.Name,
        _ => throw Mismatch("a Java string or enum constant"),
    };

    /// <summary>The value of any integer, character or boolean field (booleans as 0 and 1).</summary>
    public long AsInteger() => this switch
    {
        JavaInteger number => number.Value,
        JavaBoolean flag => flag.Value ? 1 : 0,
        _ => throw Mismatch("a Java integer or boolean field"),
    };

    /// <summary>The value of a boolean field.</summary>
    public bool AsBoolean() => this switch
    {
        JavaBoolean flag => flag.Value,
        _ => throw Mismatch("a Java boolean field"),
    };

    /// <summary>The value of a floating point field; integers convert exactly.</summary>
    public double AsNumber() => this switch
    {
        JavaReal number => number.Value,
        JavaInteger integer => integer.Value,
        _ => throw Mismatch("a Java number"),
    };

    /// <summary>The bytes of a <c>byte[]</c>.</summary>
    public byte[] AsBytes() => this is JavaBytes bytes ? bytes.Value : throw Mismatch("a Java byte array");

    /// <summary>The elements of an array of objects.</summary>
    public IReadOnlyList<JavaValue> AsItems() => this is JavaObjectArray array
        ? array.Items
        : throw Mismatch("a Java object array");

    /// <summary>This value as an object, refusing anything else.</summary>
    public JavaObject AsObject() => this as JavaObject ?? throw Mismatch("a Java object");

    /// <summary>
    /// The message every refusal in this model carries: what was wanted, and what the stream
    /// actually had. Naming the class that turned up is what makes an XMage reply debuggable, since
    /// a wrong class usually means the call was answered with a different type than expected.
    /// </summary>
    protected JavaStreamException Mismatch(string wanted)
        => new($"expected {wanted}, got {ClassName}");

    public override string ToString() => Kind switch
    {
        JavaKind.Null => "null",
        JavaKind.Opaque => "<cycle>",
        _ => ClassName,
    };
}

/// <summary>The Java <c>null</c> reference. See <see cref="JavaValue.Null"/>.</summary>
public sealed class JavaNull : JavaValue
{
    internal JavaNull() { }

    public override JavaKind Kind => JavaKind.Null;

    public override string ClassName => "null";
}

/// <summary>A value that exists but could not be reached: the target of a cyclic back-reference.</summary>
public sealed class JavaOpaque : JavaValue
{
    internal JavaOpaque() { }

    public override JavaKind Kind => JavaKind.Opaque;
}

/// <summary>A Java <c>boolean</c>.</summary>
public sealed class JavaBoolean : JavaValue
{
    internal static readonly JavaBoolean True = new(true);
    internal static readonly JavaBoolean False = new(false);

    internal JavaBoolean(bool value) => Value = value;

    public bool Value { get; }

    public override JavaKind Kind => JavaKind.Boolean;
}

/// <summary>
/// A Java <c>byte</c>, <c>short</c>, <c>char</c>, <c>int</c> or <c>long</c>, and its kind.
/// The kind is kept because Java's boxed types and XMage's ints are not interchangeable at the
/// wire level: writing a <c>long</c> field needs eight bytes and an <c>int</c> field needs four.
/// </summary>
public sealed class JavaInteger : JavaValue
{
    public JavaInteger(JavaKind kind, long value)
    {
        if (kind is not (JavaKind.Byte or JavaKind.Short or JavaKind.Char or JavaKind.Int32 or JavaKind.Int64))
        {
            throw new ArgumentException($"{kind} is not an integer kind", nameof(kind));
        }

        Kind = kind;
        Value = value;
    }

    public override JavaKind Kind { get; }

    /// <summary>The value, sign-extended. A <c>char</c> is its UTF-16 code unit.</summary>
    public long Value { get; }
}

/// <summary>A Java <c>float</c> or <c>double</c>. The bits Java wrote are kept next to the number.</summary>
public sealed class JavaReal : JavaValue
{
    public JavaReal(double value, JavaKind kind = JavaKind.Double)
    {
        if (kind is not (JavaKind.Single or JavaKind.Double))
        {
            throw new ArgumentException($"{kind} is not a floating point kind", nameof(kind));
        }

        Kind = kind;
        Value = value;
    }

    /// <summary>Rebuilds a value from the raw bits a Java stream holds (a <c>float</c>'s or <c>double</c>'s IEEE 754 bits).</summary>
    public static JavaReal FromBits(JavaKind kind, long bits) => kind switch
    {
        JavaKind.Single => new JavaReal(BitConverter.Int32BitsToSingle(unchecked((int)bits)), kind),
        JavaKind.Double => new JavaReal(BitConverter.Int64BitsToDouble(bits), kind),
        _ => throw new ArgumentException($"{kind} is not a floating point kind", nameof(kind)),
    };

    public override JavaKind Kind { get; }

    public double Value { get; }

    /// <summary>The bits Java wrote for this number, which is what a field of type <c>F</c>/<c>D</c> carries.</summary>
    public long RawBits => Kind == JavaKind.Single
        ? BitConverter.SingleToInt32Bits((float)Value)
        : BitConverter.DoubleToInt64Bits(Value);
}

/// <summary>A Java <c>String</c>. Written as <c>TC_STRING</c>, or <c>TC_LONGSTRING</c> past 65535 bytes.</summary>
public sealed class JavaString : JavaValue
{
    public JavaString(string text) => Value = text;

    /// <summary>The characters of the string. Java strings may hold a lone surrogate.</summary>
    public string Value { get; }

    public override JavaKind Kind => JavaKind.String;

    public override string ClassName => "java.lang.String";
}

/// <summary>A class written as a value (<c>TC_CLASS</c>), not as the type of another object.</summary>
public sealed class JavaClassValue : JavaValue
{
    public JavaClassValue(JavaClassDesc descriptor) => Descriptor = descriptor;

    public JavaClassDesc Descriptor { get; }

    public override JavaKind Kind => JavaKind.Class;

    public override string ClassName => Descriptor.Name;
}

/// <summary>
/// An instance of a class: its descriptor, its declared field values, and the payload its own
/// <c>writeObject</c> wrote.
/// </summary>
/// <remarks>
/// WHY <see cref="Custom"/> IS PART OF THE VALUE AND NOT THROWN AWAY. Block data is how Java writes
/// the content of its collections: <c>ArrayList.writeObject</c> puts the element count in block data
/// before the elements, <c>HashMap.writeObject</c> its capacity and size, and <c>Date</c> its
/// milliseconds are block data and nothing else. Dropping those bytes loses the message, so they are
/// kept in order and the collection helpers below read them back.
/// Evidence: <c>tests/fixtures/xmage/2026-12-11-beta/wire_server_005718_1_p17171.bin</c>, the table
/// list of message 9 is an <c>ArrayList</c> whose declared <c>size</c> is 22 and whose block data is
/// the same 22 as a four-byte integer, followed by 22 <c>mage.view.TableView</c> objects.
/// </remarks>
public sealed class JavaObject : JavaValue
{
    private readonly List<JavaField> _fields;
    private readonly List<JavaValue> _custom;

    /// <summary>
    /// Reads-style constructor: the fields exactly as they came off the stream, in stream order.
    /// </summary>
    public JavaObject(JavaClassDesc cls, IReadOnlyList<JavaField>? fields = null, IReadOnlyList<JavaValue>? custom = null)
    {
        Class = cls;
        _fields = fields is null ? new List<JavaField>() : new List<JavaField>(fields);
        _custom = custom is null ? new List<JavaValue>() : new List<JavaValue>(custom);
    }

    /// <summary>
    /// Writing-style constructor: an object of this class with every declared field set to Java's
    /// default for its type, so a caller changes only what it means to change.
    ///
    /// WHY DEFAULTS ARE FILLED IN RATHER THAN ALLOWING A MISSING FIELD: the writer emits one value
    /// per declared field and cannot skip one, and Java on the receiving side gives an absent field
    /// its default anyway. Filling the defaults here is what makes a partial object - the
    /// <c>partial</c> classes of <c>tests/fixtures/xmage/xmage-java-classes.txt</c> - something a
    /// caller can express without lying about the field list.
    /// </summary>
    public static JavaObject WithDefaults(JavaClassDesc cls)
    {
        var fields = new List<JavaField>();
        foreach (var field in cls.AllFields) fields.Add(new JavaField(field.Name, DefaultFor(field.TypeCode)));
        return new JavaObject(cls, fields);
    }

    /// <summary>Java's default value for a declared field of this type: <c>null</c>, <c>false</c> or <c>0</c>.</summary>
    public static JavaValue DefaultFor(char typeCode) => typeCode switch
    {
        JavaFieldType.Boolean => Bool(false),
        JavaFieldType.Byte => new JavaInteger(JavaKind.Byte, 0),
        JavaFieldType.Char => new JavaInteger(JavaKind.Char, 0),
        JavaFieldType.Short => new JavaInteger(JavaKind.Short, 0),
        JavaFieldType.Int32 => new JavaInteger(JavaKind.Int32, 0),
        JavaFieldType.Int64 => new JavaInteger(JavaKind.Int64, 0),
        JavaFieldType.Float => new JavaReal(0f, JavaKind.Single),
        JavaFieldType.Double => new JavaReal(0d, JavaKind.Double),
        _ => Null,
    };

    public JavaClassDesc Class { get; }

    /// <summary>Declared field values in stream order: the outermost superclass's fields first.</summary>
    public IReadOnlyList<JavaField> Fields => _fields;

    /// <summary>
    /// What the class's own <c>writeObject</c> wrote after its fields, in order: block chunks and
    /// objects interleaved, exactly as the stream had them.
    /// </summary>
    public IReadOnlyList<JavaValue> Custom => _custom;

    public override JavaKind Kind => JavaKind.Object;

    public override string ClassName => Class.Name;

    /// <summary>
    /// A field by name. The last declaration wins, because Java writes the superclass's fields
    /// first and a subclass that re-declares a name is the one whose value the object really has.
    /// </summary>
    public JavaValue Field(string name)
        => TryField(name, out var value) ? value : throw new JavaStreamException($"{Class.Name} has no field '{name}'");

    /// <summary>A field by name, if this class and its superclasses declare it.</summary>
    public bool TryField(string name, out JavaValue value)
    {
        for (var index = _fields.Count - 1; index >= 0; index--)
        {
            if (_fields[index].Name != name) continue;
            value = _fields[index].Value;
            return true;
        }

        value = Null;
        return false;
    }

    /// <summary>A string (or enum) field, refusing a field of another type with the class named.</summary>
    public string StringField(string name) => Field(name).AsText();

    /// <summary>An integer field.</summary>
    public long IntegerField(string name) => Field(name).AsInteger();

    /// <summary>A boolean field.</summary>
    public bool BooleanField(string name) => Field(name).AsBoolean();

    /// <summary>Sets an existing field in place, or appends it when the object does not carry it yet.</summary>
    public JavaObject SetField(string name, JavaValue value)
    {
        for (var index = _fields.Count - 1; index >= 0; index--)
        {
            if (_fields[index].Name != name) continue;
            _fields[index] = new JavaField(name, value);
            return this;
        }

        _fields.Add(new JavaField(name, value));
        return this;
    }

    /// <summary>Appends one item of this object's custom payload (a block chunk or an object).</summary>
    public JavaObject AddCustom(JavaValue value)
    {
        _custom.Add(value);
        return this;
    }

    /// <summary>
    /// The elements of a <c>java.util.ArrayList</c> or <c>LinkedList</c>, including the subclasses
    /// that have no serializer of their own (XMage sends its <c>SubTypes</c> list that way).
    /// </summary>
    /// <remarks>
    /// The declared <c>size</c> of an <c>ArrayList</c> is checked against the elements, because the
    /// two arrive separately - the count in block data, the elements after it - and a decoder that
    /// quietly ignored a mismatch would hand a caller a short list.
    /// Evidence: message 9 of the server capture, 22 declared, 22 written, 22 objects.
    /// </remarks>
    public IEnumerable<JavaValue> ListItems()
    {
        if (!IsList(Class)) throw new JavaStreamException($"expected a Java ArrayList or LinkedList, got {Class.Name}");
        var items = CustomItems();
        if (Class.Name == "java.util.ArrayList")
        {
            var declared = (int)IntegerField("size");
            var count = 0;
            foreach (var _ in items) count++;
            if (count != declared)
            {
                throw new JavaStreamException(
                    $"Java ArrayList says {declared} elements and carries {count}");
            }
        }

        return items;
    }

    /// <summary>True for a <c>java.util.ArrayList</c> or <c>LinkedList</c>, or a subclass of one.</summary>
    public static bool IsList(JavaClassDesc cls)
    {
        for (var current = cls; current is not null; current = current.SuperClass)
        {
            if (current.Name is "java.util.ArrayList" or "java.util.LinkedList") return true;
        }

        return false;
    }

    /// <summary>
    /// The entries of a <c>java.util.HashMap</c> or <c>TreeMap</c>: key, value, key, value.
    /// </summary>
    /// <remarks>
    /// Both write their entries as plain objects after a block chunk that holds the size, and
    /// <c>TreeMap</c> keeps its comparator in a declared field before that - so the comparator is a
    /// field, not an entry, and the block chunks are skipped rather than counted.
    /// Evidence: message 2 of the server capture answers <c>getSecondaryInvokerLocator</c> with an
    /// <c>InvokerLocator</c> whose <c>parameters</c> is a <c>TreeMap</c> with a null comparator and
    /// an empty payload; the map of message 0 holds the entry
    /// <c>"clientLeasePeriod" → java.lang.Long</c>.
    /// </remarks>
    public IEnumerable<JavaMapEntry> MapEntries()
    {
        if (!IsMap(Class)) throw new JavaStreamException($"expected a Java HashMap or TreeMap, got {Class.Name}");
        var cells = new List<JavaValue>(CustomItems());
        if (cells.Count % 2 != 0) throw new JavaStreamException($"{Class.Name} has an unpaired map entry");
        return Pairs(cells);

        static IEnumerable<JavaMapEntry> Pairs(List<JavaValue> cells)
        {
            for (var index = 0; index < cells.Count; index += 2) yield return new JavaMapEntry(cells[index], cells[index + 1]);
        }
    }

    /// <summary>True for a <c>java.util.HashMap</c> or <c>TreeMap</c>, or a subclass of one.</summary>
    public static bool IsMap(JavaClassDesc cls)
    {
        for (var current = cls; current is not null; current = current.SuperClass)
        {
            if (current.Name is "java.util.HashMap" or "java.util.TreeMap") return true;
        }

        return false;
    }

    /// <summary>The value stored under a text key.</summary>
    public JavaValue MapValue(string key)
        => TryMapValue(key, out var value)
            ? value
            : throw new JavaStreamException($"{Class.Name} has no key '{key}'");

    /// <summary>The value stored under a text key, if the map has it.</summary>
    public bool TryMapValue(string key, out JavaValue value)
    {
        foreach (var entry in MapEntries())
        {
            if (entry.Key is JavaString text && text.Value == key)
            {
                value = entry.Value;
                return true;
            }
        }

        value = Null;
        return false;
    }

    /// <summary>
    /// The elements of a <c>HashSet</c>, <c>LinkedHashSet</c>, <c>TreeSet</c> or the shared empty
    /// set. A <c>TreeSet</c> writes its comparator as the first item of its payload, so that one is
    /// skipped - it is the reason a naive reader gets one phantom element out of every sorted set.
    /// </summary>
    public IEnumerable<JavaValue> SetItems()
    {
        var skip = Class.Name switch
        {
            "java.util.HashSet" or "java.util.LinkedHashSet" or "java.util.Collections$EmptySet" => 0,
            "java.util.TreeSet" => 1,
            _ => throw new JavaStreamException($"unsupported Java set {Class.Name}"),
        };
        return CustomItems().Skip(skip);
    }

    /// <summary>
    /// The block-data payload of this object, concatenated.
    ///
    /// WHY CONCATENATED: Java splits block data at 255 bytes and writes a fresh
    /// <c>TC_BLOCKDATA</c> header for each part, so one logical value can straddle two chunks.
    /// </summary>
    public byte[] CustomBlockBytes()
    {
        using var buffer = new MemoryStream();
        foreach (var item in _custom)
        {
            if (item is JavaBlockData block) buffer.Write(block.Value, 0, block.Value.Length);
        }

        return buffer.ToArray();
    }

    /// <summary>
    /// A <c>java.util.Date</c> as epoch milliseconds. The date has no declared fields at all; its
    /// only content is the long its <c>writeObject</c> wrote as block data.
    /// Evidence: <c>createTime</c> of the table objects in message 9 of the server capture.
    /// </summary>
    public long DateMillis()
    {
        if (Class.Name != "java.util.Date") throw new JavaStreamException($"expected a Java date, got {Class.Name}");
        var bytes = CustomBlockBytes();
        if (bytes.Length != 8) throw new JavaStreamException("a Java date's block data is not one long value");
        // Big-endian, like everything else Java writes. Reading it in the host's order turns the
        // milliseconds of a table created in 2026 into an year-2-billion number and still "works".
        return BinaryPrimitives.ReadInt64BigEndian(bytes);
    }

    /// <summary>
    /// A <c>java.util.UUID</c> as a <see cref="Guid"/>. Java stores the two halves as big-endian
    /// signed longs; a <see cref="Guid"/> wants its first three parts little-endian, which is why
    /// this is not a memcpy.
    /// Verified against the capture: message 8 answers <c>serverGetMainRoomId</c> with
    /// <c>mostSigBits=7648219784156299337, leastSigBits=-6757830144080901123</c>, which is
    /// <c>6a23ef5f-26c0-4049-a237-5d49d9a18bfd</c>.
    /// </summary>
    public bool TryGetGuid(out Guid id)
    {
        id = Guid.Empty;
        if (Class.Name != "java.util.UUID") return false;
        if (!TryField("mostSigBits", out var most) || !TryField("leastSigBits", out var least)) return false;
        // Java's UUID is its two halves written big-endian, front to back. A Guid is the same sixteen
        // bytes with its first three parts little-endian, so the halves are read as numbers and handed
        // to the constructor that takes the parts, rather than copied.
        var mostValue = most.AsInteger();
        var leastValue = least.AsInteger();
        Span<byte> front = stackalloc byte[8];
        Span<byte> back = stackalloc byte[8];
        BinaryPrimitives.WriteInt64BigEndian(front, mostValue);
        BinaryPrimitives.WriteInt64BigEndian(back, leastValue);
        id = new Guid(
            BinaryPrimitives.ReadInt32BigEndian(front),
            unchecked((short)BinaryPrimitives.ReadUInt16BigEndian(front.Slice(4))),
            unchecked((short)BinaryPrimitives.ReadUInt16BigEndian(front.Slice(6))),
            new[] { back[0], back[1], back[2], back[3], back[4], back[5], back[6], back[7] });
        return true;
    }

    /// <summary>
    /// The gzip stream an XMage push carries.
    ///
    /// XMage compresses its bigger replies by wrapping them in
    /// <c>mage.remote.traffic.ZippedObjectImpl</c>, whose one field <c>data</c> is a <c>byte[]</c>
    /// holding a gzip stream - a Java stream inside a Java stream. Only the bytes are handed out
    /// here: unzipping and re-reading is the caller's, so this project stays a codec and does not
    /// grow a policy about what to do with a push.
    /// Evidence: <c>wire_server_005718_3_p17179.bin</c> carries a <c>ZippedObjectImpl</c> whose
    /// <c>data</c> field is a <c>[B</c> array; <c>execplan/xmage-bridge.md</c> records the same.
    /// </summary>
    public bool TryGetZippedPayload(out byte[]? payload)
    {
        payload = null;
        if (Class.Name != "mage.remote.traffic.ZippedObjectImpl") return false;
        if (!TryField("data", out var data) || data is not JavaBytes bytes) return false;
        payload = bytes.Value;
        return true;
    }

    /// <summary>The custom payload with the block chunks left out: the objects a collection wrote.</summary>
    internal IEnumerable<JavaValue> CustomItems()
    {
        foreach (var item in _custom)
        {
            if (item is not JavaBlockData) yield return item;
        }
    }
}

/// <summary>
/// An array of objects - <c>[Ljava.lang.Object;</c>, <c>[Ljava.lang.String;</c>, an enum array such
/// as <c>[Lmage.players.PlayerType;</c>, or a nested array.
/// </summary>
public sealed class JavaObjectArray : JavaValue
{
    public JavaObjectArray(JavaClassDesc cls, IReadOnlyList<JavaValue> items)
    {
        Class = cls;
        Items = items;
    }

    public JavaClassDesc Class { get; }

    public IReadOnlyList<JavaValue> Items { get; }

    public override JavaKind Kind => JavaKind.ObjectArray;

    public override string ClassName => Class.Name;
}

/// <summary>
/// A primitive array other than <c>byte[]</c>: its element kind says how Java packed it.
/// The reference port skipped these and produced an opaque marker
/// (<c>java.rs</c>, <c>b'Z' | b'C' | b'S' | b'I' | b'J' | b'F' | b'D'</c> → <c>Value::Opaque</c>).
/// Decoding them instead costs nothing - the length and the element width are both known - and an
/// XMage payload does carry <c>int[]</c> and <c>long[]</c> fields, so the values are worth having.
/// </summary>
public sealed class JavaPrimitiveArray : JavaValue
{
    private readonly long[] _values;

    public JavaPrimitiveArray(JavaClassDesc cls, JavaKind elementKind, long[] values)
    {
        Class = cls;
        ElementKind = elementKind;
        _values = values;
    }

    public JavaClassDesc Class { get; }

    public JavaKind ElementKind { get; }

    public int Count => _values.Length;

    /// <summary>The raw slot of an element: the number, code unit, or IEEE 754 bits.</summary>
    public long RawAt(int index) => _values[index];

    public bool BooleanAt(int index) => _values[index] != 0;

    public char CharAt(int index) => (char)_values[index];

    public int Int32At(int index) => unchecked((int)_values[index]);

    public long Int64At(int index) => _values[index];

    public float SingleAt(int index) => BitConverter.Int32BitsToSingle(unchecked((int)_values[index]));

    public double DoubleAt(int index) => BitConverter.Int64BitsToDouble(_values[index]);

    public override JavaKind Kind => JavaKind.PrimitiveArray;

    public override string ClassName => Class.Name;
}

/// <summary>A <c>byte[]</c>. Kept whole, because that is what a compressed XMage payload arrives as.</summary>
public sealed class JavaBytes : JavaValue
{
    public JavaBytes(byte[] bytes) => Value = bytes;

    /// <summary>The bytes, kept whole: this is how a compressed XMage payload arrives.</summary>
    public byte[] Value { get; }

    public override JavaKind Kind => JavaKind.Bytes;

    public override string ClassName => "[B";
}

/// <summary>
/// An enum constant: the enum's own class descriptor and the constant's name.
///
/// Java writes an enum as <c>TC_ENUM</c>, the class descriptor of the enum class itself (flags
/// 0x12, UID 0, under <c>java.lang.Enum</c>) and then the constant name as a string - not the
/// ordinal, which is why renaming a constant does not corrupt a stream but adding one does not
/// appear in it either.
/// Evidence: <c>mage.constants.TableState</c> values inside the table objects of message 9 of the
/// server capture.
/// </summary>
public sealed class JavaEnum : JavaValue
{
    public JavaEnum(JavaClassDesc cls, string name)
    {
        Class = cls;
        Name = name;
    }

    public JavaClassDesc Class { get; }

    public string Name { get; }

    public override JavaKind Kind => JavaKind.Enum;

    public override string ClassName => Class.Name;
}

/// <summary>
/// A run of block data that turned up where a value belongs. Either remoting framing or the payload
/// of a class with its own <c>writeObject</c> - content that the collection helpers read, never
/// padding.
/// </summary>
public sealed class JavaBlockData : JavaValue
{
    public JavaBlockData(byte[] bytes) => Value = bytes;

    /// <summary>The bytes of one block-data chunk.</summary>
    public byte[] Value { get; }

    public override JavaKind Kind => JavaKind.BlockData;

    public override string ClassName => "block data";
}
