// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using System.IO.Compression;
using System.Reflection;

namespace TCGEngine.XMage.Bridge;

/// <summary>
/// The printings of XMage's card database: a card's name and rarity by set code and collector number, the sets that
/// have packs, and the basic lands of each set.
/// </summary>
/// <remarks>
/// <para>
/// <b>Why the bridge carries this at all.</b> XMage sends the cards of a pack, a pool and a deck as printings only
/// (<c>mage.view.SimpleCardView</c>: id, set code, collector number), and its own client looks the name up in the card
/// database it ships (<c>CardRepository.findCard(set, number)</c>). Which sets have packs is the same client's
/// database too (<c>NewTournamentDialog</c>: <c>ExpansionRepository.getWithBoostersSortedByReleaseDate</c>), and a
/// deck's basic lands are printings the client picks from it: the server's <c>Deck.load</c> finds a card by set and
/// number and by nothing else, which holds for every line of an imported deck too. A client without that database can
/// show neither a name nor a set list, cannot add a basic land and cannot seat a deck that is a list of names. So the
/// bridge carries the part of the database these answers need, cut from a release's own
/// <c>cards.h2</c> by <c>tools/xmage/card-index.sh</c>; rules, texts and legality stay XMage's.
/// </para>
/// <para>
/// <b>What it does not decide.</b> A printing the index does not know (a newer release's set) is shown by its printing,
/// "SET 123", and still works, because the server reads printings; a set the server lacks refuses the event in the
/// server's own words when it is created.
/// </para>
/// </remarks>
public sealed class XmageCardIndex
{
    private readonly Dictionary<string, (string Name, string Rarity)> _cards = new(StringComparer.OrdinalIgnoreCase);
    private readonly List<XmageSet> _sets = new();
    private readonly Dictionary<string, List<(int Set, string Number, string Name)>> _names = new(StringComparer.Ordinal);
    private readonly Dictionary<string, Dictionary<string, string>> _basics = new(StringComparer.OrdinalIgnoreCase);

    private static readonly Lazy<XmageCardIndex> Loaded = new(Load, LazyThreadSafetyMode.ExecutionAndPublication);

    /// <summary>The index of the release this build carries, read once on first use.</summary>
    public static XmageCardIndex Shared => Loaded.Value;

    /// <summary>The five basic lands a Limited deck may add, by the English names the protocol uses.</summary>
    public static IReadOnlyList<string> BasicLandNames { get; } = new[] { "Plains", "Island", "Swamp", "Mountain", "Forest" };

    /// <summary>The release the index was cut from, as its header names it.</summary>
    public string Release { get; private set; } = string.Empty;

    /// <summary>Every set, oldest first.</summary>
    public IReadOnlyList<XmageSet> Sets => _sets;

    /// <summary>The name and rarity of a printing, or null for one this index does not know.</summary>
    public (string Name, string Rarity)? Find(string setCode, string cardNumber)
        => _cards.TryGetValue(Key(setCode, cardNumber), out var card) ? card : null;

    /// <summary>A set by its code.</summary>
    public XmageSet? Set(string code) => _sets.FirstOrDefault(set => string.Equals(set.Code, code, StringComparison.OrdinalIgnoreCase));

    /// <summary>
    /// The printing of a basic land: the first one of the first given set that prints it, else of the newest set that
    /// does. Null only for a name that is no basic land.
    /// </summary>
    public (string SetCode, string CardNumber)? BasicLand(string name, IEnumerable<string> preferredSets)
    {
        foreach (var code in preferredSets)
            if (_basics.TryGetValue(code, out var lands) && lands.TryGetValue(name, out var number)) return (code, number);
        for (var index = _sets.Count - 1; index >= 0; index--)
            if (_basics.TryGetValue(_sets[index].Code, out var lands) && lands.TryGetValue(name, out var number))
                return (_sets[index].Code, number);
        return null;
    }

    /// <summary>
    /// The printing a line of a deck means: the one it names when that is this card, else the card's first one in the set
    /// it names, else its newest regular one (a core set or expansion before the special ones), as XMage's own deck
    /// importer replaces an outdated line (<c>CardRepository.findPreferredCoreExpansionCard</c>). Null for a name the
    /// index does not have. A card of two faces is found under both names and under its front.
    /// </summary>
    public (string Name, string SetCode, string CardNumber)? Printing(string name, string setCode = "", string cardNumber = "")
    {
        if (Printings(name) is not { } printings) return null;
        (int Set, string Number, string Name)? best = null;
        foreach (var printing in printings)
        {
            var set = _sets[printing.Set];
            if (string.Equals(set.Code, setCode, StringComparison.OrdinalIgnoreCase))
            {
                if (string.Equals(printing.Number, cardNumber, StringComparison.OrdinalIgnoreCase))
                    return (printing.Name, set.Code, printing.Number);
                if (best is not { } known || !string.Equals(_sets[known.Set].Code, setCode, StringComparison.OrdinalIgnoreCase)) best = printing;
                continue;
            }

            if (best is not { } held) { best = printing; continue; }
            var than = _sets[held.Set];
            // The sets stand in the order of their release, and so do the printings of a name.
            if (!string.Equals(than.Code, setCode, StringComparison.OrdinalIgnoreCase) && printing.Set != held.Set
                && set.Rank >= than.Rank) best = printing;
        }

        return best is { } found ? (found.Name, _sets[found.Set].Code, found.Number) : null;
    }

