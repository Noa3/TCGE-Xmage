// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using System.Text.RegularExpressions;
using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>
/// Reads the deck-list formats players actually have files in.
/// </summary>
/// <remarks>
/// <para>
/// A player's decklist is the one file they own and the one they paste between tools, so it comes in
/// whatever shape the last tool wrote. Three are supported, chosen by what exists in the wild rather
/// than by what would be tidy:
/// </para>
/// <list type="bullet">
/// <item><description>
/// <b>Arena / XMage text</b> — <c>NAME:</c>, <c>FORMAT:</c>, <c>COMMANDER:</c>, a <c>DECK:</c>
/// section, and lines like <c>4 Forest (LEA) 123</c>.
/// </description></item>
/// <item><description>
/// <b>xMage <c>.dck</c></b> — the format xmage itself writes:
/// <c>LAYOUT MAIN:(0,0)(CARD_TYPE,false,50)|</c>, then <c>1 [TSR:323] Gray Merchant of
/// Asphodel</c>, with a <c>SB: </c> prefix for the sideboard. 82 real files in one Commander
/// collection use exactly this and nothing else.
/// </description></item>
/// <item><description>
/// <b>Bare list</b> — one <c>4 Card Name</c> per line, no header. What a spreadsheet export and a
/// deck recipe in a chat window both look like.
/// </description></item>
/// </list>
/// <para>
/// The format is detected, not asked for, because a player should not have to know which one they
/// have. A file that parses as more than one is read as the one whose markers are present, and the
/// format is reported so a client can show what was read.
/// </para>
/// <para>
/// <b>A card is never silently dropped.</b> A deck that loads with 20 of its 60 cards is worse than
/// one that refuses, so an unread line is a warning with its line number and the deck load fails on
/// it. That is the same rule the card importer follows, and for the same reason: a card that is
/// quietly missing is a bug a player finds out about mid-match.
/// </para>
/// </remarks>
public static partial class DeckFormats
{
    /// <summary>Which format a file turned out to be in.</summary>
    public enum Format
    {
        /// <summary>NAME:/FORMAT:/COMMANDER:/DECK: with "4 Forest (LEA) 123" lines.</summary>
        ArenaText,

        /// <summary>xmage's .dck: a LAYOUT line and "1 [SET:123] Name" lines.</summary>
        XMageDck,

        /// <summary>Nothing but card lines.</summary>
        BareList,
    }

    /// <summary>A parsed deck, before names are resolved against a card pool.</summary>
    public sealed record Parsed(
        string Name,
        string Format,
        string? Commander,
        IReadOnlyList<Entry> Cards,
        IReadOnlyList<string> Sideboard,
        IReadOnlyList<string> Warnings)
    {
        public int Total => Cards.Sum(c => c.Count);

        /// <summary>The finish a <c>*F*</c> or <c>*E*</c> on the <c>COMMANDER:</c> header asks for, or none.</summary>
        public string CommanderFinish { get; init; } = CardFinish.None;

        /// <summary>The header card under the neutral name the shared deck import uses: <see cref="Commander"/>.</summary>
        public string? Leader => Commander;

        /// <summary>The header card's finish under the neutral name: <see cref="CommanderFinish"/>.</summary>
        public string LeaderFinish => CommanderFinish;

        /// <summary>The <c># VERSION:</c> lines of a text of this engine's own (<see cref="CopyVersions"/>); no other dialect has any.</summary>
        public IReadOnlyList<CopyVersions.Line> Versions { get; init; } = Array.Empty<CopyVersions.Line>();

        /// <summary>
        /// The game format this deck declares, or null when it declares none the engine knows.
        /// </summary>
        /// <remarks>
        /// <para>
        /// The deck file says <c>FORMAT: Limited</c> and this is where that becomes a rule. Until
        /// now the header was a string that stopped at the loader: the cards were read correctly
        /// and the declared format went nowhere, so a Limited deckfile loaded as a Custom deck and
        /// was then held to whatever the lobby happened to say. A deck that carries its own rules
        /// and a lobby that carries its own are two sources for one fact, and only one of them was
        /// reaching the engine.
        /// </para>
        /// <para>
        /// Null for a name the engine does not know rather than a guess, because
        /// <c>FORMAT: Vintage</c> is a real format this engine has no rules for, and treating it as
        /// Constructed would start a game nobody asked for with decks the format forbids. The
        /// caller gets null and decides; the loader does not pick.
        /// </para>
        /// </remarks>
        public MagicFormat? GameFormat => MagicFormat.ByName(Format);

        /// <summary>
        /// The deck's Signature Spell (Oathbreaker, <see cref="MagicOathbreaker"/>) as its <c>SIGNATURE:</c> line
        /// names it, or null. An XMage <c>.dck</c> keeps it as an <c>SB:</c> line instead; a reader that knows the
        /// deck is for Oathbreaker pairs those lines with <see cref="MagicOathbreaker.AssignXMageCommandZone"/>.
        /// </summary>
        /// <summary>The deck's second commander (CR 702.124): a <c>PARTNER:</c> line, or the second command-zone line of an XMage file once
        /// <see cref="MagicPartner.AssignXMageCommandZone"/> has paired it.</summary>
        public string? Partner { get; init; }

        /// <summary>What the reading set aside and the player should be told (a companion, CR 702.139: not a commander).</summary>
        public IReadOnlyList<string> Notes { get; init; } = Array.Empty<string>();

        public string? SignatureSpell { get; init; }

        /// <summary>The lines of <see cref="Sideboard"/> as entries, in file order.</summary>
        public IReadOnlyList<Entry> SideboardEntries { get; init; } = Array.Empty<Entry>();
    }

