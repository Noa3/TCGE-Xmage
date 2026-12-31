// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using System.Diagnostics;
using TCGEngine.XMage;

namespace TCGEngine.Tests;

/// <summary>
/// Refusals. The bridge reads bytes a machine on the internet chose, so every guard in
/// <see cref="JavaStreamReader"/> has to be reachable and has to fail the same way: a clear
/// <see cref="JavaStreamException"/>, quickly, without allocating what the bytes ask for.
///
/// The inputs are built as small hand-written streams, with the byte layout spelled out, because a
/// hostile stream is by definition not something the writer would produce. The truncation test takes
/// the real capture instead, so it fails the way a real socket closes.
/// </summary>
public sealed class XmageJavaStreamGuardTests
{
    private static readonly byte[] Header = { 0xAC, 0xED, 0x00, 0x05 };

    [Fact]
    public void AStreamThatDoesNotStartWithTheMagicIsRefusedWithTheBytesItSaw()
    {
        var error = Assert.Throws<JavaStreamException>(() =>
            new JavaStreamReader(new MemoryStream(new byte[] { 0xDE, 0xAD, 0x00, 0x05 })));
        Assert.Equal(JavaStreamFailure.Corrupt, error.Failure);
        Assert.Contains("AC ED 00 05", error.Message, StringComparison.Ordinal);
        Assert.Contains("DE AD", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void AStreamShorterThanItsOwnHeaderIsRefusedAsTruncated()
    {
        var error = Assert.Throws<JavaStreamException>(() => new JavaStreamReader(new MemoryStream(new byte[] { 0xAC, 0xED })));
        Assert.Equal(JavaStreamFailure.Truncated, error.Failure);
    }

    /// <summary>
    /// The capture, cut short mid-reply: everything up to the cut still reads, and the object that
    /// was in flight is reported as truncated instead of hanging or returning a half-built lobby.
    /// </summary>
    [Fact]
    public void ACaptureCutMidReplyReadsUpToTheCutAndThenReportsTruncation()
    {
        var bytes = XmageCapture.Read("wire_server_005718_1_p17171.bin");
        var cut = new byte[bytes.Length / 2];
        Array.Copy(bytes, cut, cut.Length);

        var reader = new JavaStreamReader(new MemoryStream(cut));
        var whole = XmageCapture.Objects(bytes);
        var read = 0;
        var error = Record.Exception(() =>
        {
            while (reader.TryReadObject(out var value))
            {
                // Each object read must be the same one the whole file yields at that position, or
                // the reader is inventing replies out of a half message.
                Assert.Equal(whole[read].AsObject().ClassName, value!.AsObject().ClassName);
                read++;
            }
        });

        Assert.IsType<JavaStreamException>(error);
        Assert.Equal(JavaStreamFailure.Truncated, ((JavaStreamException)error!).Failure);
        Assert.InRange(read, 4, 9);
    }

    /// <summary>An array that claims four thousand million elements is refused before anything is allocated for it.</summary>
    [Fact]
    public void AnAbsurdObjectArrayLengthIsRefusedBeforeItAllocates()
    {
        var body = ClassDescriptor("[Ljava.lang.Object;", 0x90CE589F1073296C,
            Be(unchecked((int)0xFFFFFFFF)));
        var error = Assert.Throws<JavaStreamException>(() => ReadOne(body));
        Assert.Equal(JavaStreamFailure.LimitExceeded, error.Failure);
        Assert.Contains("exceeds the limit", error.Message, StringComparison.Ordinal);
    }

    /// <summary>A <c>byte[]</c> of two gigabytes is refused by the same rule the byte budget enforces.</summary>
    [Fact]
    public void AnAbsurdByteArrayLengthIsRefusedBeforeItAllocates()
    {
        var body = ClassDescriptor("[B", 0xACF317F8060854E0, Be(0x7FFFFFFF));
        Assert.Equal(JavaStreamFailure.LimitExceeded, Assert.Throws<JavaStreamException>(() => ReadOne(body)).Failure);
    }

    /// <summary>A string whose eight-byte length is beyond the byte budget for one message.</summary>
    [Fact]
    public void AnAbsurdStringLengthIsRefusedBeforeItAllocates()
    {
        var body = new byte[] { JavaTypeCode.LongString }
            .Concat(new byte[] { 0x7F, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF })
            .ToArray();
        Assert.Equal(JavaStreamFailure.LimitExceeded, Assert.Throws<JavaStreamException>(() => ReadOne(body)).Failure);
    }

    /// <summary>
    /// A primitive array's element count is refused too. Reference ports have skipped these arrays by
    /// draining their bytes; a reader that skips must still bound what it skips, or one int asks for
    /// eight gigabytes.
    /// </summary>
    [Fact]
    public void AnAbsurdPrimitiveArrayLengthIsRefusedBeforeItAllocates()
    {
        var body = ClassDescriptor("[J", 0, Be(0x1FFF_FFFF));
        Assert.Equal(JavaStreamFailure.LimitExceeded, Assert.Throws<JavaStreamException>(() => ReadOne(body)).Failure);
    }

    /// <summary>A chain of objects a thousand levels deep is refused at the depth limit, in well under a second.</summary>
    [Fact]
    public void ADeepChainOfObjectsIsRefusedInsteadOfOverflowingTheStack()
    {
        var chain = new List<byte>();
        // One class, "Chain", declaring a single object field. The first object writes the descriptor
        // in full; every level after it names that descriptor by handle, which is what a real stream
        // does - and what makes the nesting cheap for an attacker to build.
        chain.Add(JavaTypeCode.Object);
        chain.AddRange(ClassDescriptorBytes("Chain", 0, JavaClassFlag.Serializable, new byte[]
        {
            (byte)JavaFieldType.Object, 0x00, 0x04, (byte)'n', (byte)'e', (byte)'x', (byte)'t',
            JavaTypeCode.String, 0x00, 0x01, (byte)'L',
        }, superClass: null));
        for (var level = 1; level < 1000; level++)
        {
            chain.Add(JavaTypeCode.Object);
            chain.AddRange(new byte[] { JavaTypeCode.Reference, 0x00, 0x7E, 0x00, 0x00 });
        }

        // The innermost object's field: nothing. Without the depth guard the reader would follow a
        // thousand of these and the test process would die on the stack instead of failing here.
        chain.Add(JavaTypeCode.Null);

        var stopwatch = Stopwatch.StartNew();
        var error = Assert.Throws<JavaStreamException>(() => ReadOne(chain.ToArray()));
        stopwatch.Stop();

        Assert.Equal(JavaStreamFailure.LimitExceeded, error.Failure);
        Assert.Contains("deeper than", error.Message, StringComparison.Ordinal);
        Assert.True(stopwatch.ElapsedMilliseconds < 1000, $"refusing the chain took {stopwatch.ElapsedMilliseconds} ms");
    }

    /// <summary>A superclass chain that never ends is the same attack through the class descriptor.</summary>
    [Fact]
    public void AnAbsurdSuperclassChainIsRefused()
    {
        // One object whose class inherits from a class that inherits from a class, two hundred deep.
        // A class descriptor's superclass is written where its own descriptor ends, so the chain is
        // built from the inside out and each level adds bytes around the previous one.
        var inner = ClassDescriptorBytes("Level199", 0, JavaClassFlag.Serializable, Array.Empty<byte>(), null);
        var chain = inner;
        for (var level = 198; level >= 0; level--)
        {
            chain = ClassDescriptorBytes("Level" + level, 0, JavaClassFlag.Serializable, Array.Empty<byte>(), chain);
        }

        var body = new byte[] { JavaTypeCode.Object }.Concat(chain).ToArray();
        Assert.Equal(JavaStreamFailure.LimitExceeded, Assert.Throws<JavaStreamException>(() => ReadOne(body.ToArray())).Failure);
    }

    /// <summary>A handle that was never assigned is corruption, and says which handle it was.</summary>
    [Fact]
    public void ABackReferenceToNothingIsRefusedAsCorruption()
    {
        var body = new byte[]
        {
            JavaTypeCode.String, 0x00, 0x01, (byte)'a',
            JavaTypeCode.Reference, 0x00, 0x7E, 0x00, 0xFF,
        };
        // Two values: the string that is there, and the reference to the one that never was.
        var error = Assert.Throws<JavaStreamException>(() => ReadAll(body, JavaStreamLimits.Default));
        Assert.Equal(JavaStreamFailure.Corrupt, error.Failure);
        Assert.Contains("7E00FF", error.Message, StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>A handle naming a class descriptor where a value belongs is refused rather than guessed at.</summary>
    [Fact]
    public void AClassDescriptorUsedAsAnObjectIsRefused()
    {
        // An object of class B, whose one field points back at handle 0 - which is B's own class
        // descriptor, taken as the reader takes it: before the object it describes.
        var body = new byte[] { JavaTypeCode.Object }
            .Concat(ClassDescriptorBytes("B", 0, JavaClassFlag.Serializable, new byte[]
            {
                (byte)JavaFieldType.Object, 0x00, 0x01, (byte)'x',
                JavaTypeCode.String, 0x00, 0x01, (byte)'L',
            }, null, writeEndBlockData: false))
            .Concat(new byte[]
            {
                JavaTypeCode.EndBlockData, JavaTypeCode.Null,
                JavaTypeCode.Reference, 0x00, 0x7E, 0x00, 0x00,
            })
            .ToArray();
        var error = Assert.Throws<JavaStreamException>(() => ReadOne(body));
        Assert.Equal(JavaStreamFailure.Corrupt, error.Failure);
        Assert.Contains("class descriptor", error.Message, StringComparison.Ordinal);
    }

    /// <summary>A token outside the subset is refused as unsupported, naming the token and where it was.</summary>
    [Fact]
    public void ATokenOutsideTheSubsetIsRefusedAsUnsupported()
    {
        var error = Assert.Throws<JavaStreamException>(() => ReadOne(new byte[] { 0x7B }));
        Assert.Equal(JavaStreamFailure.Unsupported, error.Failure);
        Assert.Contains("7B", error.Message, StringComparison.Ordinal);
    }

    /// <summary>An <c>Externalizable</c> class writes bytes no field list describes, so there is nothing to read reliably.</summary>
    [Fact]
    public void AnExternalizableClassIsRefusedAsUnsupported()
    {
        var body = new byte[] { JavaTypeCode.Object }
            .Concat(ClassDescriptorBytes("Evil", 0, JavaClassFlag.Externalizable, Array.Empty<byte>(), null))
            .ToArray();
        var error = Assert.Throws<JavaStreamException>(() => ReadOne(body));
        Assert.Equal(JavaStreamFailure.Unsupported, error.Failure);
        Assert.Contains("Externalizable", error.Message, StringComparison.Ordinal);
    }

    /// <summary>
    /// A class descriptor that declares more fields than any real class has (513, against the widest
    /// real class in the class contract, <c>mage.game.match.MatchOptions</c> with 29) is refused at
    /// the count, before anything is read for it.
    /// </summary>
    [Fact]
    public void AnAbsurdFieldCountIsRefused()
    {
        var body = new List<byte> { JavaTypeCode.Object, JavaTypeCode.ClassDescriptor };
        body.AddRange(new byte[] { 0x00, 0x01, (byte)'A' });
        body.AddRange(new byte[8]);
        body.Add(JavaClassFlag.Serializable);
        body.AddRange(new byte[] { 0x02, 0x01 });
        Assert.Equal(JavaStreamFailure.LimitExceeded, Assert.Throws<JavaStreamException>(() => ReadOne(body.ToArray())).Failure);
    }

    /// <summary>
    /// The name-bytes guard. A class whose field name is 60 000 characters long, used by many small
    /// objects, multiplies a small message into gigabytes of copied strings - the attack
    /// <c>java.rs:MAX_NAME_BYTES</c> was written for, ported here with the same shape.
    /// </summary>
    [Fact]
    public void FieldNamesSharedByManyObjectsAreRefusedOnceTheyPassTheBudget()
    {
        var name = new string('n', 60_000);
        var descriptor = new List<byte> { JavaTypeCode.ClassDescriptor };
        descriptor.AddRange(new byte[] { 0x00, 0x01, (byte)'A' });
        descriptor.AddRange(new byte[8]);
        descriptor.Add(JavaClassFlag.Serializable);
        descriptor.AddRange(new byte[] { 0x00, 0x01 });
        descriptor.Add((byte)JavaFieldType.Byte);
        descriptor.AddRange(new byte[] { (byte)(name.Length >> 8), (byte)name.Length });
        descriptor.AddRange(System.Text.Encoding.ASCII.GetBytes(name));
        descriptor.Add(JavaTypeCode.EndBlockData);
        descriptor.Add(JavaTypeCode.Null);

        var body = new List<byte>();
        for (var index = 0; index < 200; index++)
        {
            body.Add(JavaTypeCode.Object);
            body.AddRange(index == 0 ? descriptor.ToArray() : new byte[]
            {
                JavaTypeCode.Reference, 0x00, 0x7E, 0x00, 0x00,
            });

            // The one byte field's value.
            body.Add(0x07);
        }

        // A budget one tenth of the objects' need: the first objects read, then the guard fires.
        var limits = new JavaStreamLimits(maxNameBytes: 300_000);
        var error = Assert.Throws<JavaStreamException>(() => ReadAll(body.ToArray(), limits));
        Assert.Equal(JavaStreamFailure.LimitExceeded, error.Failure);
        Assert.Contains("field names", error.Message, StringComparison.Ordinal);
    }

    /// <summary>A message bigger than the byte budget is refused, and the budget is per message.</summary>
    [Fact]
    public void AMessageOverTheByteBudgetIsRefused()
    {
        // A TC_STRING that declares its full 65 535 bytes of text.
        var body = new byte[] { JavaTypeCode.String, 0xFF, 0xFF }.Concat(Enumerable.Repeat((byte)'x', ushort.MaxValue)).ToArray();
        Assert.Equal(JavaStreamFailure.LimitExceeded,
            Assert.Throws<JavaStreamException>(() => ReadOne(body, new JavaStreamLimits(maxBytes: 4096))).Failure);

        // The budget starts again at the next message, which is what lets a long session of ordinary
        // messages run forever without tripping it.
        var framing = new byte[] { JavaTypeCode.BlockData, 0x01, 0x16, JavaTypeCode.Reset };
        var two = Header.Concat(framing).Concat(body).Concat(framing).Concat(body).ToArray();
        var reader = new JavaStreamReader(new MemoryStream(two), new JavaStreamLimits(maxBytes: 70_000));
        Assert.Equal(0x16, reader.ReadTransportByte());
        Assert.NotNull(reader.ReadObject());
        Assert.Equal(0x16, reader.ReadTransportByte());
        Assert.NotNull(reader.ReadObject());
        Assert.False(reader.TryReadObject(out _));
    }

    /// <summary>
    /// A block-data chunk that opens a message but holds more than the version byte is refused where
    /// the strict reader is used, because the bytes left over belong to no field the reader knows.
    /// </summary>
    [Fact]
    public void FramingBytesNobodyReadsAreRefusedInsteadOfBeingSkippedBySilence()
    {
        var bytes = Header.Concat(new byte[] { JavaTypeCode.BlockData, 0x02, 0x16, 0x16, JavaTypeCode.Reset })
            .Concat(new byte[] { JavaTypeCode.String, 0x00, 0x01, (byte)'a' })
            .ToArray();
        var reader = new JavaStreamReader(new MemoryStream(bytes));
        Assert.Equal(0x16, reader.ReadTransportByte());
        var error = Assert.Throws<JavaStreamException>(() => reader.ReadObject());
        Assert.Contains("bytes are left in a remoting block", error.Message, StringComparison.Ordinal);

        // The replay reader is the tolerant one and surfaces the same chunk as framing.
        var frames = new List<JavaStreamFrame>();
        var replay = new JavaStreamReader(new MemoryStream(Header.Concat(new byte[] { JavaTypeCode.BlockData, 0x02, 0x16, 0x16 }).ToArray()));
        while (replay.TryReadFrame(out var frame) && frame.Kind != JavaStreamFrameKind.EndOfStream) frames.Add(frame);
        Assert.Equal(new byte[] { 0x16, 0x16 }, Assert.Single(frames).Framing);
    }

    /// <summary>
    /// A stream reset must empty the handle table: a reference to something from before the reset is
    /// unknown, not the object it used to name.
    /// </summary>
    [Fact]
    public void AReferenceAcrossAStreamResetIsRefused()
    {
        var bytes = Header.Concat(new byte[]
        {
            JavaTypeCode.String, 0x00, 0x01, (byte)'a',
            JavaTypeCode.Reset,
            JavaTypeCode.Reference, 0x00, 0x7E, 0x00, 0x00,
        }).ToArray();
        var reader = new JavaStreamReader(new MemoryStream(bytes));
        reader.ReadObject();
        var error = Assert.Throws<JavaStreamException>(() => reader.ReadObject());
        Assert.Equal(JavaStreamFailure.Corrupt, error.Failure);
        Assert.Contains("never read", error.Message, StringComparison.Ordinal);
    }

    /// <summary>A block-data header inside an object is content; a truncated one is not.</summary>
    [Fact]
    public void ATruncatedBlockDataChunkIsRefusedAsTruncated()
    {
        // A chunk that promises 64 bytes and holds one. The byte that is there is handed back - it is
        // a real byte of a real chunk - and the promise runs out on the next one.
        var bytes = Header.Concat(new byte[] { JavaTypeCode.BlockData, 0x40, 0x01 }).ToArray();
        var reader = new JavaStreamReader(new MemoryStream(bytes));
        Assert.Equal(0x01, reader.ReadTransportByte());
        var error = Assert.Throws<JavaStreamException>(() => reader.ReadTransportByte());
        Assert.Equal(JavaStreamFailure.Truncated, error.Failure);
        Assert.Contains("the stream ended", error.Message, StringComparison.Ordinal);
    }

    // ---- builders --------------------------------------------------------

    /// <summary>Reads one object from a body of Java bytes, after the header and a stream reset.</summary>
    private static JavaValue ReadOne(byte[] body, JavaStreamLimits? limits = null)
    {
        var bytes = Header.Concat(new byte[] { JavaTypeCode.Reset }).Concat(body).ToArray();
        return new JavaStreamReader(new MemoryStream(bytes), limits).ReadObject();
    }

    private static void ReadAll(byte[] body, JavaStreamLimits? limits = null)
    {
        var bytes = Header.Concat(new byte[] { JavaTypeCode.Reset }).Concat(body).ToArray();
        var reader = new JavaStreamReader(new MemoryStream(bytes), limits);
        while (reader.TryReadObject(out _))
        {
            // Draining is the point: the guard has to fire while the caller keeps reading.
        }
    }

    /// <summary>An array of the given class name, its class descriptor written out, followed by the given length and no payload.</summary>
    private static byte[] ClassDescriptor(string className, ulong uid, params byte[] length)
    {
        var descriptor = ClassDescriptorBytes(className, uid, JavaClassFlag.Serializable, Array.Empty<byte>(), null);
        return new byte[] { JavaTypeCode.Array }.Concat(descriptor).Concat(length).ToArray();
    }

    private static byte[] ClassDescriptorBytes(
        string className,
        ulong uid,
        byte flags,
        byte[] fieldBytes,
        byte[]? superClass,
        bool writeEndBlockData = true)
    {
        var bytes = new List<byte> { JavaTypeCode.ClassDescriptor };
        bytes.AddRange(new byte[] { (byte)(className.Length >> 8), (byte)className.Length });
        bytes.AddRange(System.Text.Encoding.ASCII.GetBytes(className));
        for (var shift = 56; shift >= 0; shift -= 8) bytes.Add((byte)(uid >> shift));
        bytes.Add(flags);
        // The field count is a big-endian unsigned short, which is the one byte order in this format
        // that is not obvious from the bytes themselves.
        var count = (ushort)(fieldBytes.Length == 0 ? 0 : 1);
        bytes.Add((byte)(count >> 8));
        bytes.Add((byte)count);
        bytes.AddRange(fieldBytes);
        if (writeEndBlockData) bytes.Add(JavaTypeCode.EndBlockData);
        bytes.AddRange(superClass ?? new byte[] { JavaTypeCode.Null });
        return bytes.ToArray();
    }

    private static byte[] Be(int value)
        => new[] { (byte)(value >> 24), (byte)(value >> 16), (byte)(value >> 8), (byte)value };
}
