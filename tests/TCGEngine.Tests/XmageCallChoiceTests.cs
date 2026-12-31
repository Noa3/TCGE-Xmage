// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using System.Buffers.Binary;
using TCGEngine.XMage;

namespace TCGEngine.Tests;

/// <summary>
/// The answers a player makes, written as bytes and read back - including the class descriptor in
/// front of each one, which is what a server matches before it looks at the value.
/// </summary>
/// <remarks>
/// <para>
/// A wrong value would be a wrong move; a wrong descriptor is worse, because the server never gets to
/// the value: Java refuses to deserialize a class whose name, UID or field table does not agree with
/// the class on its own side, and it says so in a log line nobody at the table sees. So each answer
/// here is written, read back, and its descriptor bytes compared with the definition - the Java source
/// for <c>mage.constants.ManaType</c> and <c>mage.constants.PlayerAction</c> (see
/// <c>XmageJavaSourceContractTests</c>), the capture and its contract file for the boxed JDK types.
/// </para>
/// <para>
/// Everything below is bytes this bridge produced in memory. No server was contacted, and the shapes
/// come from <c>Mage.Common/src/main/java/mage/interfaces/MageServer.java:111-127</c> - the interface
/// the server implements - not from a capture of a game, because there is none.
/// </para>
/// </remarks>
public sealed class XmageCallChoiceTests
{
    private static readonly Guid GameId = Guid.Parse("33333333-3333-3333-3333-333333333333");
    private static readonly Guid PlayerId = Guid.Parse("11111111-1111-1111-1111-111111111111");
    private const string Session = "c0ffee00-beef-beef-beef-000000000001";

    // ---- one answer, one typed parameter, read back -----------------------------------------

    [Theory]
    [InlineData(AnswerKind.Uuid)]
    [InlineData(AnswerKind.Refresh)]
    [InlineData(AnswerKind.True)]
    [InlineData(AnswerKind.False)]
    [InlineData(AnswerKind.Number)]
    [InlineData(AnswerKind.Text)]
    [InlineData(AnswerKind.Cancel)]
    [InlineData(AnswerKind.Special)]
    public void AnAnswerIsWrittenAsTheClassTheInterfaceDeclaresAndReadsBackUnchanged(AnswerKind kind)
    {
        var (value, signature) = Build(kind).ToArgument();
        var read = WriteRead(value);

        Assert.Equal(signature, read is JavaObject obj ? obj.ClassName : signature);
        switch (kind)
        {
            case AnswerKind.Uuid:
                Assert.True(read is JavaObject uuid && uuid.TryGetGuid(out var back) && back == PlayerId);
                Assert.Equal("java.util.UUID", signature);
                break;
            case AnswerKind.Refresh:
                // "ask me again" is a genuine Java null, not an empty id: XMage decides on null.
                Assert.Equal(JavaKind.Null, read.Kind);
                Assert.Equal("java.util.UUID", signature);
                break;
            case AnswerKind.True:
            case AnswerKind.False:
                var expected = kind == AnswerKind.True;
                Assert.Equal("java.lang.Boolean", signature);
                Assert.IsType<JavaObject>(read);
                Assert.Equal(expected, Assert.IsType<JavaBoolean>(((JavaObject)read).Field("value")).Value);
                break;
            case AnswerKind.Number:
                Assert.Equal("java.lang.Integer", signature);
                Assert.Equal(3, Assert.IsType<JavaInteger>(((JavaObject)read).Field("value")).Value);
                break;
            case AnswerKind.Text:
                Assert.Equal("java.lang.String", signature);
                Assert.Equal("cr", read.AsText());
                break;
            case AnswerKind.Special:
                Assert.Equal("java.lang.String", signature);
                Assert.Equal("#cr", read.AsText());
                break;
            case AnswerKind.Cancel:
                Assert.Equal("java.lang.String", signature);
                Assert.Equal(JavaKind.Null, read.Kind);
                break;
        }
    }

    [Fact]
    public void AManaAnswerCarriesTheMagesEnumConstantInTheFourthParameter()
    {
        var call = XmageChoices.Answer(
            Prompt(XmagePromptKind.PlayMana), XmageAnswer.Mana("RED", PlayerId), GameId, Session);

        Assert.Equal("sendPlayerManaType", call.Method);
        Assert.Equal(
            new[] { "java.util.UUID", "java.util.UUID", "java.lang.String", "mage.constants.ManaType" },
            call.Arguments.Select(argument => argument.Signature));

        var constant = (JavaEnum)WriteRead(call.Arguments[3].Value);
        Assert.Equal("mage.constants.ManaType", constant.Class.Name);
        Assert.Equal("RED", constant.Name);
        Assert.True(constant.Class.IsEnumClass);
        // Java states an enum's UID as 0 and marks the descriptor with the enum flag (XmageClassContractTests
        // pins the same reading against the capture).
        Assert.Equal(0UL, constant.Class.SerialVersionUid);
        Assert.Equal((byte)(JavaClassFlag.Serializable | JavaClassFlag.Enum), constant.Class.Flags);
    }

