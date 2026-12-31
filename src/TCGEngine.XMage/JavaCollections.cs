namespace TCGEngine.XMage;

/// <summary>
/// Reads a collection whatever class of the Java library carries it.
/// </summary>
/// <remarks>
/// <b>Why every class and not only the ones seen.</b> XMage declares its view fields as <c>List</c>, <c>Set</c> and
/// <c>Map</c> and fills them with whatever its code returned at that place. An ability on the stack brought its rules
/// text as a <c>Collections$UnmodifiableList</c> (<c>StackAbility.java:44</c>) where every card brings an
/// <c>ArrayList</c>; the push could not be read, and the table stood still for everybody at it. The next XMage release
/// may use any other of these classes without calling it a change of the protocol.
/// </remarks>
public static class JavaCollections
{
    private const int MostWrappers = 8;

    /// <summary>The elements of a list, a set or an array; false when the value is none of them.</summary>
    public static bool TryItems(JavaValue? value, out IReadOnlyList<JavaValue> items)
    {
        items = Array.Empty<JavaValue>();
        switch (Unwrap(value))
        {
            case JavaObjectArray array:
                items = array.Items;
                return true;
            case JavaObject { IsNull: false } found:
                if (JavaObject.IsList(found.Class)) { items = found.ListItems().ToList(); return true; }
                switch (found.Class.Name)
                {
                    case "java.util.Collections$EmptyList" or "java.util.Collections$EmptySet":
                        return true;
                    case "java.util.Collections$SingletonList" or "java.util.Collections$SingletonSet":
                        items = new[] { found.Field("element") };
                        return true;
                    case "java.util.Collections$SetFromMap" when TryEntries(found.Field("m"), out var marked):
                        items = marked.Select(entry => entry.Key).ToList();
                        return true;
                    case "java.util.HashSet" or "java.util.LinkedHashSet" or "java.util.TreeSet":
                        items = found.SetItems().ToList();
                        return true;
                    case "java.util.concurrent.ConcurrentHashMap$KeySetView" when TryEntries(found.Field("map"), out var keyed):
                        items = keyed.Select(entry => entry.Key).ToList();
                        return true;
                    case "java.util.concurrent.ConcurrentHashMap$ValuesView" when TryEntries(found.Field("map"), out var valued):
                        items = valued.Select(entry => entry.Value).ToList();
                        return true;
                    // List.of (1), Set.of (2) and Stream.toList (4): the number of elements as block data, then the elements.
                    case "java.util.CollSer" when Tag(found) is 1 or 2 or 4:
                    case "java.util.concurrent.CopyOnWriteArrayList" or "java.util.ArrayDeque":
                        items = found.CustomItems().ToList();
                        return true;
                    case "java.util.Vector" or "java.util.Stack" when found.TryField("elementData", out var cells) && cells is JavaObjectArray stored:
                        items = stored.Items.Take((int)found.IntegerField("elementCount")).ToList();
                        return true;
                }

                return false;
            default:
                return false;
        }
    }

    /// <summary>The entries of a map; false when the value is none.</summary>
    public static bool TryEntries(JavaValue? value, out IReadOnlyList<JavaMapEntry> entries)
    {
        entries = Array.Empty<JavaMapEntry>();
        if (Unwrap(value) is not JavaObject { IsNull: false } found) return false;
        if (JavaObject.IsMap(found.Class)) { entries = found.MapEntries().ToList(); return true; }
        switch (found.Class.Name)
        {
            case "java.util.Collections$EmptyMap":
                return true;
            case "java.util.Collections$SingletonMap":
                entries = new[] { new JavaMapEntry(found.Field("k"), found.Field("v")) };
                return true;
            // Map.of, EnumMap and Hashtable: a count as block data, then key, value, key, value. ConcurrentHashMap has no count and
            // ends with a pair of nulls.
            case "java.util.CollSer" when Tag(found) == 3:
            case "java.util.EnumMap" or "java.util.Hashtable" or "java.util.concurrent.ConcurrentHashMap":
                var cells = found.CustomItems().ToList();
                var pairs = new List<JavaMapEntry>(cells.Count / 2);
                for (var index = 0; index + 1 < cells.Count; index += 2)
                    if (!cells[index].IsNull) pairs.Add(new JavaMapEntry(cells[index], cells[index + 1]));
                entries = pairs;
                return true;
        }

        return false;
    }

    /// <summary>Takes off the read-only, synchronized and checked shells of <c>java.util.Collections</c>, and what stands for a list as an array.</summary>
    private static JavaValue? Unwrap(JavaValue? value)
    {
        for (var layer = 0; layer < MostWrappers && value is JavaObject { IsNull: false } found && Inner(found) is { } inner; layer++) value = inner;
        return value;
    }

    private static JavaValue? Inner(JavaObject shell)
    {
        const string collections = "java.util.Collections$";
        var name = shell.Class.Name;
        var field = name switch
        {
            "java.util.Arrays$ArrayList" => "a",
            "java.util.EnumSet$SerializationProxy" => "elements",
            "java.util.concurrent.CopyOnWriteArraySet" => "al",
            _ when !name.StartsWith(collections, StringComparison.Ordinal) => null,
            _ when !(name.StartsWith(collections + "Unmodifiable", StringComparison.Ordinal)
                || name.StartsWith(collections + "Synchronized", StringComparison.Ordinal)
                || name.StartsWith(collections + "Checked", StringComparison.Ordinal)) => null,
            _ => name.EndsWith("Map", StringComparison.Ordinal) ? "m" : "c",
        };
        return field is not null && shell.TryField(field, out var inner) ? inner : null;
    }

    private static int Tag(JavaObject found) => found.TryField("tag", out var tag) && tag is JavaInteger number ? (int)(number.Value & 0xff) : 0;
}
