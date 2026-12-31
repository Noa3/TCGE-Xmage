// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using System.Text.RegularExpressions;

namespace TCGEngine.Tests;

/// <summary>
/// Reads the class shape out of the XMage Java sources, so the protocol catalog in
/// <c>src/TCGEngine.XMage</c> can be checked against the thing that defines the protocol instead of
/// against a table someone typed.
/// </summary>
/// <remarks>
/// <para>
/// WHY A PARSER AND NOT A GREP. Three things have to agree for a serialized class to be read by a
/// server, and a plain text search cannot state any of them together: the class's binary name
/// (a nested class is <c>mage.view.ChatMessage$MessageColor</c>, and the lobby capture really does
/// carry that form in <c>tests/fixtures/xmage/2026-12-11-beta/wire_server_005718_3_p17179.bin</c>),
/// the <c>serialVersionUID</c> - which is absent for a good number of the game's view classes, and
/// then only the JVM knows it - and the declared fields in declaration order, with their erased JVM
/// type. So this is a small recursive-descent-free scanner over the subset of Java those files use,
/// and it is deliberately as strict as the wire: anything it cannot resolve it reports instead of
/// guessing, because a silently unresolved type would let the contract check pass on a class it never
/// really read.
/// </para>
/// <para>
/// WHAT IT COVERS. Only top-level classes, the field declarations before the first member with a
/// parameter list, and the modifiers Java itself cares about (<c>static</c> and <c>transient</c>
/// fields are not serialized). Inner classes and generics beyond erasure are out of scope, and
/// <see cref="JavaClass.Fields"/> reflects that. That is enough for every class the bridge writes and
/// for the game views it reads; where a class needs more, the caller reports it as unchecked rather
/// than pretending.
/// </para>
/// </remarks>
public sealed class XmageJavaSource
{
    private static readonly Regex Comment = new(@"/\*.*?\*/|//[^\n]*", RegexOptions.Singleline | RegexOptions.Compiled);
    private static readonly Regex Package = new(@"^\s*package\s+([\w.]+)\s*;", RegexOptions.Multiline | RegexOptions.Compiled);
    private static readonly Regex Import = new(@"^\s*import\s+(?:static\s+)?([\w.$]+?)\s*;", RegexOptions.Multiline | RegexOptions.Compiled);
    private static readonly Regex Uid = new(@"serialVersionUID\s*=\s*([^;]+);", RegexOptions.Compiled);

    private static readonly Regex Declaration = new(
        @"^\s*(?<mods>(?:(?:public|private|protected|abstract|final|static|strictfp)\s+)*)"
        + @"(?<kind>class|enum|interface|@interface)\s+(?<name>\w+)"
        + @"(?:\s*<[^{]*?>)?"
        + @"(?:\s+extends\s+(?<super>[\w.$]+)(?:\s*<[^{]*?>)?)?"
        + @"(?:\s+implements\s+(?<impl>[^{]+?))?\s*\{",
        RegexOptions.Multiline | RegexOptions.Compiled);

    private static readonly Regex Field = new(
        @"^\s*(?<mods>(?:(?:public|protected|private|static|final|transient|volatile|synchronized|default)\s+)*)"
        + @"(?<type>(?:[A-Za-z_$][\w$]*\.)*[A-Za-z_$][\w$]*(?:\s*<[^;{}]*>)?(?:\s*\[\s*\])*)"
        + @"\s+(?<names>[A-Za-z_$][\w$]*(?:\s*,\s*[A-Za-z_$][\w$]*)*)\s*"
        + @"(?:=\s*(?<init>[^;]*))?;\s*$",
        RegexOptions.Compiled);