    [Fact]
    public void APlayerActionCarriesItsConstantAndWhateverDataThatActionTakes()
    {
        var concede = XmageChoices.Action("CONCEDE", GameId, Session);
        Assert.Equal("sendPlayerAction", concede.Method);
        Assert.Equal(
            new[] { "mage.constants.PlayerAction", "java.util.UUID", "java.lang.String", "java.lang.Object" },
            concede.Arguments.Select(argument => argument.Signature));
        Assert.Equal("CONCEDE", ((JavaEnum)WriteRead(concede.Arguments[0].Value)).Name);
        Assert.Equal(JavaKind.Null, WriteRead(concede.Arguments[3].Value).Kind);

        // A rollback names how many turns, as a boxed Integer inside the Object parameter.
        var rollback = XmageChoices.Action("ROLLBACK_TURNS", GameId, Session, XmageCalls.Boxed(2), "java.lang.Integer");
        var data = (JavaObject)WriteRead(rollback.Arguments[3].Value);
        Assert.Equal("java.lang.Integer", data.ClassName);
        Assert.Equal(2, data.Field("value").AsInteger());
    }

    // ---- the descriptor bytes, exactly as a server's readObject would meet them -------------

    [Theory]
    [InlineData(AnswerKind.Uuid)]
    [InlineData(AnswerKind.True)]
    [InlineData(AnswerKind.Number)]
    public void TheWrittenDescriptorIsTheNameUidFlagsAndFieldTableTheDefinitionStates(AnswerKind kind)
    {
        var value = Build(kind).ToArgument().Value;
        var cls = Assert.IsType<JavaObject>(value).Class;
        var bytes = Write(value);
        var expected = DescriptorBytes(cls);

        // The descriptor is the first thing after TC_OBJECT, and it must be there in full: a server
        // that sees a name it knows with a UID it does not has already refused the call.
        var offset = IndexOf(bytes, new byte[] { JavaTypeCode.Object }) + 1;
        Assert.True(offset > 0);
        Assert.Equal(expected, bytes[offset..(offset + expected.Length)]);
    }

    [Fact]
    public void TheBoxedAnswerClassesAreTheOnesTheCapturedContractFileLists()
    {
        // java.util.UUID, Boolean and Integer carry the answers; their Java source is the JDK and not in
        // this clone, so the authority is tests/fixtures/xmage/xmage-java-classes.txt - the schema a
        // working client wrote, which XmageClassContractTests compares with the capture byte for byte.
        // What this test adds is that the answer side uses exactly those entries and no others: name,
        // UID, flags and the whole field table.
        foreach (var cls in new[] { XmageClasses.Uuid, XmageClasses.Boolean, XmageClasses.Integer })
        {
            var entry = XmageCaptureContract.Entry(cls.Name);
            Assert.Equal(cls.SerialVersionUid, entry.Uid);
            Assert.Equal(cls.Flags, entry.Flags);
            Assert.Equal(cls.IsPartial, entry.Partial);
            Assert.Equal(
                cls.AllFields.Select(field => $"{field.TypeCode} {field.TypeName ?? "-"} {field.Name}"),
                entry.Fields.Select(field => $"{field.TypeCode} {field.TypeName ?? "-"} {field.Name}"));
        }
    }

    // ---- which prompt takes which answer ----------------------------------------------------

    [Fact]
    public void EachPromptKindIsAnsweredOnTheMethodTheServerDeclares()
    {
        var expected = new Dictionary<XmagePromptKind, string>
        {
            [XmagePromptKind.Ask] = "sendPlayerBoolean",
            [XmagePromptKind.ChoosePile] = "sendPlayerBoolean",
            [XmagePromptKind.PlayXMana] = "sendPlayerBoolean",
            [XmagePromptKind.Target] = "sendPlayerUUID",
            [XmagePromptKind.Select] = "sendPlayerUUID",
            [XmagePromptKind.PlayMana] = "sendPlayerUUID",
            [XmagePromptKind.ChooseAbility] = "sendPlayerUUID",
            [XmagePromptKind.ChooseChoice] = "sendPlayerString",
            [XmagePromptKind.GetMultiAmount] = "sendPlayerString",
            [XmagePromptKind.GetAmount] = "sendPlayerInteger",
        };

        foreach (var (kind, method) in expected)
        {
            Assert.Equal(method, XmageChoices.MethodFor(kind));
        }

        // Nothing is defined for a kind this build has not mapped, and that is a refusal rather than a
        // default - see APromptKindThisBuildDoesNotModelIsReportedAndNeverGuessed.
        Assert.Throws<XmageUnmappedPromptException>(() => XmageChoices.MethodFor(XmagePromptKind.Unmapped));
    }

