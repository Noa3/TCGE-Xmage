// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.XMage;
using Xunit.Abstractions;

namespace TCGEngine.Tests;

/// <summary>
/// Skips the source-tree gate with a stated reason when the XMage clone is not on disk, so a machine
/// without it reports "skipped" rather than a green run that checked nothing.
/// </summary>
public sealed class XmageJavaSourceFactAttribute : FactAttribute
{
    public XmageJavaSourceFactAttribute()
    {
        if (!XmageJavaSource.Available)
        {
            Skip = "the XMage Java sources are not at scratch/xmage-bridge/mage-src; the class contract "
                + "cannot be compared with the definitions that define it. Nothing was checked.";
        }
    }
}

/// <summary>
/// The class contract of the game messages, checked against the Java sources that define the protocol.
/// </summary>
/// <remarks>
/// <para>
/// <b>Why this gate exists next to the capture-based one.</b> <c>XmageClassContractTests</c> proves the
/// lobby catalog against bytes a real server sent - the strongest evidence there is. Those bytes are a
/// lobby: <c>tests/fixtures/xmage/2026-12-11-beta/</c> holds no game, never carried a
/// <c>mage.view.GameView</c>, and cannot be stretched into proof of a game class. For the game half the
/// only authority on this machine is the Java source of the same XMage version the server runs - the
/// clone reports 1.4.63 at the commit <see cref="XmageJavaSource.Revision"/>, and the captures' server
/// states <c>1.4.63-V2</c> - so that is what this test reads.
/// </para>
/// <para>
/// <b>What a mismatch means.</b> Not a crash. A field the server no longer has, or a UID that moved, is
/// a message the server refuses to read or reads with a default in the wrong place - which in a game
/// shows up as a life total that never changes, the kind of fault a bridge can carry for hours.
/// </para>
/// <para>
/// <b>Never vacuous.</b> Each test asserts how many classes it compared, so a contract table that
/// silently lost its entries cannot turn the gate green. When the clone is absent the tests skip with
/// the reason in the skip message.
/// </para>
/// </remarks>
public sealed class XmageJavaSourceContractTests
{
    private readonly ITestOutputHelper _output;

    public XmageJavaSourceContractTests(ITestOutputHelper output) => _output = output;

    /// <summary>
    /// Every entry of <see cref="XmageGameClasses.Contract"/> agrees with its Java file on name, kind,
    /// UID, parent and the ordered list of serialized fields.
    /// </summary>
    [XmageJavaSourceFact]
    public void EveryGameClassAgreesWithTheJavaSourceThatDefinesIt()
    {
        var problems = new List<string>();
        var computed = new List<string>();
        var checkedCount = 0;
        foreach (var entry in XmageGameClasses.Contract)
        {
            var source = XmageJavaSource.Read(entry.SourcePath)
                ?? throw new InvalidOperationException($"{entry.SourcePath} declared no class");
            var declared = source.Classes.FirstOrDefault(candidate => candidate.Name == entry.Class.Name)
                ?? throw new InvalidOperationException($"{entry.SourcePath} declares no {entry.Class.Name}");
            checkedCount++;

            if (entry.EnumClass != (declared.Kind == "enum"))
            {
                problems.Add($"{entry.Class.Name}: the catalog says enum={entry.EnumClass}, "
                    + $"{entry.SourcePath} says '{declared.Kind}'");
            }

            if (declared.SerialVersionUid is { } uid)
            {
                if (entry.Uid != UidSource.Declared && !entry.EnumClass)
                {
                    problems.Add($"{entry.Class.Name}: the catalog marks the UID computed, the source declares {uid}");
                }

                if (!entry.EnumClass && uid != entry.Class.SerialVersionUid)
                {
                    problems.Add($"{entry.Class.Name}: UID {entry.Class.SerialVersionUid:x16} in the catalog, "
                        + $"{uid:x16} in the source");
                }
            }
            else if (entry.Uid == UidSource.Declared && !entry.EnumClass)
            {
                problems.Add($"{entry.Class.Name}: the catalog states a UID, {entry.SourcePath} declares none "
                    + "- the JVM computes it, so no client can write that class");
            }
            else if (entry.Uid == UidSource.Computed)
            {
                computed.Add(entry.Class.Name);
                if (entry.Class.SerialVersionUid != 0)
                {
                    problems.Add($"{entry.Class.Name}: a computed UID must be held as 0, got {entry.Class.SerialVersionUid:x16}");
                }
            }

            if (entry.EnumClass)
            {
                // An enum source says no `extends` at all - every enum implicitly extends
                // java.lang.Enum, and that is the class Java writes its field layout against, so the
                // catalog records it and the source cannot confirm it. The catalog is checked to say
                // exactly that one name.
                if (entry.SuperName != "java.lang.Enum" || entry.Class.SuperClass?.Name != "java.lang.Enum")
                {
                    problems.Add($"{entry.Class.Name}: an enum class must be catalogued under java.lang.Enum");
                }
            }
            else if (declared.SuperName != entry.SuperName)
            {
                problems.Add($"{entry.Class.Name}: the catalog says it extends {entry.SuperName ?? "nothing"}, "
                    + $"{entry.SourcePath} says {declared.SuperName ?? "nothing"}");
            }

            if (entry.Class.SuperClass is { } parent && parent.Name != entry.SuperName)
            {
                problems.Add($"{entry.Class.Name}: its C# superclass is {parent.Name}, its recorded one is {entry.SuperName}");
            }

            // Java's own writer does not follow the .java file: within a class level it lists the
            // primitive fields sorted by name and the object/array references after them, also sorted by
            // name (java.io.ObjectStreamClass). The capture proves it - mage.players.net.UserData arrives
            // as groupId, avatarId, allowRequestShowHandCards … while the source declares them in that
            // same jumbled order, and the catalog's sorted list is the one the server accepted. So the
            // comparison sorts the declaration the way Java sorts, and a catalog that copied the source
            // file line by line would be the failure this test is looking for.
            var expected = JavaOrder(declared.Fields).Select(field => $"{field.TypeCode} {field.Name} {field.TypeName ?? "-"}");
            var actual = entry.Class.Fields.Select(field => $"{field.TypeCode} {field.Name} {field.TypeName ?? "-"}");
            if (!expected.SequenceEqual(actual))
            {
                problems.Add($"{entry.Class.Name}: fields differ\n  source:  {string.Join(" | ", expected)}\n  catalog: {string.Join(" | ", actual)}");
            }
        }

        // The contract is the whole point: it must still hold the classes M3a reads, and it must still
        // call out the ones whose UID no source can state.
        Assert.InRange(checkedCount, 40, 60);
        Assert.Contains("mage.view.GameClientMessage", XmageGameClasses.Contract.Select(entry => entry.Class.Name));
        Assert.Contains("mage.view.PlayerView", XmageGameClasses.Contract.Select(entry => entry.Class.Name));
        Assert.Contains("mage.choices.ChoiceImpl", computed);
        Assert.Contains("mage.view.GameEndView", computed);
        Assert.Contains("mage.view.SimpleCardView", computed);
        _output.WriteLine($"game classes compared: {checkedCount}, of which {computed.Count} compute their UID");
        _output.WriteLine($"computing classes: {string.Join(", ", computed)}");
        foreach (var problem in problems) _output.WriteLine(problem);
        Assert.Equal(24, computed.Count);
        Assert.Empty(problems);
    }