    /// <summary>The classes a modelled class extends or a field holds, whose source lives in the JDK and not in this clone.</summary>
    private static readonly Dictionary<string, string> JdkTypes = new(StringComparer.Ordinal)
    {
        ["LinkedHashMap"] = "java.util.LinkedHashMap",
        ["HashMap"] = "java.util.HashMap",
        ["TreeMap"] = "java.util.TreeMap",
        ["Map"] = "java.util.Map",
        ["List"] = "java.util.List",
        ["Set"] = "java.util.Set",
        ["Collection"] = "java.util.Collection",
        ["Date"] = "java.util.Date",
        ["UUID"] = "java.util.UUID",
        ["ArrayList"] = "java.util.ArrayList",
        ["LinkedList"] = "java.util.LinkedList",
        ["HashSet"] = "java.util.HashSet",
        ["Collections"] = "java.util.Collections",
        ["Serializable"] = "java.io.Serializable",
        ["Optional"] = "java.util.Optional",
    };

    private static readonly HashSet<string> JavaLang = new(StringComparer.Ordinal)
    {
        "String", "Integer", "Boolean", "Long", "Short", "Byte", "Character", "Float", "Double",
        "Object", "Number", "CharSequence", "StringBuilder", "Comparable", "Enum", "Class",
    };

    private static readonly Dictionary<string, string> Primitives = new(StringComparer.Ordinal)
    {
        ["boolean"] = "Z", ["byte"] = "B", ["char"] = "C", ["short"] = "S",
        ["int"] = "I", ["long"] = "J", ["float"] = "F", ["double"] = "D",
    };

    private static readonly string? Root = Locate();

    private readonly Dictionary<string, string> _imports = new(StringComparer.Ordinal);
    private readonly List<string> _wildcards = new();
    private readonly string _package;
    private readonly string _fileClass;
    private readonly HashSet<string> _fileTypes = new(StringComparer.Ordinal);
    private readonly string _text;

    private XmageJavaSource(string path, string relativePath, string text)
    {
        _text = text;
        Path = relativePath;
        var packageMatch = Package.Match(text);
        if (!packageMatch.Success) throw new InvalidOperationException($"{relativePath} declares no package");
        _package = packageMatch.Groups[1].Value;
        foreach (Match import in Import.Matches(text))
        {
            var dotted = import.Groups[1].Value;
            if (dotted.EndsWith(".*", StringComparison.Ordinal)) _wildcards.Add(dotted[..^2]);
            else _imports[dotted[(dotted.LastIndexOf('.') + 1)..]] = dotted;
        }

        _fileClass = System.IO.Path.GetFileNameWithoutExtension(path);
        foreach (Match declaration in Declaration.Matches(text)) _fileTypes.Add(declaration.Groups["name"].Value);
    }

    /// <summary>A declared or computed serialization UID.</summary>
    public sealed record JavaClass(
        string Name,
        string Kind,
        string? SuperName,
        ulong? SerialVersionUid,
        IReadOnlyList<JavaSourceField> Fields);

    /// <summary>One serialized field: its JVM descriptor (<c>I</c>, <c>Ljava/lang/String;</c>, <c>[Ljava/lang/Object;</c>) and its name.</summary>
    public readonly record struct JavaSourceField(string Descriptor, string Name)
    {
        public char TypeCode => Descriptor[0];
        public string? TypeName => Descriptor[0] is 'L' or '[' ? Descriptor : null;
    }

    /// <summary>The source file, relative to the clone.</summary>
    public string Path { get; }

    /// <summary>The classes this file declares, in source order.</summary>
    public IReadOnlyList<JavaClass> Classes { get; private set; } = Array.Empty<JavaClass>();

    /// <summary>True when the clone is on disk. Everything else in this type needs it.</summary>
    public static bool Available => Root is not null;

    /// <summary>The clone's root, or <c>null</c> when it is not there.</summary>
    public static string? RootPath => Root;