    [Fact]
    public void AnAnswerIsSentOnTheCallItsPromptExpects()
    {
        var call = XmageChoices.Answer(Prompt(XmagePromptKind.Ask), XmageAnswer.YesNo(true), GameId, Session);
        Assert.Equal("sendPlayerBoolean", call.Method);
        Assert.Equal(new[] { "java.util.UUID", "java.lang.String", "java.lang.Boolean" },
            call.Arguments.Select(argument => argument.Signature));
        Assert.True(((JavaBoolean)((JavaObject)WriteRead(call.Arguments[2].Value)).Field("value")).Value);

        var target = XmageChoices.Answer(
            Prompt(XmagePromptKind.Target, cards: new[] { CardOf(PlayerId) }),
            XmageAnswer.Choose(PlayerId), GameId, Session);
        Assert.Equal("sendPlayerUUID", target.Method);
        Assert.True(((JavaObject)WriteRead(target.Arguments[2].Value)).TryGetGuid(out var id) && id == PlayerId);
    }

    [Fact]
    public void AWrongAnswerForAPromptIsRefusedBeforeItGoesOut()
    {
        // A number is not an answer to a yes/no question.
        var wrongShape = Assert.Throws<XmageProtocolException>(
            () => XmageChoices.Answer(Prompt(XmagePromptKind.Ask), XmageAnswer.Amount(3), GameId, Session));
        Assert.Contains("sendPlayerBoolean", wrongShape.Message);

        // A number outside the bounds the server stated.
        var outOfRange = Assert.Throws<XmageProtocolException>(
            () => XmageChoices.Answer(
                Prompt(XmagePromptKind.GetAmount, amount: new XmageAmount("discard?", 0, 3, 0)),
                XmageAnswer.Amount(9), GameId, Session));
        Assert.Contains("between 0 and 3", outOfRange.Message);

        // A key the dialog never offered.
        var unknownKey = Assert.Throws<XmageProtocolException>(
            () => XmageChoices.Answer(
                Prompt(XmagePromptKind.ChooseChoice, choice: new XmageChoice(
                    "mage.choices.ChoiceImpl", "Choose", "",
                    new[] { new XmageChoiceItem("cr", "Creature", KeyChoice: true) },
                    UsesBareChoices: false, Required: true, SearchEnabled: true, "TEXT",
                    new Dictionary<string, XmageChoiceHint>(), new Dictionary<string, int>(),
                    SpecialEnabled: false, "", "", SpecialCanBeEmpty: false, ManaColorChoice: false, null, null)),
                XmageAnswer.Item("zz"), GameId, Session));
        Assert.Contains("one of cr", unknownKey.Message);

        // An object the target window does not contain.
        var foreignObject = Assert.Throws<XmageProtocolException>(
            () => XmageChoices.Answer(
                Prompt(XmagePromptKind.Target, cards: new[] { CardOf(PlayerId) }),
                XmageAnswer.Choose(Guid.NewGuid()), GameId, Session));
        Assert.Contains("one of the objects", foreignObject.Message);

        // A multi-amount answer whose row count does not match the rows asked for.
        var rows = new[] { new XmageAmount("red", 0, 2, 0), new XmageAmount("green", 0, 2, 0) };
        Assert.True(XmageChoices.Accepts(Prompt(XmagePromptKind.GetMultiAmount, amounts: rows), XmageAnswer.Items(new[] { 1, 2 })));
        Assert.False(XmageChoices.Accepts(Prompt(XmagePromptKind.GetMultiAmount, amounts: rows), XmageAnswer.Items(new[] { 1 })));
    }

    [Fact]
    public void CancellingAndTheSpecialAnswerTravelAsTextTheWayTheServerReadsThem()
    {
        var cancel = XmageAnswer.Cancel();
        Assert.Equal("sendPlayerString", cancel.Method);
        Assert.Equal(JavaKind.Null, WriteRead(cancel.ToArgument().Value).Kind);
        Assert.True(XmageChoices.Accepts(
            Prompt(XmagePromptKind.ChooseChoice, choice: Choice(required: false)), cancel));
        Assert.False(XmageChoices.Accepts(
            Prompt(XmagePromptKind.ChooseChoice, choice: Choice(required: true)), cancel));

        // The special row is the same call with the `#` prefix, which is how the reference client marks
        // an answer that went through the dialog's special button (xmage-rust/src/game.rs:523-529).
        var special = XmageAnswer.Item("cr", special: true);
        Assert.Equal("#cr", special.Text);
        Assert.True(XmageChoices.Accepts(
            Prompt(XmagePromptKind.ChooseChoice, choice: Choice(special: true)), special));
    }