    /// <summary>
    /// One card line.
    /// </summary>
    /// <param name="Name">The printed name, as the file gives it.</param>
    /// <param name="Count">How many.</param>
    /// <param name="SetCode">The set, when the file names one. Lower-cased.</param>
    /// <param name="CollectorNumber">The number within the set, when the file names one.</param>
    public sealed record Entry(string Name, int Count, string? SetCode, string? CollectorNumber)
    {
        /// <summary>
        /// The other halves of a split card, when the line named one.
        /// </summary>
        /// <remarks>
        /// A split card is one card in a deck and two halves on the battlefield, and a deck list
        /// names it the way the sheet does: "1 Cut // Ribbons". xmage's catalogue holds the halves as
        /// two rows with the same collector number - "223a" and "223b" - because they are two faces of
        /// one card, so "Cut // Ribbons" is a name the pool has never heard of.
        ///
        /// The halves are what a player draws and casts, so a split line becomes one entry per half.
        /// The count goes with each, because each half is cast for its own cost and neither is
        /// discardable while the other is in hand.
        /// </remarks>
        public IReadOnlyList<string> Halves { get; init; } = Array.Empty<string>();

        /// <summary>The whole name of the "A // B" line this half was read from; null for every other line.</summary>
        public string? SplitName { get; init; }

        /// <summary>The finish the line asks for (<c>*F*</c> foil, <c>*E*</c> etched); empty for an ordinary copy.</summary>
        public string Finish { get; init; } = CardFinish.None;
    }

    /// <summary>
    /// "A // B" is one card of the deck (CR 709.2, 712.8a, 715.4): it becomes the whole card where the catalogue has it under
    /// that name, and its front for a card of two faces or an adventurer. Two halves the catalogue holds only as cards of
    /// their own stay two entries that keep their <see cref="Entry.SplitName"/>.
    /// </summary>
    public static Parsed WithWholeCards(Parsed parsed, Func<string, CardDefinition?> find)
    {
        if (parsed.Cards.All(entry => entry.SplitName is null)) return parsed;
        static bool Spell(CardDefinition card) => card.Types.Count == 1 && card.Types[0] is MagicCardTypes.Instant or MagicCardTypes.Sorcery;
        var cards = new List<Entry>();
        for (var at = 0; at < parsed.Cards.Count; at++)
        {
            var entry = parsed.Cards[at];
            var one = entry.SplitName is not { } whole ? null
                : find(whole) is { } printed && printed.Name.Contains("//", StringComparison.Ordinal) ? whole
                : find(entry.Name) is { } front && !(Spell(front) && find(whole.Split(" // ")[^1]) is { } back && Spell(back)) ? entry.Name
                : null;
            if (one is null) { cards.Add(entry); continue; }
            cards.Add(entry with { Name = one, SplitName = null });
            at += entry.SplitName!.Split(" // ").Length - 1;
        }
        return parsed with { Cards = cards };
    }