    /// <summary>The commit the clone is at, for a report line that says what was checked against what.</summary>
    public static string? Revision()
    {
        if (Root is null) return null;
        var head = System.IO.Path.Combine(Root, ".git", "HEAD");
        var common = System.IO.Path.Combine(Root, ".git", "commondir");
        if (!File.Exists(head)) return "worktree without .git/HEAD";
        try
        {
            var reference = File.ReadAllText(head).Trim();
            if (!reference.StartsWith("ref: ", StringComparison.Ordinal)) return reference.Length >= 12 ? reference[..12] : reference;
            var resolved = reference[5..];
            if (File.Exists(common))
            {
                var git = System.IO.Path.Combine(Root, ".git", File.ReadAllText(common).Trim());
                resolved = System.IO.Path.GetFullPath(System.IO.Path.Combine(git, resolved));
            }
            else
            {
                resolved = System.IO.Path.Combine(Root, ".git", resolved);
            }

            return File.Exists(resolved) ? File.ReadAllText(resolved).Trim()[..12] : resolved;
        }
        catch (IOException)
        {
            return "unreadable .git/HEAD";
        }
    }

    /// <summary>Reads one Java file. Returns <c>null</c> when the clone is missing.</summary>
    public static XmageJavaSource? Read(string relativePath)
    {
        if (Root is null) return null;
        var path = System.IO.Path.Combine(Root, relativePath.Replace('/', System.IO.Path.DirectorySeparatorChar));
        if (!File.Exists(path))
        {
            throw new FileNotFoundException($"the XMage source tree has no {relativePath}", path);
        }

        var text = Comment.Replace(File.ReadAllText(path), string.Empty);
        var source = new XmageJavaSource(path, relativePath, text);
        var classes = new List<JavaClass>();
        foreach (Match declaration in Declaration.Matches(text))
        {
            var name = declaration.Groups["name"].Value;
            var kind = declaration.Groups["kind"].Value;
            var body = text[(declaration.Index + declaration.Length)..];
            var fields = new List<JavaSourceField>();
            foreach (var line in body.Split('\n'))
            {
                var trimmed = line.Trim();
                if (trimmed.Length == 0 || trimmed[0] is '{' or '}' or '@' or '/') continue;
                if (trimmed.Contains('(') && !trimmed.Contains('=') && !trimmed.Contains("new ")) break;
                var match = Field.Match(line.TrimEnd('\r'));
                if (!match.Success) continue;
                var modifiers = match.Groups["mods"].Value;
                if (modifiers.Contains("static") || modifiers.Contains("transient")) continue;
                var descriptor = source.Descriptor(match.Groups["type"].Value);
                foreach (var field in match.Groups["names"].Value.Split(','))
                {
                    fields.Add(new JavaSourceField(descriptor, field.Trim()));
                }
            }

            // The UID belongs to one class, and a file that declares several (PlayableObjectStats and
            // its record) shares the constant only when it states one; the scan takes the file's, which
            // is what Java does for the class that declares it and what the caller must not rely on for
            // the others.
            // The file's serialVersionUID belongs to the class the file is named after. A nested type
            // is its own class with its own (usually computed) UID, so it gets none from here.
            ulong? uid = null;
            var declared = Uid.Match(text);
            if (declared.Success && name == source._fileClass) uid = ParseUid(declared.Groups[1].Value);
            classes.Add(new JavaClass(
                $"{source._package}.{name}",
                kind,
                declaration.Groups["super"].Success && declaration.Groups["super"].Value.Length > 0
                    ? source.Binary(declaration.Groups["super"].Value)
                    : null,
                uid,
                fields));
        }

        if (classes.Count == 0) return null;
        source.Classes = classes;
        return source;
    }