    [Fact]
    public void TheDoneAnswerOfASelectPromptIsTheIntegerTheServerTreatsAsFinished()
    {
        Assert.Equal("sendPlayerInteger", XmageAnswer.Done.Method);
        Assert.Equal(0, XmageAnswer.Done.IntegerValue);
        var mana = XmageChoices.Action("MANA_AUTO_PAYMENT_ON", GameId, Session);
        Assert.Equal("MANA_AUTO_PAYMENT_ON", ((JavaEnum)WriteRead(mana.Arguments[0].Value)).Name);
    }

    [Fact]
    public void AnUnknownManaColourIsRefusedBeforeAnythingIsWritten()
    {
        Assert.Throws<XmageProtocolException>(() => XmageAnswer.Mana("PINK"));
        Assert.Throws<XmageProtocolException>(() => XmageChoices.ManaType("TAURIC"));
    }

    // ---- helpers ---------------------------------------------------------------------------

    public enum AnswerKind { Uuid, Refresh, True, False, Number, Text, Cancel, Special }

    private static XmageAnswer Build(AnswerKind kind) => kind switch
    {
        AnswerKind.Uuid => XmageAnswer.Choose(PlayerId),
        AnswerKind.Refresh => XmageAnswer.Refresh(),
        AnswerKind.True => XmageAnswer.YesNo(true),
        AnswerKind.False => XmageAnswer.YesNo(false),
        AnswerKind.Number => XmageAnswer.Amount(3),
        AnswerKind.Text => XmageAnswer.Item("cr"),
        AnswerKind.Cancel => XmageAnswer.Cancel(),
        _ => XmageAnswer.Item("cr", special: true),
    };

    private static XmagePrompt Prompt(
        XmagePromptKind kind,
        IReadOnlyList<XmageCard>? cards = null,
        XmageAmount? amount = null,
        IReadOnlyList<XmageAmount>? amounts = null,
        XmageChoice? choice = null)
        => new(
            kind, kind.ToString(), "the question", null, choice,
            cards ?? Array.Empty<XmageCard>(), Array.Empty<XmageCard>(), Array.Empty<Guid>(),
            Required: false, amount?.Min, amount?.Max, amount,
            amounts ?? Array.Empty<XmageAmount>(),
            new Dictionary<Guid, string>(),
            new Dictionary<string, string>(StringComparer.Ordinal), null,
            new Dictionary<string, JavaValue>(StringComparer.Ordinal));

    private static XmageChoice Choice(bool required = true, bool special = false)
        => new(
            "mage.choices.ChoiceImpl", "Choose", "",
            new[] { new XmageChoiceItem("cr", "Creature", KeyChoice: true) },
            UsesBareChoices: false, Required: required, SearchEnabled: true, "TEXT",
            new Dictionary<string, XmageChoiceHint>(), new Dictionary<string, int>(),
            SpecialEnabled: special, "Reveal", "", SpecialCanBeEmpty: false, ManaColorChoice: false, null, null);

    private static XmageCard CardOf(Guid id)
        => new("mage.view.CardView", id, "M19", "12", "Mountain", "Mountain", "Mountain",
            Array.Empty<string>(), "0", "1", "", "", "", "", "", 0,
            new[] { "LAND" }, Array.Empty<string>(), Array.Empty<string>(), "", null, null,
            false, false, false, false, 0, null, Array.Empty<Guid>(), false, null, null, null, "",
            false, false, false, false, "", null, false, false, false, false,
            XmagePlayable.None, Array.Empty<XmageCounter>(), Array.Empty<Guid>(), "", "", false);

    private static byte[] Write(JavaValue value)
    {
        var bytes = new MemoryStream();
        var writer = new JavaStreamWriter(bytes);
        writer.WriteStreamHeader();
        writer.WriteValue(value);
        return bytes.ToArray();
    }

    private static JavaValue WriteRead(JavaValue value)
    {
        var stream = new MemoryStream(Write(value), writable: false);
        var read = new JavaStreamReader(stream).ReadObject();
        Assert.Equal(stream.Length, stream.Position);
        return read;
    }