    /// <summary>xmage's own line: "1 [TSR:323] Gray Merchant of Asphodel", optionally "SB: " prefixed.</summary>
    // The set code is [A-Za-z0-9]+ because xmage writes "ZNC" and "CON_" and "PROMO" and "22a" as
    // numbers: restricting it to letters silently refused every card from a set whose code has a digit
    // in it, and the failure read as "cannot read this line" rather than as a bad pattern.
    [GeneratedRegex(@"^(?<sideboard>SB:\s*)?(?<count>\d+)\s+\[(?<set>[A-Za-z0-9_]+):(?<number>[^\]]+)\]\s*(?<name>.+)$", RegexOptions.None)]
    private static partial Regex XMageLine();

    /// <summary>Arena: "4 Forest (LEA) 123", with the set and the number both optional.</summary>
    // The name is greedy and the set is only taken when it is parenthesised at the end, because "1
    // Balan, Wandering Knight" is one card and a pattern that looks for a trailing token reads
    // "Knight" as a collector number and loses it from the name. A collector number here is
    // parenthesised-set-and-bare-number, and a name that ends in a word is far more common than a
    // name that ends in a number.
    // Matched without backtracking. The name, the blanks after it and the blanks at the end of the line can share
    // a run of blanks in every way, and a backtracking matcher tries them all: about 50 ms for one line of 300
    // characters, 17 s for an upload full of such lines. This matcher reads a line in one pass, whatever it
    // holds. The source generator offers no such matcher, so the pattern is an ordinary instance.
    private static readonly Regex ArenaLinePattern = new(
        @"^(?<count>\d+)[xX]?\s+(?<name>[^\(]+?)\s*"
        // Der Set-Code ist bei Arena normalerweise ein Kuerzel ohne Leerzeichen, aber ein
        // ausgeschriebener Set-Name ist gueltig und war hier nicht lesbar: "4 Madrush Cyclops
        // (Alara Reborn)" fiel durch und die Karte fehlte im Deck, ohne dass die Zeile als
        // fehlerhaft auffiel - sie stand einfach nicht drin. Der Namens-Teil ist deshalb alles
        // bis zur ersten Klammer, der Set-Teil alles zwischen den Klammern.
        + @"(?:\((?<set>[^\)]+)\)\s*(?<number>[0-9a-zA-Z*\-]+)?)?\s*$",
        RegexOptions.NonBacktracking);

    private static Regex ArenaLine() => ArenaLinePattern;

    /// <summary>
    /// The longest line that is read as a card line.
    /// </summary>
    /// <remarks>
    /// <para>
    /// No card line is this long: the longest card name has 141 characters. The limit was the first answer to
    /// a pattern that has several places that take blanks one after the other: on a line of a count, a name, a
    /// run of blanks and a parenthesis that never closes it tried every way to share the blanks among them.
    /// Measured without the limit: 1,000 blanks 1.8 s, 2,000 blanks 14 s, 5,000 blanks 228 s. An upload may be
    /// 100,000 characters and the server reads it here.
    /// </para>
    /// <para>
    /// The limit alone left about 50 ms for one such line of 300 characters, 17 s for an upload full of them.
    /// The card-line pattern is therefore matched without backtracking (<see cref="ArenaLine"/>), which reads
    /// any line in one pass. The limit stays: no pattern is asked about a line no tool writes.
    /// </para>
    /// <para>
    /// A longer line is reported like any other line that is no card, and the deck load fails on it. Lines
    /// that are not matched against a pattern - comments, headers, xmage's LAYOUT block - may be any length.
    /// </para>
    /// </remarks>
    public const int MaxLineLength = DeckList.MaxLineLength;

