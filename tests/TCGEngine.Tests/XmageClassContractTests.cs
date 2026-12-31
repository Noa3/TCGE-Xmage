// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.XMage;

namespace TCGEngine.Tests;

/// <summary>
/// The class catalog the writer emits from, checked against the two things that can prove it: the
/// contract file that records what an XMage client is allowed to write, and the descriptors a live
/// XMage server actually wrote on the wire.
///
/// WHY THIS IS WORTH A TEST OF ITS OWN. A wrong serialization UID or a mistyped field name is not a
/// crash; it is a call the server refuses, or accepts and reads as a null three steps later. The
/// tables in <c>tests/fixtures/xmage/xmage-java-classes.txt</c> are 288 lines of names and hex, and
/// retyping them is exactly the kind of work a project should not trust a human to have done once.
/// </summary>
public sealed class XmageClassContractTests
{
    [Fact]
    public void TheCatalogWritesTheSameSchemaAsTheContractFile()
    {
        var contract = XmageCapture.ReadText("xmage-java-classes.txt")
            .Split('\n')
            .Select(line => line.TrimEnd('\r'))
            // The `sends` lines list the enum constants a client may write. The catalog deliberately
            // does not carry them - a constant is a player's choice, not a wire type, and the writer
            // takes one as a string - so the comparison drops them and the next test checks them.
            .Where(line => !line.StartsWith("sends ", StringComparison.Ordinal) && line.Length > 0)
            .ToArray();

        var written = XmageClasses.ProtocolSchema()
            .Split('\n')
            .Where(line => line.Length > 0)
            .ToArray();

        Assert.Equal(contract, written);
    }

    /// <summary>
    /// The catalog of each spoken version against what that release's own jars say: <c>tools/xmage/wire-uids.sh</c> asked
    /// Java itself for the number and the fields of every class. A server drops the connection without a word when a
    /// number is wrong, so this is the difference between a login and "could not be reached".
    /// </summary>
    [Theory]
    [InlineData("1.4.63-V2")]
    [InlineData("1.4.64-V1")]
    public void TheCatalogOfAVersionAgreesWithThatReleasesJars(string release)
    {
        var version = XmageWireVersion.Parse(release);
        Assert.False(version.IsTooOld || version.IsUntested);
        var jars = XmageCapture.ReadText($"uids-{release}.txt").Split('\n', StringSplitOptions.RemoveEmptyEntries)
            .Select(line => line.TrimEnd('\r').Split(' ')).ToDictionary(parts => parts[0], StringComparer.Ordinal);
        var written = XmageClasses.WrittenFor(version);
        Assert.Equal(jars.Keys.Order(StringComparer.Ordinal), written.Select(cls => cls.Name).Order(StringComparer.Ordinal));
        foreach (var cls in written)
        {
            var jar = jars[cls.Name];
            Assert.True(jar[1] == cls.SerialVersionUid.ToString("x16"), $"{cls.Name}: {release} has {jar[1]}, the catalog {cls.SerialVersionUid:x16}");
            // An array has no fields of its own, and a class with its own writeObject is checked by its bytes elsewhere.
            if (cls.HasWriteObject || cls.IsArray) continue;
            var fields = cls.Fields.Select(field => $"{field.Name}:{XmageClasses.FieldSignature(field)}").ToArray();
            if (cls.IsPartial) Assert.Subset(jar[2..].ToHashSet(StringComparer.Ordinal), fields.ToHashSet(StringComparer.Ordinal));
            else Assert.Equal(jar[2..], fields);
        }
    }

    /// <summary>The settings a guest sends carry the numbers of the version they go to, down to the nested classes.</summary>
    [Theory]
    [InlineData("1.4.63-V2", 0x5018EBBCBF54A116UL, 0xBAE510F8D968AF8DUL, 0x4C349AB0F97BFAFDUL)]
    [InlineData("1.4.64-V1", 1UL, 1UL, 1UL)]
    [InlineData("1.4.70-V3", 1UL, 1UL, 1UL)]
    public void TheGuestsSettingsAreWrittenAsTheServersVersionDeclaresThem(string release, ulong data, ulong steps, ulong stops)
    {
        var sent = XmageCalls.GuestUserData(XmageWireVersion.Parse(release));
        var skip = sent.Field("userSkipPrioritySteps").AsObject();
        Assert.Equal(data, sent.Class.SerialVersionUid);
        Assert.Equal(steps, skip.Class.SerialVersionUid);
        Assert.Equal(stops, skip.Field("yourTurn").AsObject().Class.SerialVersionUid);
        Assert.Equal(stops, skip.Field("opponentTurn").AsObject().Class.SerialVersionUid);
    }

    [Fact]
    public void EveryEnumConstantInTheContractFileNamesAClassTheCatalogKnows()
    {
        var known = XmageClasses.Written.ToDictionary(cls => cls.Name, StringComparer.Ordinal);
        var current = (string?)null;
        var constants = 0;
        foreach (var raw in XmageCapture.ReadText("xmage-java-classes.txt").Split('\n'))
        {
            var line = raw.TrimEnd('\r');
            if (line.StartsWith("class ", StringComparison.Ordinal)) current = line.Split(' ')[1];
            if (!line.StartsWith("sends ", StringComparison.Ordinal)) continue;
            constants++;
            var cls = known[current!];
            Assert.True(cls.IsEnumClass, $"{current} is listed with constants but is not an enum class");
            Assert.Equal("java.lang.Enum", cls.SuperClass!.Name);
        }

        // The count the contract file holds today: every constant a 1.4.63-V2 client may send.
        Assert.Equal(92, constants);
    }

