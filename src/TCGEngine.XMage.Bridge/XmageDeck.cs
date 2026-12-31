// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using System.Globalization;
using System.Text.RegularExpressions;

namespace TCGEngine.XMage.Bridge;

/// <summary>One counted card of a deck, with the printing the text named when it named one.</summary>
/// <param name="Amount">How many copies. XMage accepts any count in a line and caps what it ships per entry itself.</param>
/// <param name="Name">The card's name as the player wrote it.</param>
/// <param name="SetCode">The expansion code, or empty when the text named none. XMage loads a card by this and the number.</param>
/// <param name="CardNumber">The collector number, or empty when the text named none.</param>
public sealed record XmageDeckEntry(int Amount, string Name, string SetCode, string CardNumber);

/// <summary>
/// A deck in the shape XMage wants it: a main deck, a sideboard, and a name.
/// </summary>
/// <remarks>
/// <para>
/// <b>Why the bridge reads deck text at all.</b> The client's deck hand-over is text
/// (<c>ImportDeckMessage.Text</c>, "the deck text, in the format <c>DeckListLoader</c> reads"), and
/// XMage's is a <c>mage.cards.decks.DeckCardLists</c> object carried by the join and deck calls
/// (<c>execplan/xmage-bridge.md</c>: "Decks travel to the server as DeckCardLists on the join/start
/// calls, not as files"). Somebody has to turn one into the other, and it is not the client.
/// </para>
/// <para>
/// <b>Nothing is dropped, and nothing is guessed.</b> An unreadable line, an unsupported zone or a
/// name that is missing is a refusal that names what it could not read - the same fail-closed rule the
/// own server applies (<c>src/TCGEngine.Server/UploadedDeckParser.cs</c>: "A deck that quietly loses a
/// line is a game that starts with cards nobody chose"). Reading is one step and finding printings the next:
/// <see cref="TryWithPrintings"/> gives every card the set and number the server loads it by.
/// </para>
/// <para>
/// <b>The grammar.</b> The same notations the client writes and reads
/// (the client's <c>DeckDialects</c>): XMage's own
/// <c>SB: 4 [M19:123] Card Name</c>, the count-first lines every tool writes
/// (<c>4 Card Name</c>, <c>4x Card Name</c>), the Scryfall/MTGJSON trailing printing
/// (<c>4 Card Name (M19) 123</c>), the section words (<c>Commander:</c>, <c>Sideboard:</c>,
/// <c>[Main]</c>, <c>[Sideboard]</c>, <c>Deck</c>, <c>Mainboard</c>), XMage's <c>.dck</c> headers
/// (<c>#name</c>, <c>#boardid</c>, <c>// deck:</c>) and this application's own headers (<c>NAME:</c>,
/// <c>FORMAT:</c>, <c>COMMANDER:</c>, <c>PARTNER:</c>, <c>SIGNATURE:</c>, <c>SIDE:</c>).
/// </para>
/// <para>
/// <b>Where a commander goes.</b> Into the sideboard: XMage's Commander formats read the commanders, an Oathbreaker's
/// Signature Spell and a companion from there (<c>AbstractCommander.validate</c>, <c>GameCommanderImpl.init</c>) and
/// refuse a deck whose sideboard is empty.
/// </para>
/// </remarks>
public sealed record XmageDeck(
    string Name,
    IReadOnlyList<XmageDeckEntry> Main,
    IReadOnlyList<XmageDeckEntry> Sideboard)
{
    /// <summary>The largest deck text the bridge reads at all, taken from the own server's identical cap.</summary>
    public const int MaxCharacters = 100_000;

    /// <summary>The largest copy count a deck may add up to. A backstop against a line whose count is a plausible-looking number.</summary>
    public const int MaxCards = 2_000;

    /// <summary>The longest card line any of the supported tools writes. A longer line is refused, not parsed - see <c>DeckDialects.LongestLine</c> for the same limit and its reason.</summary>
    public const int MaxLineLength = 300;

    /// <summary>Cards in the main deck and the commanders beside it, which XMage's sideboard list carries.</summary>
    public int MainCards => Main.Sum(entry => entry.Amount) + Commanders;

    /// <summary>How many cards of the sideboard are commanders or a Signature Spell.</summary>
    public int Commanders { get; init; }

    /// <summary>Cards in the sideboard.</summary>
    public int SideboardCards => Sideboard.Sum(entry => entry.Amount);

    /// <summary>
    /// Reads deck text into a deck, or says why it cannot. <paramref name="name"/> is the label to use
    /// when the text names none; a deck that names itself wins over it, because that is the name the
    /// player gave the file.
    /// </summary>
    public static bool TryRead(string name, string text, out XmageDeck? deck, out string? error)
    {
        deck = null;
        error = null;

        if (string.IsNullOrWhiteSpace(text))
        {
            error = "The deck is empty.";
            return false;
        }

        if (text.Length > MaxCharacters)
        {
            error = $"The deck is larger than {MaxCharacters} characters.";
            return false;
        }

        var main = new List<XmageDeckEntry>();
        var side = new List<XmageDeckEntry>();
        // Named by a header of this application, which lists the card among the cards of the deck as well.
        var headed = new List<XmageDeckEntry>();
        var commanders = new List<XmageDeckEntry>();
        var companions = new List<XmageDeckEntry>();
        var unread = new List<string>();
        var dropped = 0;
        var typed = string.IsNullOrWhiteSpace(name) ? null : name.Trim();
        string? fileNamed = null;
        var zone = Section.Main;

        foreach (var raw in text.Replace("\r", string.Empty, StringComparison.Ordinal).Split('\n'))
        {
            var line = raw.Trim();
            if (line.Length == 0) continue;
            if (line.Length > MaxLineLength)
            {
                unread.Add(line[..40]);
                continue;
            }

            // XMage's own header lines and any comment: "#name", "#boardid", "// deck: ...".
            if (line[0] == '#' || line.StartsWith("//", StringComparison.Ordinal))
            {
                if (line.StartsWith("#name", StringComparison.OrdinalIgnoreCase))
                {
                    // The name the deck carries is the name its author gave it, and it wins over the label
                    // the message brought - the same precedence the own server's reader uses ("the name to
                    // use when the file names none").
                    var named = line[5..].Trim();
                    if (named.Length > 0) fileNamed ??= named;
                }

                continue;
            }

            // This application's format header. The room's format is what XMage was created with, so a
            // line that names a different one is a contradiction rather than information.
            if (line.StartsWith("FORMAT:", StringComparison.OrdinalIgnoreCase)) continue;
            if (line.StartsWith("NAME:", StringComparison.OrdinalIgnoreCase))
            {
                if (line[5..].Trim() is { Length: > 0 } named) fileNamed ??= named;
                continue;
            }

            if (CommandHeaders.FirstOrDefault(header => line.StartsWith(header, StringComparison.OrdinalIgnoreCase)) is { } command
                && line[command.Length..].Trim() is { Length: > 0 } commanded)
            {
                if (commanded.Equals("NONE", StringComparison.OrdinalIgnoreCase)) continue;
                if (TryCardLine(commanded, out var commander, out _)) headed.Add(commander with { Amount = 1 });
                else unread.Add(line);
                continue;
            }

            if (IsSectionHeader(line, out var found))
            {
                // A maybeboard has nowhere to go: DeckCardLists holds a card list and
                // a sideboard list and nothing else (tests/fixtures/xmage/xmage-java-classes.txt). Counting
                // those cards and saying so is the honest answer; folding them into the main deck is not.
                if (found == Section.Dropped)
                {
                    dropped++;
                    zone = Section.Dropped;
                    continue;
                }

                zone = found;
                continue;
            }

            if (!TryCardLine(line, out var entry, out var inSideboard))
            {
                unread.Add(line);
                continue;
            }

            (inSideboard ? side : zone switch
            {
                Section.Sideboard => side,
                Section.Commander => commanders,
                Section.Companion => companions,
                _ => main,
            }).Add(entry);
        }

        if (unread.Count > 0)
        {
            error = "These lines are not cards this bridge can read: " + string.Join(" | ", unread.Take(5));
            return false;
        }

        if (dropped > 0)
        {
            error = $"XMage has no maybeboard, and the deck names {dropped} such "
                + "section(s). Remove them, or move those cards into the sideboard.";
            return false;
        }

        foreach (var commander in headed)
        {
            TakeOne(main, commander);
            commanders.Add(commander);
        }

        // Arena writes a companion in its own section and in the sideboard; it is one card.
        foreach (var companion in companions)
            if (!side.Any(entry => SameName(entry, companion))) side.Add(companion);
        side.InsertRange(0, commanders);

        if (main.Count == 0)
        {
            error = "No cards could be read from that deck.";
            return false;
        }

        var total = main.Sum(entry => entry.Amount) + side.Sum(entry => entry.Amount);
        if (total > MaxCards)
        {
            error = $"That deck counts {total} cards, more than the {MaxCards} the bridge will send.";
            return false;
        }

        deck = new XmageDeck(fileNamed ?? typed ?? "Imported deck", main, side) { Commanders = commanders.Sum(entry => entry.Amount) };
        return true;
    }

    /// <summary>
    /// This deck with a printing XMage has for every card, or the names it has none for.
    /// </summary>
    /// <remarks>
    /// The server finds a card by set and number and by nothing else (<c>Deck.createCard</c>), so a list of names, which
    /// is what most players paste, seats nobody. XMage's own importers look the printing up in the card database of its
    /// client (<c>DckDeckImporter</c>, <c>TxtDeckImporter</c>); this does the same with the bridge's index. A printing
    /// that carries another name than the line is replaced as well, or a deck would hold a card nobody wrote. A name the
    /// index does not have keeps the set and number of its line: a newer server may know it, and answers itself.
    /// </remarks>
    public bool TryWithPrintings(XmageCardIndex index, out XmageDeck deck, out string? error)
    {
        var unknown = new List<string>();
        List<XmageDeckEntry> Zone(IReadOnlyList<XmageDeckEntry> entries) => entries.Select(entry =>
        {
            if (index.Printing(entry.Name, entry.SetCode, entry.CardNumber) is { } printing)
                return entry with { Name = printing.Name, SetCode = printing.SetCode, CardNumber = printing.CardNumber };
            if (entry.SetCode.Length == 0 || entry.CardNumber.Length == 0) unknown.Add(entry.Name);
            return entry;
        }).ToList();

        deck = this with { Main = Zone(Main), Sideboard = Zone(Sideboard) };
        error = null;
        if (unknown.Count == 0) return true;
        error = "XMage's card list has no card with this name: " + string.Join(" | ", unknown.Distinct(StringComparer.Ordinal).Take(5));
        return false;
    }

    private static bool SameName(XmageDeckEntry left, XmageDeckEntry right)
        => string.Equals(left.Name, right.Name, StringComparison.OrdinalIgnoreCase);

    /// <summary>Takes one copy of a card out of a list that holds it.</summary>
    private static void TakeOne(List<XmageDeckEntry> entries, XmageDeckEntry card)
    {
        var at = entries.FindIndex(entry => SameName(entry, card));
        if (at < 0) return;
        if (entries[at].Amount > 1) entries[at] = entries[at] with { Amount = entries[at].Amount - 1 };
        else entries.RemoveAt(at);
    }

    /// <summary>The zones a deck text can declare.</summary>
    private enum Section { Main, Sideboard, Commander, Companion, Dropped }

    /// <summary>This application's headers that name one card of the command zone each.</summary>
    private static readonly string[] CommandHeaders = { "COMMANDER:", "PARTNER:", "SIGNATURE:" };

    /// <summary>
    /// True for a section heading, with the zone it names.
    /// </summary>
    /// <remarks>
    /// The words are the ones <c>DeckDialects</c> matches, so a file the client can read is a file the
    /// bridge can read. A heading may carry a count in parentheses ("Sideboard (15)"), which is dropped.
    /// </remarks>
    private static bool IsSectionHeader(string line, out Section section)
    {
        section = Section.Main;
        var heading = HeadingCount.Replace(line, string.Empty).Trim(':', ' ', '[', ']').Trim();
        if (heading.Length == 0 || heading.Length > 40) return false;

        if (MainWords.Contains(heading)) { section = Section.Main; return true; }
        if (SideboardWords.Contains(heading)) { section = Section.Sideboard; return true; }
        if (CommanderWords.Contains(heading)) { section = Section.Commander; return true; }
        if (CompanionWords.Contains(heading)) { section = Section.Companion; return true; }
        if (DroppedWords.Contains(heading)) { section = Section.Dropped; return true; }
        return false;
    }

    private static readonly string[] MainWordsList = { "Deck", "Main", "Mainboard", "Maindeck", "Main Deck" };
    private static readonly string[] SideboardWordsList = { "Sideboard", "Side", "SB", "Reserve" };

    private static readonly HashSet<string> MainWords = new(MainWordsList, StringComparer.OrdinalIgnoreCase);
    private static readonly HashSet<string> SideboardWords = new(SideboardWordsList, StringComparer.OrdinalIgnoreCase);
    private static readonly HashSet<string> CommanderWords = new(
        new[] { "Commander", "Commanders", "Oathbreaker", "Oathbreakers", "Signature Spell", "Signature Spells" }, StringComparer.OrdinalIgnoreCase);
    private static readonly HashSet<string> CompanionWords = new(
        new[] { "Companion", "Companions" }, StringComparer.OrdinalIgnoreCase);
    private static readonly HashSet<string> DroppedWords = new(
        new[] { "Maybeboard", "Maybe", "Extra", "Extra Deck" }, StringComparer.OrdinalIgnoreCase);

    private static readonly Regex HeadingCount = new(@"\s*\(\d+\)$", RegexOptions.CultureInvariant);

    /// <summary>XMage's own line: an optional <c>SB:</c>, a count, then <c>[SET:Number]</c> and the name.</summary>
    private static readonly Regex XmageLine =
        new(@"^(?<side>SB:\s*)?(?<count>\d+)\s*\[(?<set>[^\]:]+):(?<number>[^\]:]+)\]\s*(?<name>.+)$",
            RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    /// <summary>A count, optionally written <c>4x</c>, then the rest of the line.</summary>
    private static readonly Regex CountLine =
        new(@"^(?<count>\d+)(?:\s*[xX](?=\s))?\s+(?<rest>.+)$", RegexOptions.CultureInvariant);

    /// <summary>A trailing <c>(SET) 123</c> printing marker, as Scryfall and MTGJSON write it.</summary>
    private static readonly Regex TrailingSet =
        new(@"^(?<name>.+?)\s*\((?<set>[^()]+)\)(?:\s+(?<number>\S+))?$", RegexOptions.CultureInvariant);

    /// <summary>A leading <c>[SET:123]</c> marker with no count, which some tools write for one copy.</summary>
    private static readonly Regex LeadingSet =
        new(@"^\[(?<set>[^\]#:]+)(?:[#:](?<number>[^\]]+))?\]\s*(?<name>.+)$", RegexOptions.CultureInvariant);

    private static readonly Regex TrailingBoard = new(@"^SB:\s*(.*)$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    /// <summary>Decorations that are not part of a name: <c>^label^</c>, <c>&lt;tag&gt;</c>, <c>*foil*</c>, <c>{tokens}</c>.</summary>
    private static readonly Regex[] Decorations =
    {
        new(@"\^[^^]*\^", RegexOptions.CultureInvariant),
        new(@"<[^<>]*>", RegexOptions.CultureInvariant),
        new(@"\*(?<mark>[A-Za-z][^*]*)\*", RegexOptions.CultureInvariant),
    };

    /// <summary>
    /// Reads one card line. True with the entry, and whether the <c>SB:</c> prefix put it in the sideboard.
    /// </summary>
    private static bool TryCardLine(string line, out XmageDeckEntry entry, out bool sideboard)
    {
        entry = null!;
        sideboard = false;

        var board = TrailingBoard.Match(line);
        if (board.Success)
        {
            sideboard = true;
            line = board.Groups[1].Value.Trim();
            if (line.Length == 0) return false;
        }

        string? set = null;
        string? number = null;
        var count = 1;
        var counted = false;
        string name;

        var xmage = XmageLine.Match(line);
        if (xmage.Success)
        {
            sideboard |= xmage.Groups["side"].Success;
            count = int.Parse(xmage.Groups["count"].Value, CultureInfo.InvariantCulture);
            counted = true;
            set = xmage.Groups["set"].Value.Trim();
            number = xmage.Groups["number"].Value.Trim();
            name = xmage.Groups["name"].Value;
        }
        else
        {
            var rest = line;
            var countedLine = CountLine.Match(line);
            if (countedLine.Success)
            {
                count = int.Parse(countedLine.Groups["count"].Value, CultureInfo.InvariantCulture);
                counted = true;
                rest = countedLine.Groups["rest"].Value.Trim();
            }

            var leading = LeadingSet.Match(rest);
            if (leading.Success)
            {
                set = leading.Groups["set"].Value.Trim();
                number = leading.Groups["number"].Value.Trim();
                rest = leading.Groups["name"].Value;
            }
            else
            {
                var trailing = TrailingSet.Match(rest);
                // Only a short upper-case group is a set code; a parenthesised part of a card's name
                // ("Bottle Gnomes (MPS)") keeps the name as it stands and loses the marker instead of
                // losing the card.
                if (trailing.Success && IsSetCode(trailing.Groups["set"].Value))
                {
                    set = trailing.Groups["set"].Value.Trim();
                    number = trailing.Groups["number"].Success ? trailing.Groups["number"].Value.Trim() : null;
                    rest = trailing.Groups["name"].Value;
                }
            }

            name = rest;
        }

        foreach (var decoration in Decorations) name = decoration.Replace(name, string.Empty);
        name = name.Trim();
        if (name.Length == 0) return false;

        // A line with no count at all is one copy - the convention DeckDialects calls "Counted: false".
        // A line whose count is zero or absurd is not a card, and reading it as one would be reading the
        // deck the file did not write.
        if (counted && count is < 1 or > 1000) return false;

        entry = new XmageDeckEntry(count, name, set ?? string.Empty, number ?? string.Empty);
        return true;
    }

    /// <summary>
    /// Whether a parenthesised group is a set code rather than part of a card's name. Set codes are written
    /// upper case by every tool that writes them (Scryfall, MTGJSON, the Arena export), which is what tells
    /// <c>Bottle Gnomes (MPS)</c> from a name that carries a parenthetical of its own - the same test
    /// <c>DeckDialects.SetCode</c> applies.
    /// </summary>
    private static bool IsSetCode(string value)
        => value.Length is >= 2 and <= 6
            && value.Any(char.IsLetter)
            && value.All(character => char.IsUpper(character) || char.IsDigit(character));

    /// <summary>
    /// This deck as <c>mage.cards.decks.DeckCardLists</c>, the object <c>roomJoinTable</c> and
    /// <c>deckSubmit</c> carry.
    /// </summary>
    /// <remarks>
    /// Built the way the reference builds it (<c>scratch/xmage-bridge/xmage-rust/src/jwrite.rs:985-1018</c>):
    /// an <c>ArrayList</c> of <c>DeckCardInfo</c> per zone, no layout object (<c>cardLayout</c> and
    /// <c>sideboardLayout</c> are null), and a run of copies split into entries of at most 99 - XMage's
    /// own per-entry cap, which is why the reference splits at 99 rather than sending one line of 250.
    /// The class and field names, and the serialization UIDs, are
    /// <c>tests/fixtures/xmage/xmage-java-classes.txt</c> as loaded by <c>XmageClasses</c>.
    /// </remarks>
    public JavaObject ToDeckCardLists()
        => JavaObject.WithDefaults(XmageClasses.DeckCardLists)
            .SetField("author", JavaValue.Text(string.Empty))
            .SetField("cardLayout", JavaValue.Null)
            .SetField("cards", DeckSection(Main))
            .SetField("name", JavaValue.Text(Name))
            .SetField("sideboard", DeckSection(Sideboard))
            .SetField("sideboardLayout", JavaValue.Null);

    /// <summary>One zone as an <c>ArrayList</c> of <c>DeckCardInfo</c>.</summary>
    private static JavaObject DeckSection(IReadOnlyList<XmageDeckEntry> entries)
    {
        var items = new List<JavaValue>();
        foreach (var entry in entries)
        {
            var remaining = entry.Amount;
            while (remaining > 0)
            {
                var amount = Math.Min(remaining, 99);
                items.Add(JavaObject.WithDefaults(XmageClasses.DeckCardInfo)
                    .SetField("amount", JavaValue.Int(amount))
                    .SetField("cardName", JavaValue.Text(entry.Name))
                    .SetField("cardNumber", JavaValue.Text(entry.CardNumber))
                    .SetField("setCode", JavaValue.Text(entry.SetCode)));
                remaining -= amount;
            }
        }

        return XmageCalls.ArrayList(items);
    }
}