    private static string TooLong(int lineNumber) =>
        $"line {lineNumber}: longer than {MaxLineLength} characters - no card line is that long, so it was not read";

    [GeneratedRegex(@"^LAYOUT\s+(MAIN|SIDEBOARD|TOKEN|MAINDECK)", RegexOptions.IgnoreCase)]
    private static partial Regex LayoutMark();

    [GeneratedRegex(@"^(?:SB:\s*)?\d+\s+\[[A-Za-z0-9_]+:[^\]]+\]", RegexOptions.None)]
    private static partial Regex XMageMark();

    [GeneratedRegex(@"^(NAME|FORMAT|COMMANDER|PARTNER|SIGNATURE|DECK|SIDEBOARD):", RegexOptions.IgnoreCase)]
    private static partial Regex HeaderMark();

    /// <summary>Reads a deck file in whichever format it is in.</summary>
    /// <param name="text">The whole file.</param>
    /// <param name="fallbackName">Used when the file names nothing.</param>
    public static Parsed Read(string text, string fallbackName = "Imported deck")
    {
        ArgumentNullException.ThrowIfNull(text);

        return Detect(text) switch
        {
            Format.XMageDck => ReadXMage(text, fallbackName),
            Format.ArenaText => ReadArena(text, fallbackName),
            _ => ReadBare(text, fallbackName),
        };
    }

    /// <summary>Which format a file is in, from the markers it carries.</summary>
    public static Format Detect(string text)
    {
        ArgumentNullException.ThrowIfNull(text);

        // A LAYOUT line is decisive when it is there, but it is not always there: measured over the
        // 82 files in a Commander collection, 78 begin straight with card lines and several carry no
        // LAYOUT at all. So the card line decides as well, and it is the better signal - "1 [ZNC:10]
        // Admonition Angel" is xmage and nothing else writes it.
        //
        // Line by line, and each mark looked for at the start of its line only. The marks used to be searched
        // in the whole text with patterns that begin by skipping blanks, and those skip across lines: a text of
        // 100,000 line breaks was scanned from every one of them to the end, which took five minutes.
        var arena = false;
        foreach (var raw in text.Split('\n'))
        {
            var line = raw.TrimStart();
            if (line.Length == 0)
                continue;

            // A LAYOUT block runs to thousands of characters; its mark is in the first few.
            var head = line.Length > 64 ? line[..64] : line;
            if (LayoutMark().IsMatch(head) || (line.Length <= MaxLineLength && XMageMark().IsMatch(line)))
                return Format.XMageDck;

            arena |= HeaderMark().IsMatch(head) || raw.Trim(' ', '\t', '\r').Equals("Deck", StringComparison.OrdinalIgnoreCase);
        }

        return arena ? Format.ArenaText : Format.BareList;
    }

    /// <summary>The file extension that usually goes with a format, for a save dialog.</summary>
    public static string ExtensionFor(Format format) => format switch
    {
        Format.XMageDck => ".dck",
        _ => ".txt",
    };

