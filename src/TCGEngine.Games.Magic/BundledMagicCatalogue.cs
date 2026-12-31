// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using System.Security.Cryptography;
using System.Text;

namespace TCGEngine.Games.Magic;

/// <summary>
/// The one Magic card list shared by the offline workshop and an opted-in hosted server: embedded at build time where the
/// file was there (Utils/mtg-cards-data.txt), else read from the file a host names (<see cref="UseFile"/>).
/// </summary>
public static class BundledMagicCatalogue
{
    private const string ResourceName = "TCGEngine.Games.Magic.CardCatalogue.txt";

    /// <summary>Whether the card list was embedded when this assembly was built (the full repository's builds).</summary>
    public static bool IsEmbedded => typeof(BundledMagicCatalogue).Assembly.GetManifestResourceInfo(ResourceName) is not null;

    /// <summary>
    /// The card list on this computer that is read when none is embedded: the file a player downloaded or chose, or the
    /// one a server was started with. Null until a host names one.
    /// </summary>
    public static string? ExternalFile { get; private set; }

    /// <summary>Whether a card list can be read: embedded, or the external file exists.</summary>
    public static bool IsAvailable => IsEmbedded || ExternalFile is { } file && File.Exists(file);

    /// <summary>
    /// Reads the card list from <paramref name="file"/> from now on (where none is embedded). Everything read from the
    /// previous list is forgotten, so the next pool, deck check or match reads the new one; a running match keeps the
    /// cards it was dealt.
    /// </summary>
    public static void UseFile(string file)
    {
        ArgumentException.ThrowIfNullOrEmpty(file);
        ExternalFile = Path.GetFullPath(file);
        Reset();
    }

    private static void Reset()
    {
        Source = NewSource();
        AdventureHalves = NewAdventureHalves();
        TwoPartPrintings = NewTwoPartPrintings();
        LandBackPairs = NewLandBackPairs();
        TransformPairs = NewTransformPairs();
        FlipPairs = NewFlipPairs();
        Printed = NewPrinted();
        LetteredPairs = NewLetteredPairs();
    }
    private sealed record Catalogue(string Text, string Version);
    private static Lazy<Catalogue> Source = NewSource();
    private static Lazy<Catalogue> NewSource() => new(() =>
    {
        byte[] data;
        using (var stream = typeof(BundledMagicCatalogue).Assembly.GetManifestResourceStream(ResourceName))
        {
            if (stream is not null)
            {
                using var bytes = new MemoryStream();
                stream.CopyTo(bytes);
                data = bytes.ToArray();
            }
            else if (ExternalFile is { } file && File.Exists(file)) data = File.ReadAllBytes(file);
            else throw new MagicCardListMissingException();
        }
        return new Catalogue(PrintingTextCorrections.Apply(Encoding.UTF8.GetString(data)), "sha256:" + Convert.ToHexString(SHA256.HashData(data)).ToLowerInvariant());
    });

    public static string Version => Source.Value.Version;

