// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

namespace TCGEngine.Games.Magic;

/// <summary>
/// Gives a printing the imported catalogue mistyped the rules text another printing of the same card has, and its own cost, type,
/// power and toughness where the catalogue has them wrong.
/// </summary>
/// <remarks>
/// A card has one rules text whatever is printed on it (CR 108.1), so a typo in one printing ("get +/1+1") is no reason
/// to refuse that printing while its siblings play. The pairs are listed by hand in <c>Data/PrintingTextCorrections.txt</c>;
/// nothing is guessed at run time. A pair changes the text column only, and only while both printings are in the catalogue.
/// <c>Data/PrintingFieldCorrections.txt</c> holds the wrong columns themselves: Ghalta for {1}{0}{G}{G} was a three-mana card.
/// A Phyrexian symbol is read as the catalogue mostly writes it, "{UP}" for "{U/P}".
/// </remarks>
public static partial class PrintingTextCorrections
{
    private const string Resource = "TCGEngine.Games.Magic.PrintingTextCorrections.txt";
    private const string FieldResource = "TCGEngine.Games.Magic.PrintingFieldCorrections.txt";
    private const string Unchanged = "=";

    private static readonly Lazy<Dictionary<string, string[]>> FieldTable = new(() =>
    {
        var fields = new Dictionary<string, string[]>(StringComparer.Ordinal);
        foreach (var line in Lines(FieldResource))
        {
            var columns = line.Split('|');
            if (columns.Length != 8) throw new InvalidDataException("A field correction names a printing and its five gameplay columns: " + line);
            fields.Add(columns[0] + "|" + columns[1] + "|" + columns[2], columns[3..]);
        }
        return fields;
    });

    private static IEnumerable<string> Lines(string resource)
    {
        using var stream = typeof(PrintingTextCorrections).Assembly.GetManifestResourceStream(resource)
            ?? throw new InvalidOperationException("The printing corrections are missing.");
        using var reader = new StreamReader(stream);
        while (reader.ReadLine() is { } line)
            if (line.Length > 0 && line[0] != '#') yield return line;
    }

    private static readonly Lazy<Dictionary<string, string>> Table = new(() =>
    {
        var pairs = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var line in Lines(Resource))
        {
            var columns = line.Split('|');
            if (columns.Length != 5) throw new InvalidDataException("A printing correction names a card and two printings: " + line);
            pairs.Add(columns[0] + "|" + columns[1] + "|" + columns[2], columns[0] + "|" + columns[3] + "|" + columns[4]);
        }
        return pairs;
    });

    /// <summary>Corrected printing to the printing whose text it takes, both as "name|set|number".</summary>
    public static IReadOnlyDictionary<string, string> Pairs => Table.Value;

    /// <summary>Corrected printing ("name|set|number") to its cost, type, power, toughness and text; "=" keeps a column.</summary>
    public static IReadOnlyDictionary<string, string[]> Fields => FieldTable.Value;

    /// <summary>The catalogue text with every listed printing corrected; a text without them comes back unchanged.</summary>
    public static string Apply(string catalogue)
    {
        ArgumentNullException.ThrowIfNull(catalogue);
        var sources = new HashSet<string>(Pairs.Values, StringComparer.Ordinal);
        var texts = new Dictionary<string, string>(StringComparer.Ordinal);
        var lines = catalogue.Split('\n');
        var wanted = new List<(int Line, string Source)>();
        var changed = false;
        for (var index = 0; index < lines.Length; index++)
        {
            if (KeyOf(lines[index]) is not { } key) continue;
            if (HasSlashedPhyrexianCost(lines[index]))
            {
                lines[index] = SlashedPhyrexian().Replace(lines[index], "{$1P}");
                changed = true;
            }
            if (Fields.TryGetValue(key, out var fields) && Corrected(lines[index], fields) is var row && row != lines[index])
            {
                lines[index] = row;
                changed = true;
            }
            if (Pairs.TryGetValue(key, out var source)) wanted.Add((index, source));
            if (sources.Contains(key)) texts.TryAdd(key, lines[index].Split('|')[8]);
        }
        foreach (var (index, source) in wanted)
        {
            if (!texts.TryGetValue(source, out var text)) continue;
            var columns = lines[index].Split('|');
            if (columns[8] == text) continue;
            columns[8] = text; lines[index] = string.Join('|', columns); changed = true;
        }
        return changed ? string.Join('\n', lines) : catalogue;
    }

    /// <summary>Whether the row's mana cost writes a Phyrexian symbol with a slash ("{3}{U/P}"); it is read as "{3}{UP}", its text with it.</summary>
    public static bool HasSlashedPhyrexianCost(string line) =>
        line.Contains("/P}", StringComparison.Ordinal) && line.Split('|') is { Length: > 4 } columns && SlashedPhyrexian().IsMatch(columns[4]);

    private static string Corrected(string line, string[] fields)
    {
        // name|set|number|rarity stay; a row the catalogue wrote one column short gets the missing one with the correction.
        var end = line.EndsWith('\r') ? "\r" : "";
        var columns = line.TrimEnd('\r').Split('|');
        var result = columns[..4].Concat(fields.Select((field, n) => field == Unchanged ? columns[4 + n] : field)).Append(string.Empty);
        return string.Join('|', result) + end;
    }

    [System.Text.RegularExpressions.GeneratedRegex(@"\{([WUBRG])/P\}")]
    private static partial System.Text.RegularExpressions.Regex SlashedPhyrexian();

    // "name|set|number" of a row that has a text column, without splitting the whole row.
    private static string? KeyOf(string line)
    {
        var name = line.IndexOf('|'); if (name <= 0) return null;
        var set = line.IndexOf('|', name + 1); if (set < 0) return null;
        var number = line.IndexOf('|', set + 1); if (number < 0) return null;
        var bars = 3;
        for (var index = number + 1; index < line.Length && bars < 8; index++) if (line[index] == '|') bars++;
        // A few rows carry a space after the name or the number.
        return bars < 8 ? null
            : string.Concat(line.AsSpan(0, name).Trim(), line.AsSpan(name, set + 1 - name), line.AsSpan(set + 1, number - set - 1).Trim());
    }
}