    private static Parsed ReadXMage(string text, string fallbackName)
    {
        var name = fallbackName;
        var commander = (string?)null;
        var cards = new List<Entry>();
        var sideboard = new List<Entry>();
        var sideboardLines = new List<Entry>();
        var warnings = new List<string>();
        var lineNumber = 0;

        foreach (var raw in text.Split('\n'))
        {
            lineNumber++;
            var line = raw.Trim('\r', ' ', '\t');

            if (line.Length == 0)
                continue;

            // SB:-Zeilen sammeln. Welche davon der Kommandeur ist, entscheidet sich weiter unten:
            // es ist die letzte vor dem LAYOUT-Block. Der Unterschied ist nicht kosmetisch - die
            // Zeilen davor sind ein echtes Sideboard und gehoeren in ein Deck, das ausgeteilt wird.
            if (line.StartsWith("SB:", StringComparison.OrdinalIgnoreCase) && line.Length <= MaxLineLength
                && XMageLine().Match(line) is { Success: true } sb && sb.Groups["sideboard"].Success)
            {
                sideboardLines.Add(new Entry(
                    sb.Groups["name"].Value.Trim(),
                    int.TryParse(sb.Groups["count"].Value, out var c) && c > 0 ? c : 1,
                    sb.Groups["set"].Value.ToLowerInvariant(),
                    sb.Groups["number"].Value.Trim()));
                continue;
            }

            if (line.StartsWith("LAYOUT", StringComparison.OrdinalIgnoreCase))
            {
                // Measured over 82 real files: not one "SB: " line comes after the SIDEBOARD layout.
                // xmage writes the layout line as a trailing block, so it marks nothing. The prefix on
                // the card is the only signal that says which deck a card is in, and using the layout
                // as a state machine put every sideboard card into the deck that gets dealt.
                continue;
            }

            if (line.StartsWith("NAME:", StringComparison.OrdinalIgnoreCase))
            {
                name = line[5..].Trim();
                continue;
            }

            if (line.StartsWith("AUTHORS:", StringComparison.OrdinalIgnoreCase) ||
                line.StartsWith("LAYOUT", StringComparison.OrdinalIgnoreCase))
                continue;

            if (line.Length > MaxLineLength)
            {
                warnings.Add(TooLong(lineNumber));
                continue;
            }

            var match = XMageLine().Match(line);

            if (!match.Success)
            {
                warnings.Add($"line {lineNumber}: cannot read '{line}' as a card line");
                continue;
            }

            if (!int.TryParse(match.Groups["count"].Value, out var count) || count < 1)
            {
                warnings.Add($"line {lineNumber}: '{line}' has an invalid count");
                continue;
            }

            var printed = match.Groups["name"].Value.Trim();

            // A split card is one card in a deck and two halves on the battlefield, and xmage's
            // catalogue holds the halves as two rows with the same collector number - "223a" and
            // "223b". A deck that names "Cut // Ribbons" is naming both, so both are what it needs.
            var halves = printed.Contains("//", StringComparison.Ordinal)
                ? printed.Split("//", StringSplitOptions.RemoveEmptyEntries)
                    .Select(n => n.Trim())
                    .Where(n => n.Length > 0)
                    .ToList()
                : new List<string>();

            var entry = new Entry(
                halves.Count > 0 ? halves[0] : printed,
                count,
                match.Groups["set"].Value.ToLowerInvariant(),
                match.Groups["number"].Value.Trim())
            {
                Halves = halves,
            };

            var target = match.Groups["sideboard"].Success ? sideboard : cards;

            // A split line contributes one entry per half, because the pool has one card per half
            // and a name the pool has never heard of is a deck that will not load.
            if (halves.Count > 0)
            {
                foreach (var half in halves)
                    target.Add(new Entry(half, count, entry.SetCode, entry.CollectorNumber) { SplitName = string.Join(" // ", halves) });
            }
            else
            {
                target.Add(entry);
            }
        }

        // Der Kommandeur steht in der SB:-Zeile.
        //
        // Das ist keine Vermutung mehr, sondern an einer Datei aus dem xmage-Repo selbst geprueft
        // (sample-decks/Commander/Kaldheim/Elven Empire (BG).dck, Commit 4ba05286):
        //
        //     1 [KHC:14] Wolverine Riders
        //     1 [9ED:283] Wood Elves
        //     SB: 1 [KHC:1] Lathril, Blade of the Elves
        //     LAYOUT MAIN:(1,8)(CARD_TYPE,false,55)|([ELD:331],[KHC:11],[SUM:274])...
        //
        // Die Datei hat kein COMMANDER:-Feld. Die vorherige Fassung nahm "die erste Karte des
        // Mainboards ist der Kommandeur" und behauptete im Kommentar, das sei keine Vermutung. Es
        // war eine: 52 von 63 Kommandreuren der Testsammlung wurden dadurch als nicht legendaer
        // eingestuft, was wie ein Datenfehler im Katalog aussah und keiner war. Scryfall bestaetigt
        // alle 73 Kommandeure aus den SB:-Zeilen als legendär, ohne eine einzige Ausnahme.
        //
        // SB: heisst hier also nicht "Sideboard", sondern "Kommandeur". Ueber 82 Dateien einer
        // Kommandeurssammlung fuehren 79 eine solche Zeile, und die drei ohne sind die, die keine
        // Mainboard-Karten haben.
        //
        // Die SB:-Zeilen werden deshalb nicht mehr als Sideboard gezaehlt - das wuerde den
        // Kommandeur in ein Deck mischen, das er nicht spielt.
        // Der Kommandeur steht als ERSTE SB:-Zeile. Alles danach ist ein echtes Sideboard.
        //
        // Das ist an zwei Quellen geprueft und nicht geraten:
        //
        // - sample-decks/Commander/Kaldheim/Elven Empire (BG).dck aus dem xmage-Repo (Commit
        //   4ba05286) fuehrt genau eine SB:-Zeile, "SB: 1 [KHC:1] Lathril, Blade of the Elves",
        //   direkt vor dem LAYOUT-Block. Die ganze Datei kennt das Wort Sideboard nicht.
        // - Ueber die 82 Dateien einer Kommandeurssammlung fuehren 79 eine SB:-Zeile, und in 76
        //   ist die erste genau der Kommandeur. Die restlichen drei haben ebenfalls genau eine,
        //   und Scryfall fuehrt sie unter einem Druck ohne "Legendary" im type_line, waehrend ein
        //   anderer Druck derselben Karte ihn fuehrt - Jorn, God of Winter, Tovolar, Dire Overlord.
        //
        // Nicht die letzte SB:-Zeile: eine Datei aus der Sammlung fuehrt
        // "SB: 1 [CMM:685] Meren of Clan Nel Toth" und danach "SB: 4 [DKM:70] swamp". Dort ist die
        // erste der Kommandeur und die zweite ein Sideboard aus vier Kopien, und eine Regel, die
        // die letzte nimmt, macht den Sumpf zum Kommandeur.
        //
        // Die fruehere Fassung nahm "die erste Mainboard-Karte ist der Kommandeur" und behauptete
        // im Kommentar, das sei keine Vermutung. Es war eine, und sie hat 52 von 63 Kommandreuren
        // als gewoehnliche Kreaturen aussehen lassen - was wie ein Datenfehler im Katalog wirkte und
        // keiner war. Die Kartenanzahl hat mit der Frage nichts zu tun; die Position im File schon.
        if (commander is null && sideboardLines.Count > 0)
        {
            commander = sideboardLines[0].Name;
            sideboardLines.RemoveAt(0);
        }

        foreach (var entry in sideboardLines)
            sideboard.Add(entry);

        if (cards.Count == 0)
        {
            // Measured: three of 82 files in a Commander collection look like this. One is xmage's
            // empty template and two are decks where only a sideboard was saved. Saying which is
            // more use to a player than "no card lines", because the difference is a file they have
            // to fill in and a file that is complete.
            //
            // Gezaehlt wird, was gelesen wurde - nicht, was am Ende uebrig ist. Ein Deck, dessen
            // einzige Zeile der Kommandeur ist, hat danach kein Sideboard mehr, war aber nie leer,
            // und "leere Vorlage" waere die falsche Diagnose fuer eine Datei, in der eine Karte
            // steht.
            var read = sideboard.Count + (commander is not null ? 1 : 0);

            warnings.Add(read > 0
                ? $"the file holds {read} card(s) outside a main deck - it is a Commander deck that was not filled in"
                : "the file contains no card lines at all - it looks like an empty template");
        }

        return new Parsed(name, "Commander", commander, cards, sideboard.Cast<Entry>().Select(Describe).ToList(), warnings)
        {
            SideboardEntries = sideboard.ToList(),
        };
    }