    // The Adventure spell half of a two-part printing, by "set|number" (the row whose type line has "- Adventure").
    private static Lazy<Dictionary<string, string>> AdventureHalves = NewAdventureHalves();
    private static Lazy<Dictionary<string, string>> NewAdventureHalves() => new(() =>
    {
        var halves = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var line in Source.Value.Text.Split('\n'))
        {
            var columns = line.Split('|');
            if (columns.Length > 8 && columns[5].Contains("- Adventure", StringComparison.Ordinal))
                halves.TryAdd(columns[1] + "|" + columns[2].Trim(), line.TrimEnd('\r'));
        }
        return halves;
    });

    internal static string? AdventureHalfLine(string? setName, string? collectorNumber) =>
        string.IsNullOrEmpty(setName) || string.IsNullOrEmpty(collectorNumber) ? null
            : AdventureHalves.Value.GetValueOrDefault(setName + "|" + collectorNumber.Trim());

    // Adventure and Omen cards are printed as two catalogue rows that share a set and a collector number: the permanent and the
    // spell half ("Giant Killer" and "Chop Down", "Sagu Wildling" and "Roost Seek").
    private static Lazy<HashSet<string>> TwoPartPrintings = NewTwoPartPrintings();
    private static Lazy<HashSet<string>> NewTwoPartPrintings() => new(() =>
    {
        var keys = new HashSet<string>(StringComparer.Ordinal);
        var faces = new Dictionary<string, List<string[]>>(StringComparer.Ordinal);
        foreach (var line in Source.Value.Text.Split('\n'))
        {
            var columns = line.Split('|');
            if (columns.Length <= 5) continue;
            var key = columns[1] + "|" + columns[2].Trim();
            if (columns[5].Contains("- Adventure", StringComparison.Ordinal) || columns[5].Contains("- Omen", StringComparison.Ordinal))
                keys.Add(key);
            if (!faces.TryGetValue(key, out var printed)) faces[key] = printed = [];
            printed.Add(columns);
        }
        // A modal double-faced card with a land back face (Kabira Takedown // Kabira Plateau): a nonbasic, costless land and a
        // castable face of the same rarity under one collector number. Unrelated cards that merely share a number in a
        // product (Goblin Mountaineer and a basic Mountain) differ in rarity or have a basic land.
        foreach (var (key, printed) in faces)
            if (printed.Select(columns => columns[0]).Distinct(StringComparer.Ordinal).Count() > 1
                && printed.Any(land => land[4].Length == 0 && land[5].StartsWith("Land", StringComparison.Ordinal)
                    && printed.Any(face => face[0] != land[0] && face[4].Length > 0 && face[3] == land[3])))
                keys.Add(key);
        // A split card printed as two rows under one unlettered number (Revival // Revenge): two differently named instant or
        // sorcery halves of the same rarity, each with its own cost, that are never printed apart. Two unrelated cards that a
        // product numbered alike (Shock and Angelic Blessing in Starter 2000) are each printed elsewhere on their own.
        var printingsOf = new Dictionary<string, HashSet<string>>(StringComparer.Ordinal);
        foreach (var (key, printed) in faces)
            foreach (var face in printed)
            {
                if (!printingsOf.TryGetValue(face[0], out var at)) printingsOf[face[0]] = at = new HashSet<string>(StringComparer.Ordinal);
                at.Add(key);
            }
        foreach (var (key, printed) in faces)
            if (printed.Select(columns => columns[0]).Distinct(StringComparer.Ordinal).ToArray() is [var first, var second]
                && printed.All(face => face[4].Length > 0 && (face[5].Contains("Instant", StringComparison.Ordinal) || face[5].Contains("Sorcery", StringComparison.Ordinal)))
                && printed.Select(face => face[3]).Distinct(StringComparer.Ordinal).Count() == 1
                && printingsOf[first].SetEquals(printingsOf[second]))
                keys.Add(key);
        return keys;
    });

    /// <summary>
    /// Whether this printing is one half of an Adventure, Omen or modal double-faced land card. Each half is loaded as its own card, and neither can be
    /// cast as the other half (exile, then cast the permanent later), so neither half is the whole printed card.
    /// </summary>
    // Modal double-faced cards with a land back face (CR 712): "set|number" -> (front name, back name). Transforming cards
    // (either face mentions transform) and pairs that are not exactly one castable face and one costless land are left out.
    private static Lazy<Dictionary<string, (string Front, string Back)>> LandBackPairs = NewLandBackPairs();
    private static Lazy<Dictionary<string, (string Front, string Back)>> NewLandBackPairs() => new(() =>
    {
        var faces = new Dictionary<string, List<string[]>>(StringComparer.Ordinal);
        foreach (var line in Source.Value.Text.Split('\n'))
        {
            var columns = line.TrimEnd('\r').Split('|');
            if (columns.Length <= 8) continue;
            var key = columns[1] + "|" + columns[2].Trim();
            if (!faces.TryGetValue(key, out var printed)) faces[key] = printed = [];
            printed.Add(columns);
        }
        var pairs = new Dictionary<string, (string Front, string Back)>(StringComparer.Ordinal);
        foreach (var (key, printed) in faces)
        {
            var names = printed.Select(columns => columns[0]).Distinct(StringComparer.Ordinal).ToArray();
            if (names.Length != 2 || printed.Any(columns => columns[8].Contains("ransform", StringComparison.Ordinal)
                || columns[5].Contains("- Adventure", StringComparison.Ordinal) || columns[5].Contains("- Omen", StringComparison.Ordinal)))
                continue;
            var lands = printed.Where(columns => columns[4].Length == 0 && columns[5].StartsWith("Land", StringComparison.Ordinal)
                && !columns[5].Contains("Basic", StringComparison.Ordinal)).Select(columns => columns[0]).Distinct().ToArray();
            if (lands is not [var back]) continue;
            var front = names.Single(name => name != back);
            if (printed.Where(columns => columns[0] == front).Any(columns => columns[4].Length == 0 || columns[5].Contains("Land", StringComparison.Ordinal))
                || printed.Select(columns => columns[3]).Distinct().Count() != 1)
                continue;
            pairs[key] = (front, back);
        }
        return pairs;
    });

    internal static (string Front, string Back)? LandBackPair(string? setName, string? collectorNumber) =>
        string.IsNullOrEmpty(setName) || string.IsNullOrEmpty(collectorNumber) ? null
            : LandBackPairs.Value.TryGetValue(setName + "|" + collectorNumber.Trim(), out var pair) ? pair : null;

    // Transforming double-faced cards (CR 712, 701.28): "set|number" -> (front name, back name). Older sets number the faces
    // "182a"/"182b"; the front is the face with a mana cost, the back the costless one, and either face mentions transforming.
    private static Lazy<Dictionary<string, (string Front, string Back)>> TransformPairs = NewTransformPairs();
    private static Lazy<Dictionary<string, (string Front, string Back)>> NewTransformPairs() => new(() =>
    {
        var faces = new Dictionary<string, List<string[]>>(StringComparer.Ordinal);
        foreach (var line in Source.Value.Text.Split('\n'))
        {
            var columns = line.TrimEnd('\r').Split('|');
            if (columns.Length <= 8) continue;
            var key = columns[1] + "|" + FaceNumber(columns[2]);
            if (!faces.TryGetValue(key, out var printed)) faces[key] = printed = [];
            printed.Add(columns);
        }
        var pairs = new Dictionary<string, (string Front, string Back)>(StringComparer.Ordinal);
        foreach (var (key, printed) in faces)
        {
            if (printed.Select(columns => columns[0]).Distinct(StringComparer.Ordinal).Count() != 2
                || printed.Any(columns => columns[5].Contains("- Adventure", StringComparison.Ordinal) || columns[5].Contains("- Omen", StringComparison.Ordinal))
                || !printed.Any(columns => columns[8].Contains("ransform", StringComparison.Ordinal)
                    || columns[8].Contains("Daybound", StringComparison.Ordinal) || columns[8].Contains("Nightbound", StringComparison.Ordinal)
                    // Disturb casts the back face transformed (CR 702.146); the front prints no other "transform".
                    || columns[8].Split('$').Any(Disturb.IsLine)))
                continue;
            var fronts = printed.Where(columns => columns[4].Length > 0).Select(columns => columns[0]).Distinct().ToArray();
            var backs = printed.Where(columns => columns[4].Length == 0).Select(columns => columns[0]).Distinct().ToArray();
            if (fronts is [var front] && backs is [var back]) pairs[key] = (front, back);
        }
        return pairs;
    });

    // Flip cards (CR 710): "set|number" -> (unflipped name, flipped name). Both halves are printed as rows "129a"/"129b" of one
    // set with the same mana cost; the "a" half's text flips that half ("If no cards are in that graveyard, flip ~.").
    private static Lazy<Dictionary<string, (string Front, string Back)>> FlipPairs = NewFlipPairs();
    private static Lazy<Dictionary<string, (string Front, string Back)>> NewFlipPairs() => new(() =>
    {
        var faces = new Dictionary<string, List<string[]>>(StringComparer.Ordinal);
        foreach (var line in Source.Value.Text.Split('\n'))
        {
            var columns = line.TrimEnd('\r').Split('|');
            if (columns.Length <= 8 || columns[2].Trim() is not { Length: > 1 } number || number[^1] is not ('a' or 'b')) continue;
            var key = columns[1] + "|" + FaceNumber(number);
            if (!faces.TryGetValue(key, out var printed)) faces[key] = printed = [];
            printed.Add(columns);
        }
        var pairs = new Dictionary<string, (string Front, string Back)>(StringComparer.Ordinal);
        foreach (var (key, printed) in faces)
        {
            var fronts = printed.Where(columns => columns[2].Trim().EndsWith('a')).Select(columns => columns[0]).Distinct().ToArray();
            var backs = printed.Where(columns => columns[2].Trim().EndsWith('b')).Select(columns => columns[0]).Distinct().ToArray();
            if (fronts is not [var front] || backs is not [var back] || front == back
                || printed.Any(columns => columns[5].Contains("- Adventure", StringComparison.Ordinal) || columns[5].Contains("- Omen", StringComparison.Ordinal))
                || !printed.Any(columns => columns[0] == front && columns[8].Contains("flip " + front + ".", StringComparison.Ordinal))
                || printed.Select(columns => columns[4]).Distinct().Count() != 1)
                continue;
            pairs[key] = (front, back);
        }
        return pairs;
    });

    internal static (string Front, string Back)? FlipPair(string? setName, string? collectorNumber) =>
        string.IsNullOrEmpty(setName) || string.IsNullOrEmpty(collectorNumber) ? null
            : FlipPairs.Value.TryGetValue(setName + "|" + FaceNumber(collectorNumber), out var pair) ? pair : null;

    private static string FaceNumber(string number)
    {
        number = number.Trim();
        return number.Length > 1 && number[^1] is 'a' or 'b' && char.IsAsciiDigit(number[^2]) ? number[..^1] : number;
    }

    internal static (string Front, string Back)? TransformPair(string? setName, string? collectorNumber) =>
        string.IsNullOrEmpty(setName) || string.IsNullOrEmpty(collectorNumber) ? null
            : TransformPairs.Value.TryGetValue(setName + "|" + FaceNumber(collectorNumber), out var pair) ? pair : null;

    // Every printed "name|set|text" of the bundled catalogue: composed readers only complete programs that were actually printed.
    private static HashSet<string> PrintedTexts => Printed.Value.Texts;

    // Name, set, collector number, mana cost, rarity, types and text of every printed row.
    private static HashSet<string> PrintedRows => Printed.Value.Rows;

    /// <summary>Both tables in one pass over the catalogue, because nearly all of the work is reading a row's text.</summary>
    /// <remarks>On several threads: whoever loads the catalogue waits for these tables, and so do all the threads that read cards for them.</remarks>
    private static Lazy<(HashSet<string> Texts, HashSet<string> Rows)> Printed = NewPrinted();
    private static Lazy<(HashSet<string> Texts, HashSet<string> Rows)> NewPrinted() => new(() =>
    {
        var lines = Source.Value.Text.Split('\n');
        var texts = new HashSet<string>(StringComparer.Ordinal);
        var rows = new HashSet<string>(StringComparer.Ordinal);
        foreach (var keys in OrderedWork.Run(lines.Length, index => PrintedKeysOf(lines[index])))
        {
            texts.UnionWith(keys.Texts);
            rows.UnionWith(keys.Rows);
        }
        return (texts, rows);
    });

    private static (List<string> Texts, List<string> Rows) PrintedKeysOf(string line)
    {
        List<string> texts = [], rows = [];
        var columns = line.TrimEnd('\r').Split('|');
        if (columns.Length <= 8) return (texts, rows);
        void AddText(string text) => texts.Add(columns[0] + "|" + columns[1] + "|" + text.Trim());
        var types = XmageCardText.SplitTypes(columns[5]);
        void AddRow(string text) => rows.Add(RowKey(columns[0], columns[1], columns[2], columns[4], columns[3], types, text));

        // Definitions carry the text without xmage's italic markup (reminder text), so the key does too.
        var text = XmageCardText.Clean(columns[8]);
        AddText(text);
        AddRow(text);
        // The same row in current Oracle wording (XmageCardText.WithModernWording) is the same printed program.
        var modern = XmageCardText.WithModernWording(columns[0], columns[5].Contains("Creature", StringComparison.Ordinal), text, string.Join(' ', types));
        if (modern != text)
        {
            AddText(modern);
            AddRow(modern);
            if (Flashback.HasOtherZoneFields(modern, columns[0])) AddRow(Flashback.SpellText(modern, columns[0]));
        }
        // The spell part of an instant or sorcery with flashback/other-zone fields is read as its own program.
        if (Flashback.HasOtherZoneFields(text, columns[0]))
        {
            var spell = Flashback.SpellText(text, columns[0]);
            AddText(spell);
            AddRow(spell);
        }
        // An overload spell's own targeted text is its program (Overload; SpellInterpreter.SpellFieldsOnly).
        if (OverloadSpellText(text, columns[5]) is { } overloadSpell)
        {
            AddText(overloadSpell);
            AddRow(overloadSpell);
        }
        // The modes of a modal spell ("Choose one --$* ...$* ...") are read as their own programs.
        foreach (var mode in text.Split("$* ").Skip(1)) AddText(mode);
        return (texts, rows);
    }

    private static string? OverloadSpellText(string text, string typeLine) =>
        Overload.PrintsReadableOverload(text, typeLine.Contains("Instant", StringComparison.OrdinalIgnoreCase) ? [MagicCardTypes.Instant]
            : typeLine.Contains("Sorcery", StringComparison.OrdinalIgnoreCase) ? [MagicCardTypes.Sorcery] : [])
            ? string.Join("$", text.Split('$').Where(field => !Overload.IsLine(field))).Trim() : null;

    private static string RowKey(string name, string set, string collector, string cost, string rarity, IEnumerable<string> types, string text) =>
        string.Join("|", name, set, collector.Trim(), cost.Trim(), rarity.Trim(), string.Join(' ', types), text.Trim());

    // Set|number of collector numbers printed with both an "a" and a "b" face (split and flip cards).
    private static Lazy<HashSet<string>> LetteredPairs = NewLetteredPairs();
    private static Lazy<HashSet<string>> NewLetteredPairs() => new(() =>
    {
        var letters = new Dictionary<string, HashSet<char>>(StringComparer.Ordinal);
        foreach (var line in Source.Value.Text.Split('\n'))
        {
            var columns = line.TrimEnd('\r').Split('|');
            if (columns.Length <= 8) continue;
            var number = columns[2].Trim();
            if (number.Length < 2 || !char.IsLetter(number[^1]) || !char.IsDigit(number[^2])) continue;
            var key = columns[1] + "|" + number[..^1];
            if (!letters.TryGetValue(key, out var seen)) letters[key] = seen = [];
            seen.Add(char.ToLowerInvariant(number[^1]));
        }
        return letters.Where(entry => entry.Value.Count > 1).Select(entry => entry.Key).ToHashSet(StringComparer.Ordinal);
    });

    /// <summary>One face of a split or flip card printed under one lettered collector number pair ("240a" / "240b").</summary>
    internal static bool IsLetteredFace(string? setName, string? collectorNumber) =>
        !string.IsNullOrEmpty(setName) && collectorNumber is { Length: > 1 } number && char.IsLetter(number[^1]) && char.IsDigit(number[^2])
        && LetteredPairs.Value.Contains(setName + "|" + number[..^1]);

    /// <summary>The definition is one printed row as a whole (not only its text): number, cost, rarity and types too.</summary>
    internal static bool IsPrintedRow(TCGEngine.Core.CardDefinition definition) =>
        !string.IsNullOrEmpty(definition.SetCode)
        && PrintedRows.Contains(RowKey(definition.Name, definition.SetCode, definition.CollectorNumber, definition.PrintedManaCost ?? "",
            definition.Rarity, definition.Types, definition.OracleText));

    /// <summary>Whether this exact text is printed on this card in this set in the bundled catalogue.</summary>
    internal static bool IsPrintedText(string name, string? setName, string text) =>
        !string.IsNullOrEmpty(setName) && PrintedTexts.Contains(name + "|" + setName + "|" + text.Trim());

    internal static bool HasSeparateHalf(string? setName, string? collectorNumber) =>
        !string.IsNullOrEmpty(setName) && !string.IsNullOrEmpty(collectorNumber)
        && TwoPartPrintings.Value.Contains(setName + "|" + collectorNumber.Trim());

    public static int LoadInto(MagicCardPool pool)
    {
        ArgumentNullException.ThrowIfNull(pool);
        return XmageCatalogLoader.Load(pool, XmageCardText.Parse(Source.Value.Text), Version);
    }
}

/// <summary>No card list is embedded and none was named: the Magic cards cannot be read.</summary>
public sealed class MagicCardListMissingException : InvalidOperationException
{
    public MagicCardListMissingException()
        : base("The Magic card list is missing: it is not embedded in this build and no file was named (mtg-cards-data.txt).") { }
}