    private List<(int Set, string Number, string Name)>? Printings(string name)
    {
        var folded = Fold(name);
        if (_names.TryGetValue(folded, out var printings)) return printings;
        var faces = folded.Split('/', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        return faces.Length > 1 && (_names.TryGetValue(string.Join(" // ", faces), out printings) || _names.TryGetValue(faces[0], out printings))
            ? printings : null;
    }

    /// <summary>
    /// A name without what tools write differently: case, accents, ligatures and the form of the apostrophe. XMage's names
    /// are ASCII. By a table, because this project runs without ICU, where <c>Normalize</c> leaves an accent as it is.
    /// </summary>
    private static string Fold(string name)
    {
        var folded = new System.Text.StringBuilder(name.Length);
        foreach (var letter in name.Trim())
        {
            var lower = letter < 128 ? char.ToLowerInvariant(letter) : letter;
            folded.Append(lower switch
            {
                '\u2019' or '\u2018' or '`' => "'",
                '\u00c6' or '\u00e6' => "ae",
                >= '\u00c0' and <= '\u00c5' or >= '\u00e0' and <= '\u00e5' => "a",
                '\u00c7' or '\u00e7' => "c",
                >= '\u00c8' and <= '\u00cb' or >= '\u00e8' and <= '\u00eb' => "e",
                >= '\u00cc' and <= '\u00cf' or >= '\u00ec' and <= '\u00ef' => "i",
                '\u00d1' or '\u00f1' => "n",
                >= '\u00d2' and <= '\u00d6' or >= '\u00f2' and <= '\u00f6' => "o",
                >= '\u00d9' and <= '\u00dc' or >= '\u00f9' and <= '\u00fc' => "u",
                '\u00dd' or '\u00fd' or '\u00ff' => "y",
                _ => lower.ToString(),
            });
        }

        return folded.ToString();
    }

    private static string Key(string setCode, string cardNumber) => setCode + "|" + cardNumber;

    private static XmageCardIndex Load()
    {
        using var stream = Assembly.GetExecutingAssembly().GetManifestResourceStream(ResourceName)
            ?? throw new InvalidOperationException($"the bridge was built without {ResourceName}");
        return Read(new GZipStream(stream, CompressionMode.Decompress));
    }

    /// <summary>The embedded index's resource name.</summary>
    public const string ResourceName = "xmage-cards.tsv.gz";

    /// <summary>Reads an index in the format <c>tools/xmage/card-index.sh</c> writes (uncompressed).</summary>
    public static XmageCardIndex Read(Stream text)
    {
        var index = new XmageCardIndex();
        using var reader = new StreamReader(text);
        var today = DateTime.UtcNow.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture);
        XmageSet? set = null;
        while (reader.ReadLine() is { } line)
        {
            if (line.Length == 0) continue;
            if (line[0] == '#')
            {
                if (index.Release.Length == 0) index.Release = line.TrimStart('#', ' ');
                continue;
            }

            var parts = line.Split('\t');
            if (parts[0] == "S" && parts.Length >= 5)
            {
                set = new XmageSet(parts[1], parts[2], parts[3], parts[4].Contains('b'), parts[4].Contains('l'),
                    // A set of the next months is in the database before its cards have pictures anywhere.
                    string.CompareOrdinal(parts[3], today) > 0 ? 0 : parts[4].Contains('s') ? 2 : parts[4].Contains('e') ? 1 : 0);
                index._sets.Add(set);
                continue;
            }

            if (set is null || parts.Length < 3) continue;
            index._cards.TryAdd(Key(set.Code, parts[0]), (parts[1], Rarity(parts[2])));
            var folded = Fold(parts[1]);
            if (!index._names.TryGetValue(folded, out var printings)) index._names[folded] = printings = new();
            printings.Add((index._sets.Count - 1, parts[0], parts[1]));
            if (BasicLandNames.Contains(parts[1], StringComparer.Ordinal))
            {
                if (!index._basics.TryGetValue(set.Code, out var lands))
                    index._basics[set.Code] = lands = new Dictionary<string, string>(StringComparer.Ordinal);
                lands.TryAdd(parts[1], parts[0]);
            }
        }

        return index;
    }

    /// <summary>The protocol's rarity word (<c>LimitedCardView.Rarity</c>) for the index's letter.</summary>
    private static string Rarity(string letter) => letter switch
    {
        "c" => "common",
        "u" => "uncommon",
        "r" => "rare",
        "m" => "mythic",
        _ => "special",
    };
}

/// <summary>One set of XMage's card database.</summary>
/// <param name="Code">The code a pack and a printing name it by.</param>
/// <param name="Released">The release date, <c>yyyy-MM-dd</c>.</param>
/// <param name="Boosters">XMage can open packs of it.</param>
/// <param name="BasicLands">It prints basic lands.</param>
/// <param name="Rank">2 for a core set or expansion that was in Standard, 1 for another set of the eternal formats, 0 for the rest
/// and for a set that is not released yet.</param>
public sealed record XmageSet(string Code, string Name, string Released, bool Boosters, bool BasicLands, int Rank = 0);