    /// <summary>
    /// Whether a deck file names a Commander deck, by its name or by its size.
    /// </summary>
    /// <remarks>
    /// A heuristic, and it is stated as one. A Commander deck is 100 cards; a bare list of 100 cards
    /// is almost certainly one too, and calling it something else would drop the commander on the
    /// floor. What it must not do is claim a deck is Commander because of its name alone, so the size
    /// check is the one that decides and the name only adds to it.
    /// </remarks>
    private static Parsed ReadArena(string text, string fallbackName)
    {
        var name = fallbackName;
        var format = "Custom";
        var commander = (string?)null;
        var signatureSpell = (string?)null;
        var partner = (string?)null;
        var commanderFinish = CardFinish.None;
        var cards = new List<Entry>();
        var sideboard = new List<Entry>();
        var warnings = new List<string>();
        var lineNumber = 0;
        var inSideboard = false;

        foreach (var raw in text.Split('\n'))
        {
            lineNumber++;
            var line = raw.Trim('\r', ' ', '\t');

            if (line.Length == 0 || line.StartsWith('#') || line.StartsWith("//", StringComparison.Ordinal))
                continue;

            if (line.StartsWith("NAME:", StringComparison.OrdinalIgnoreCase))
            {
                name = line[5..].Trim();
                continue;
            }

            if (line.StartsWith("FORMAT:", StringComparison.OrdinalIgnoreCase))
            {
                format = line[7..].Trim();
                continue;
            }

            if (line.StartsWith("COMMANDER:", StringComparison.OrdinalIgnoreCase))
            {
                // A mark on the header is the commander's: taken off, so the name is found (as in the editor).
                commanderFinish = TakeFinishMark(line[10..].Trim(), out var value);
                value = value.Trim();
                commander = value.Length == 0 || value.Equals("NONE", StringComparison.OrdinalIgnoreCase)
                    ? null
                    : value;
                if (commander is null) commanderFinish = CardFinish.None;
                continue;
            }

            // The second commander (CR 702.124), the same header DeckList reads and writes.
            if (line.StartsWith(DeckList.PartnerHeader, StringComparison.OrdinalIgnoreCase))
            {
                var value = line[DeckList.PartnerHeader.Length..].Trim();
                partner = value.Length == 0 || value.Equals("NONE", StringComparison.OrdinalIgnoreCase) ? null : value;
                continue;
            }

            // Oathbreaker's Signature Spell, the same header DeckList reads and writes.
            if (line.StartsWith(DeckList.SignatureHeader, StringComparison.OrdinalIgnoreCase))
            {
                var value = line[DeckList.SignatureHeader.Length..].Trim();
                signatureSpell = value.Length == 0 || value.Equals("NONE", StringComparison.OrdinalIgnoreCase)
                    ? null
                    : value;
                continue;
            }

            if (line.StartsWith("SIDEBOARD:", StringComparison.OrdinalIgnoreCase))
            {
                inSideboard = true;
                continue;
            }

            if (line.Equals("Deck", StringComparison.OrdinalIgnoreCase)
                || line.StartsWith("DECK:", StringComparison.OrdinalIgnoreCase) || line.StartsWith("LAYOUT", StringComparison.OrdinalIgnoreCase))
                continue;

            if (line.StartsWith("SB:", StringComparison.OrdinalIgnoreCase))
            {
                line = line[3..].Trim();
                inSideboard = true;
            }

            if (line.Length > MaxLineLength)
            {
                warnings.Add(TooLong(lineNumber));
                continue;
            }

            if (TryParseArenaEntry(line, out var entry, out var problem))
            {
                var target = inSideboard ? sideboard : cards;

                // A split line contributes one entry per half, because the pool has one card per
                // half and a name the pool has never heard of is a deck that will not load.
                foreach (var half in entry!.Halves.Count > 0 ? entry.Halves : new[] { entry.Name })
                    target.Add(new Entry(half, entry.Count, entry.SetCode, entry.CollectorNumber) { Finish = entry.Finish, SplitName = WholeName(entry) });
            }
            else if (problem is not null)
            {
                warnings.Add($"line {lineNumber}: {problem}");
            }
        }

        if (cards.Count == 0)
            warnings.Add("The file contains no card lines.");

        return new Parsed(name, format, commander, cards, sideboard.Cast<Entry>().Select(Describe).ToList(), warnings)
        {
            SignatureSpell = signatureSpell,
            Partner = partner,
            SideboardEntries = sideboard.ToList(),
            CommanderFinish = commanderFinish,
        };
    }