    /// <summary>
    /// The bytes a Java writer puts between <c>TC_OBJECT</c> and the field values: the class descriptor
    /// chain, with each class's name, UID, flags and field table, ending in the annotation marker and
    /// the superclass. The layout is the one the capture pins - <c>XmageJavaStreamGuardTests</c> writes
    /// the same bytes for the reader, and <c>XmageJavaStreamReplayTests</c> shows the writer reproduces
    /// a live client's stream byte for byte - so this test states the format itself instead of letting
    /// the writer agree only with itself.
    /// </summary>
    private static byte[] DescriptorBytes(JavaClassDesc cls)
    {
        var bytes = new List<byte>();

        void WriteName(string text)
        {
            var encoded = System.Text.Encoding.UTF8.GetBytes(text);
            bytes.Add((byte)(encoded.Length >> 8));
            bytes.Add((byte)encoded.Length);
            bytes.AddRange(encoded);
        }

        void WriteToken(string text)
        {
            bytes.Add(JavaTypeCode.String);
            WriteName(text);
        }

        void WriteDescriptor(JavaClassDesc current)
        {
            bytes.Add(JavaTypeCode.ClassDescriptor);
            WriteName(current.Name);
            var uid = new byte[8];
            BinaryPrimitives.WriteInt64BigEndian(uid, unchecked((long)current.SerialVersionUid));
            bytes.AddRange(uid);
            bytes.Add(current.Flags);
            var count = new byte[2];
            BinaryPrimitives.WriteUInt16BigEndian(count, (ushort)current.Fields.Count);
            bytes.AddRange(count);
            foreach (var field in current.Fields)
            {
                // A field's name and type are written as bare modified-UTF-8 with a two-byte length,
                // not as a TC_STRING token: inside a class descriptor Java writes them with
                // BlockDataOutputStream.writeUTF, which is the un-tokened form.
                bytes.Add((byte)field.TypeCode);
                WriteName(field.Name);
                if (field.IsReference) WriteName(field.TypeName!);
            }

            bytes.Add(JavaTypeCode.EndBlockData);
            if (current.SuperClass is { } parent) WriteDescriptor(parent);
            else bytes.Add(JavaTypeCode.Null);
        }

        WriteDescriptor(cls);
        return bytes.ToArray();
    }

    private static int IndexOf(byte[] haystack, byte[] needle, int from = 0)
    {
        for (var index = from; index <= haystack.Length - needle.Length; index++)
        {
            var found = true;
            for (var inner = 0; inner < needle.Length; inner++)
            {
                if (haystack[index + inner] != needle[inner]) { found = false; break; }
            }

            if (found) return index;
        }

        return -1;
    }
}

/// <summary>
/// One entry of <c>tests/fixtures/xmage/xmage-java-classes.txt</c>: the class line plus its field
/// lines, read for the classes whose Java source is the JDK and so is not in the clone.
/// </summary>
file static class XmageCaptureContract
{
    public sealed record ClassEntry(
        string Name, ulong Uid, byte Flags, bool Partial,
        IReadOnlyList<(char TypeCode, string? TypeName, string Name)> Fields);

    public static ClassEntry Entry(string className)
    {
        var path = Path.Combine(FindRoot(), "tests", "fixtures", "xmage", "xmage-java-classes.txt");
        var lines = File.ReadAllLines(path);
        var index = Array.FindIndex(lines, line => line.StartsWith($"class {className} ", StringComparison.Ordinal));
        if (index < 0) throw new FileNotFoundException($"the contract file lists no {className}", path);
        var header = lines[index].Split(' ', StringSplitOptions.RemoveEmptyEntries);
        var fields = new List<(char, string?, string)>();
        for (var next = index + 1; next < lines.Length && lines[next].StartsWith("field ", StringComparison.Ordinal); next++)
        {
            var parts = lines[next].Split(' ', StringSplitOptions.RemoveEmptyEntries);
            var descriptor = parts[2];
            var typeCode = descriptor[0];
            var typeName = typeCode is 'L' or '[' ? descriptor : null;
            fields.Add((typeCode, typeName, parts[1]));
        }

        return new ClassEntry(className, Convert.ToUInt64(header[2], 16), Convert.ToByte(header[3], 16),
            fields.Count == 0 && header.Length > 4 && header[4] == "-", fields);
    }

    private static string FindRoot()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null && !Directory.Exists(Path.Combine(directory.FullName, "tests", "fixtures", "xmage")))
        {
            directory = directory.Parent;
        }

        return directory?.FullName ?? throw new DirectoryNotFoundException("the repository root, with tests/fixtures/xmage, is not above the test binaries");
    }
}