    /// <summary>
    /// A class whose UID the JVM computes is never written by this bridge, because writing it would
    /// mean guessing a number no source states.
    /// </summary>
    [XmageJavaSourceFact]
    public void TheGameClassesWithAComputedUidAreNeverOnTheWriteSide()
    {
        var computed = XmageGameClasses.Contract
            .Where(entry => entry.Uid == UidSource.Computed)
            .Select(entry => entry.Class.Name)
            .ToHashSet(StringComparer.Ordinal);
        var written = XmageClasses.Written.Select(cls => cls.Name).ToHashSet(StringComparer.Ordinal);
        var both = computed.Where(written.Contains).ToList();
        Assert.Empty(both);
        Assert.NotEmpty(computed);
    }

    /// <summary>
    /// The lobby catalog the writer emits from also agrees with the Java source, wherever that source is
    /// part of XMage. The partial entries - classes a client writes with only some of its fields - are
    /// checked as an in-order subset, because a partial write is the reference client's deliberate
    /// choice, recorded in <c>tests/fixtures/xmage/xmage-java-classes.txt</c>.
    /// </summary>
    [XmageJavaSourceFact]
    public void TheWrittenCatalogAgreesWithTheXmageClassesAmongIt()
    {
        var problems = new List<string>();
        var compared = 0;
        var outsideXmage = 0;
        foreach (var cls in XmageClasses.Written)
        {
            // java.* and org.jboss.* are the JDK and the remoting library: their shape is pinned by the
            // capture instead (XmageClassContractTests), so they are counted as outside, not ignored.
            if (!cls.Name.StartsWith("mage.", StringComparison.Ordinal))
            {
                outsideXmage++;
                continue;
            }

            var relative = RelativeSourcePath(cls);
            if (relative is null)
            {
                outsideXmage++;
                continue;
            }

            var source = XmageJavaSource.Read(relative)
                ?? throw new InvalidOperationException($"{relative} declares no class");
            var declared = source.Classes.FirstOrDefault(candidate => candidate.Name == cls.Name);
            if (declared is null)
            {
                outsideXmage++;
                continue;
            }

            compared++;
            if (!cls.IsEnumClass && declared.SerialVersionUid is { } uid && uid != cls.SerialVersionUid)
            {
                problems.Add($"{cls.Name}: the writer states UID {cls.SerialVersionUid:x16}, "
                    + $"{relative} declares {uid:x16}");
            }

            var expected = declared.Fields.Select(field => $"{field.Name} {field.TypeName ?? field.Descriptor}").ToList();
            var actual = cls.Fields.Select(field => $"{field.Name} {field.TypeName ?? field.TypeCode.ToString()}").ToList();
            var sourceTypes = declared.Fields.ToDictionary(field => field.Name, field => field.Descriptor, StringComparer.Ordinal);
            foreach (var field in cls.Fields)
            {
                if (!sourceTypes.TryGetValue(field.Name, out var descriptor))
                {
                    problems.Add($"{cls.Name}: the writer sends a field '{field.Name}' the source does not declare");
                    continue;
                }

                if (descriptor[0] != field.TypeCode && descriptor != XmageClasses.FieldSignature(field))
                {
                    problems.Add($"{cls.Name}.{field.Name}: the writer says {XmageClasses.FieldSignature(field)}, "
                        + $"{relative} declares {descriptor}");
                }
            }

            if (cls.IsPartial) continue;
            var written = cls.Fields.Select(field => field.Name).ToList();
            if (!written.SequenceEqual(JavaOrder(declared.Fields).Select(field => field.Name)))
            {
                problems.Add($"{cls.Name}: the wire order differs from Java's own\n"
                    + $"  java:    {string.Join(", ", JavaOrder(declared.Fields).Select(field => field.Name))}\n"
                    + $"  catalog: {string.Join(", ", written)}");
            }
        }

        // Proof that the check ran on real XMage classes, not on the remoting envelope alone.
        Assert.InRange(compared, 12, 40);
        _output.WriteLine($"written catalog: {compared} classes checked against the XMage sources, "
            + $"{outsideXmage} from the JDK or the remoting library (the capture checks those instead)");
        foreach (var problem in problems) _output.WriteLine(problem);
        Assert.True(outsideXmage >= 10, $"only {outsideXmage} catalogued classes are outside the XMage sources; expected the JDK and remoting half");
        Assert.Empty(problems);
    }