    private static string? WholeName(Entry entry) => entry.Halves.Count > 1 ? string.Join(" // ", entry.Halves) : null;

    /// <summary>A sideboard card as one line, for a report a player can read.</summary>
    private static string Describe(Entry entry) =>
        $"{entry.Count} {entry.Name}" + (entry.SetCode is null ? string.Empty : $" ({entry.SetCode}) {entry.CollectorNumber}");

    private static Parsed ReadBare(string text, string fallbackName)
    {
        var cards = new List<Entry>();
        var warnings = new List<string>();
        var lineNumber = 0;

        foreach (var raw in text.Split('\n'))
        {
            lineNumber++;
            var line = raw.Trim('\r', ' ', '\t');

            if (line.Length == 0 || line.StartsWith('#') || line.StartsWith("//", StringComparison.Ordinal))
                continue;

            if (line.Length > MaxLineLength)
            {
                warnings.Add(TooLong(lineNumber));
                continue;
            }

            if (TryParseArenaEntry(line, out var entry, out var problem))
            {
                foreach (var half in entry!.Halves.Count > 0 ? entry.Halves : new[] { entry.Name })
                    cards.Add(new Entry(half, entry.Count, entry.SetCode, entry.CollectorNumber) { Finish = entry.Finish, SplitName = WholeName(entry) });
            }
            else if (problem is not null)
            {
                warnings.Add($"line {lineNumber}: {problem}");
            }
        }

        if (cards.Count == 0)
            warnings.Add("The file contains no card lines.");

        return new Parsed(fallbackName, "Custom", null, cards, Array.Empty<string>(), warnings);
    }

