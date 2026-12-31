// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.XMage;

namespace TCGEngine.Tests;

/// <summary>Every collection class of the Java library, in bytes a JDK 17 wrote (<c>tools/xmage/CollectionSamples.java</c>).</summary>
/// <remarks>XMage declares its fields as List, Set and Map, so any of these may arrive; one unread class loses the whole push.</remarks>
public sealed class XmageJavaCollectionTests
{
    public static TheoryData<string> Cases()
    {
        var cases = new TheoryData<string>();
        foreach (var name in Samples().Keys) cases.Add(name);
        return cases;
    }

    [Theory]
    [MemberData(nameof(Cases))]
    public void EveryCollectionClassOfJavaIsRead(string name)
    {
        var value = Read(Samples()[name]);
        var count = name[5] - '0';
        var letters = new[] { "a", "b" }.Take(count).ToArray();
        if (name.StartsWith("items", StringComparison.Ordinal))
        {
            Assert.True(JavaCollections.TryItems(value, out var items), value.ClassName);
            Assert.False(JavaCollections.TryEntries(value, out _));
            Assert.Equal(letters, items.Select(item => item.AsText()).OrderBy(text => text, StringComparer.Ordinal));
            return;
        }

        Assert.True(JavaCollections.TryEntries(value, out var entries), value.ClassName);
        Assert.False(JavaCollections.TryItems(value, out _));
        Assert.Equal(letters, entries.Select(entry => entry.Key.AsText()).OrderBy(text => text, StringComparer.Ordinal));
        Assert.All(entries, entry => Assert.Equal(entry.Key.AsText() == "a" ? "1" : "2", entry.Value.AsText()));
    }

    [Fact]
    public void WhatIsNoCollectionIsNotReadAsAnEmptyOne()
    {
        Assert.False(JavaCollections.TryItems(JavaValue.Text("a"), out _));
        Assert.False(JavaCollections.TryItems(XmageCalls.Uuid(Guid.NewGuid()), out _));
        Assert.False(JavaCollections.TryItems(JavaValue.Null, out _));
        Assert.False(JavaCollections.TryEntries(null, out _));
    }

    private static Dictionary<string, byte[]> Samples()
        => XmageCapture.ReadText("java-collections.txt").Split('\n', StringSplitOptions.RemoveEmptyEntries)
            .Select(line => line.Split('\t')).ToDictionary(parts => parts[0], parts => Convert.FromBase64String(parts[1]));

    private static JavaValue Read(byte[] bytes)
    {
        using var stream = new MemoryStream(bytes, writable: false);
        var value = new JavaStreamReader(stream).ReadObject();
        Assert.Equal(stream.Length, stream.Position);
        return value;
    }
}