    /// <summary>
    /// The five calls a prompt is answered with, and the ones that start and leave a game, exist on the
    /// server's own interface with the parameters this bridge sends. A method name that is not in the
    /// interface - <c>gameLeave</c> and <c>gameChoose</c>, for instance - is not sent, and this test is
    /// where that decision is pinned.
    /// </summary>
    [XmageJavaSourceFact]
    public void TheGameCallsAreTheMethodsMageServerDeclares()
    {
        const string path = "Mage.Common/src/main/java/mage/interfaces/MageServer.java";
        var text = File.ReadAllText(System.IO.Path.Combine(
            XmageJavaSource.RootPath!, path.Replace('/', System.IO.Path.DirectorySeparatorChar)));

        var declared = new List<string>();
        foreach (var line in text.Split('\n'))
        {
            var match = System.Text.RegularExpressions.Regex.Match(
                line.Trim(), @"^(?:void|boolean|UUID|TableView|ServerState|Object|DraftPickView)\s+(\w+)\s*\(([^)]*)\)");
            if (match.Success) declared.Add($"{match.Groups[1].Value}/{Count(match.Groups[2].Value)}");
        }

        // The names this project's wrappers call, with their arity, straight out of the interface.
        foreach (var method in new[]
        {
            "matchStart/3", "gameJoin/2", "gameWatchStart/2", "gameWatchStop/2", "matchQuit/2",
            "sendPlayerUUID/3", "sendPlayerString/3", "sendPlayerBoolean/3", "sendPlayerInteger/3",
            "sendPlayerManaType/4", "sendPlayerAction/4", "chatFindByGame/1", "deckSubmit/3",
        })
        {
            Assert.Contains(method, declared);
        }

        // And the ones a reader might expect but XMage never had: inventing them would be inventing the
        // protocol, which is exactly what this stage must not do.
        Assert.DoesNotContain("gameLeave/2", declared);
        Assert.DoesNotContain("gameChoose/2", declared);
        Assert.Contains("1.4.63", File.ReadAllText(System.IO.Path.Combine(
            XmageJavaSource.RootPath!, "pom.xml")));
    }

    /// <summary>The declaration order Java's serialization uses: primitives by name, then references by name.</summary>
    private static IEnumerable<XmageJavaSource.JavaSourceField> JavaOrder(
        IReadOnlyList<XmageJavaSource.JavaSourceField> fields)
        => fields.OrderBy(field => field.TypeCode is 'L' or '[' ? 1 : 0).ThenBy(field => field.Name, StringComparer.Ordinal);

    /// <summary>Where a catalogued class's source sits, or <c>null</c> when the clone has no such file.</summary>
    private static string? RelativeSourcePath(JavaClassDesc cls)
    {
        if (cls.Name.Contains('$')) return null; // a nested type; its file names its outer class
        var tail = cls.Name.Replace('.', '/');
        foreach (var module in new[] { "Mage", "Mage.Common", "Mage.Server" })
        {
            var candidate = $"{module}/src/main/java/{tail}.java";
            if (File.Exists(System.IO.Path.Combine(
                    XmageJavaSource.RootPath!, candidate.Replace('/', System.IO.Path.DirectorySeparatorChar)))) return candidate;
        }

        return null;
    }

    private static int Count(string parameters)
        => string.IsNullOrWhiteSpace(parameters)
            ? 0
            : parameters.Split(',').Count(part => !string.IsNullOrWhiteSpace(part));
}