    /// <summary>
    /// Takes a finish mark off the end of a card line: <c>*F*</c> for a foil copy, <c>*E*</c> for an etched one, in
    /// either case, as Moxfield and this program write it. Returns the finish and the line without the mark; a line
    /// without one comes back unchanged, with <see cref="CardFinish.None"/>.
    /// </summary>
    public static string TakeFinishMark(string line, out string rest) => DeckList.TakeFinishMark(line, out rest);

    private static bool TryParseArenaEntry(string line, out Entry? entry, out string? problem)
    {
        entry = null;
        problem = null;
        var finish = TakeFinishMark(line, out line);

        // A split line names two halves, and the catalogue has them separately.
        var split = line.IndexOf(" // ", StringComparison.Ordinal);

        if (split > 0)
        {
            var head = line[..split].Trim();
            var countText = head.Split(' ', StringSplitOptions.RemoveEmptyEntries).FirstOrDefault();

            if (int.TryParse(countText, out var halves) && halves > 0)
            {
                var halfNames = line[(split + 4)..]
                    .Split(" // ", StringSplitOptions.RemoveEmptyEntries)
                    .Select(n => n.Trim())
                    .Where(n => n.Length > 0)
                    .ToList();

                if (halfNames.Count > 1)
                {
                    entry = new Entry(halfNames[0], halves, null, null) { Halves = halfNames, Finish = finish };
                    return true;
                }
            }
        }

        var match = ArenaLine().Match(line);

        if (!match.Success)
        {
            problem = $"cannot read '{line}' - expected a count followed by a card name";
            return false;
        }

        if (!int.TryParse(match.Groups["count"].Value, out var count) || count < 1)
        {
            problem = $"'{line}' has an invalid count";
            return false;
        }

        var cardName = match.Groups["name"].Value.Trim();

        if (cardName.Length == 0)
        {
            problem = $"'{line}' has no card name";
            return false;
        }

        var set = match.Groups["set"].Success ? match.Groups["set"].Value.ToLowerInvariant() : null;
        var number = match.Groups["number"].Success && match.Groups["number"].Value.Length > 0
            ? match.Groups["number"].Value
            : null;

        entry = new Entry(cardName, count, set, number) { Finish = finish };
        return true;
    }
}