    /// <summary>Resolves a type as it is written in the source to the binary name Java puts in a class descriptor.</summary>
    public string Binary(string javaType)
    {
        var baseName = javaType.Split('<')[0].Replace("[]", "").Trim();
        if (Primitives.ContainsKey(baseName)) return baseName;
        if (baseName.Contains('.')) return baseName;
        if (_imports.TryGetValue(baseName, out var imported)) return imported;
        if (_fileTypes.Contains(baseName) && baseName != _fileClass)
        {
            // A second type declared in the same file is nested in that file's class.
            return $"{_package}.{_fileClass}${baseName}";
        }

        if (_fileTypes.Contains(baseName) || JavaLang.Contains(baseName))
        {
            return JavaLang.Contains(baseName) ? $"java.lang.{baseName}" : $"{_package}.{baseName}";
        }

        if (JdkTypes.TryGetValue(baseName, out var jdk)) return jdk;

        var index = Index();
        if (index.TryGetValue(baseName, out var candidates))
        {
            if (candidates.Count == 1) return candidates[0];
            var samePackage = candidates.FirstOrDefault(candidate => candidate.StartsWith(_package + ".", StringComparison.Ordinal));
            if (samePackage is not null) return samePackage;
            foreach (var wildcard in _wildcards)
            {
                var under = candidates.FirstOrDefault(candidate => candidate.StartsWith(wildcard + ".", StringComparison.Ordinal)
                    && candidate.IndexOf('.', wildcard.Length + 1) < 0);
                if (under is not null) return under;
            }

            throw new InvalidOperationException(
                $"{Path}: the type '{javaType}' is ambiguous in the source tree ({string.Join(", ", candidates)})");
        }

        throw new InvalidOperationException(
            $"{Path}: the type '{javaType}' cannot be resolved from this source tree "
            + $"(file declares {string.Join(", ", _fileTypes)}, package {_package}, imports {_imports.Count})");
    }

    /// <summary>The field descriptor Java writes for a declared type.</summary>
    public string Descriptor(string javaType)
    {
        var type = javaType.Trim();
        var depth = 0;
        while (type.EndsWith("[]", StringComparison.Ordinal))
        {
            depth++;
            type = type[..^2].Trim();
        }

        var erased = type.Split('<')[0].Trim();
        var element = Primitives.TryGetValue(erased, out var primitive) ? primitive : "L" + Binary(erased).Replace('.', '/') + ";";
        if (element.Length == 1 && depth > 0) element = "L" + element + ";";
        return new string('[', depth) + element;
    }

    private static ulong ParseUid(string literal)
    {
        var text = literal.Trim().TrimEnd('L', 'l');
        return text.StartsWith("0x", StringComparison.OrdinalIgnoreCase)
            ? Convert.ToUInt64(text[2..], 16)
            : ulong.Parse(text, System.Globalization.CultureInfo.InvariantCulture);
    }

    /// <summary>Every top-level class name in the clone, for resolving a type with no explicit import.</summary>
    private static Dictionary<string, List<string>> Index()
    {
        if (_index is not null) return _index;
        var index = new Dictionary<string, List<string>>(StringComparer.Ordinal);
        foreach (var file in Directory.EnumerateFiles(Root!, "*.java", SearchOption.AllDirectories))
        {
            var relative = System.IO.Path.GetRelativePath(Root!, file).Replace(System.IO.Path.DirectorySeparatorChar, '/');
            var marker = relative.IndexOf("/src/main/java/", StringComparison.Ordinal);
            if (marker < 0) continue;
            var binary = relative[(marker + "/src/main/java/".Length)..].Replace('/', '.');
            binary = binary[..^".java".Length];
            var simple = System.IO.Path.GetFileNameWithoutExtension(file);
            if (!index.TryGetValue(simple, out var list)) index[simple] = list = new List<string>();
            list.Add(binary);
        }

        return _index = index;
    }

    private static Dictionary<string, List<string>>? _index;

    /// <summary>Walks up from the test binaries to the repository root, where the clone sits.</summary>
    private static string? Locate()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null)
        {
            var candidate = System.IO.Path.Combine(directory.FullName, "scratch", "xmage-bridge", "mage-src");
            if (Directory.Exists(System.IO.Path.Combine(candidate, "Mage.Common", "src", "main", "java", "mage", "view"))) return candidate;
            directory = directory.Parent;
        }

        return null;
    }
}