    /// <summary>
    /// Every class descriptor the live server and the working client actually wrote, that this catalog
    /// also claims to know, agrees with it - name, UID, flags, field names in order, and superclass.
    /// This is the check that a transcription is not merely self-consistent.
    /// </summary>
    [Fact]
    public void CatalogDescriptorsAgreeWithTheOnesTheLiveServerWrote()
    {
        var seen = new Dictionary<string, JavaClassDesc>(StringComparer.Ordinal);
        foreach (var capture in new[] { "wire_server_005718_1_p17171.bin", "wire_client_005718_1_p17171.bin" })
        {
            foreach (var value in XmageCapture.ObjectsOf(capture)) Collect(value, seen);
        }

        var catalogued = seen.Keys.Where(known => XmageClasses.Written.Any(cls => cls.Name == known)).ToList();

        // The classes both sides speak: the remoting envelope, the collections, the boxed types and the
        // XMage value types the lobby round trip needs.
        Assert.Contains("org.jboss.remoting.InvocationResponse", catalogued);
        Assert.Contains("org.jboss.remoting.invocation.NameBasedInvocation", catalogued);
        Assert.Contains("java.util.HashMap", catalogued);
        Assert.Contains("mage.utils.MageVersion", catalogued);
        Assert.InRange(catalogued.Count, 15, 40);

        foreach (var name in catalogued)
        {
            var expected = XmageClasses.Written.Single(cls => cls.Name == name);
            var actual = seen[name];
            Assert.Equal(expected.SerialVersionUid, actual.SerialVersionUid);
            Assert.Equal(expected.Flags, actual.Flags);
            Assert.Equal(expected.SuperClass?.Name, actual.SuperClass?.Name);
            Assert.Equal(
                expected.Fields.Select(field => $"{field.TypeCode} {field.Name} {field.TypeName}").ToArray(),
                actual.Fields.Select(field => $"{field.TypeCode} {field.Name} {field.TypeName}").ToArray());
        }
    }

    /// <summary>
    /// The serialization UID a <c>byte[]</c> is written with, which the contract file does not list
    /// because the reference client never wrote one. The server did, in the callback stream, and this
    /// reads the eight bytes straight out of them - a search over raw bytes, not a parse: that file
    /// is Bisocket framing, and parsing it is M1b's job.
    /// </summary>
    [Fact]
    public void ByteArrayDescriptorCarriesTheUidTheServerWroteForIt()
    {
        var bytes = File.ReadAllBytes(XmageCapture.PathOf("wire_server_005718_3_p17179.bin"));
        var marker = new byte[] { JavaTypeCode.ClassDescriptor, 0x00, 0x02, 0x5B, 0x42 };
        var index = -1;
        for (var candidate = 0; candidate <= bytes.Length - marker.Length; candidate++)
        {
            if (!bytes.AsSpan(candidate, marker.Length).SequenceEqual(marker)) continue;
            index = candidate;
            break;
        }

        Assert.True(index > 0, "the callback capture no longer carries a byte-array class descriptor");
        ulong uid = 0;
        for (var offset = 0; offset < 8; offset++) uid = (uid << 8) | bytes[index + marker.Length + offset];
        Assert.Equal(uid, XmageClasses.ByteArray.SerialVersionUid);
    }

    /// <summary>Every class the catalog lists is complete enough to write: a name, and a type name on every reference field.</summary>
    [Fact]
    public void EveryCataloguedFieldCanActuallyBeWritten()
    {
        foreach (var cls in XmageClasses.Written)
        {
            Assert.False(string.IsNullOrWhiteSpace(cls.Name));
            foreach (var field in cls.Fields)
            {
                Assert.False(string.IsNullOrWhiteSpace(field.Name));
                if (!field.IsReference)
                {
                    Assert.NotNull(JavaFieldType.KindOf(field.TypeCode));
                    continue;
                }

                Assert.NotNull(field.TypeName);
                Assert.True(
                    field.TypeName!.StartsWith("L", StringComparison.Ordinal) || field.TypeName.StartsWith("[", StringComparison.Ordinal),
                    $"{cls.Name}.{field.Name} declares the type '{field.TypeName}', which is not a JVM type name");
            }
        }
    }

    /// <summary>Walks one decoded value and remembers every class descriptor it reaches, by name.</summary>
    private static void Collect(JavaValue value, IDictionary<string, JavaClassDesc> seen)
    {
        switch (value)
        {
            case JavaObject obj:
                Remember(obj.Class, seen);
                foreach (var field in obj.Fields) Collect(field.Value, seen);
                foreach (var custom in obj.Custom) Collect(custom, seen);
                break;
            case JavaObjectArray array:
                Remember(array.Class, seen);
                foreach (var item in array.Items) Collect(item, seen);
                break;
            case JavaPrimitiveArray numbers:
                Remember(numbers.Class, seen);
                break;
            case JavaEnum constant:
                Remember(constant.Class, seen);
                break;
            case JavaClassValue cls:
                Remember(cls.Descriptor, seen);
                break;
        }
    }

    private static void Remember(JavaClassDesc cls, IDictionary<string, JavaClassDesc> seen)
    {
        for (JavaClassDesc? current = cls; current is not null; current = current.SuperClass)
        {
            // The first sighting wins: a second descriptor of the same name in the same message would
            // mean the writer duplicated a class, and comparing either copy proves the same thing.
            seen.TryAdd(current.Name, current);
        }
    }
}
