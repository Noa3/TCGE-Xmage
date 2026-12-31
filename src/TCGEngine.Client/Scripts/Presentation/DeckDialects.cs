// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using System.Buffers.Binary;
using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using System.Xml;
using System.Xml.Linq;
using TCGEngine.Core;

namespace TCGEngine.Client.Presentation;

/// <summary>
/// Reads the deck lists other tools write and says the same deck in the text this application reads.
/// </summary>
/// <remarks>
/// <para>
/// <b>A translator, not a second reader.</b> What a deck file is, and what may be in a deck, stays with
/// <see cref="DeckFileLoadPolicy"/> and the game's own deck source. This class only turns another tool's
/// notation into that text: XMage's <c>.dck</c>, Forge's <c>.dck</c>, Magic Online's <c>.dek</c>, Cockatrice's
/// <c>.cod</c>, the section and marker conventions of Arena, Moxfield, Archidekt, TappedOut and Deckstats, and
/// the <c>.ydk</c> and <c>ydke://</c> deck files of another game's simulators. The workshop asks it only after its own reader refused a text, so a
/// file that loads today loads the same way.
/// </para>
/// <para>
/// <b>What a deck here cannot hold is counted, not hidden.</b> The engine plays a main deck and one commander.
/// Sideboard, maybeboard and companion cards, a second commander's place, a printing the catalogue does not have
/// and a foil marking are each reported with their number (<see cref="Translation"/>), and a card name the
/// catalogue does not know stays in the text so that the load is refused with that name.
/// </para>
/// </remarks>
public static class DeckDialects
{
    /// <summary>The notation a text was read as.</summary>
    public enum Kind { Text, XMage, Forge, MagicOnline, Cockatrice, Ydk, Ydke }

    public const string Foil = "foil";
    public const string Etched = "etched";

    /// <summary>One card line as its tool wrote it.</summary>
    /// <param name="Whole">
    /// The line's text before a trailing <c>(…)</c> was taken for a set: a card whose own name ends in a
    /// parenthesis reads as this.
    /// </param>
    /// <param name="Counted">False for a line without a number, which some tools write for one copy.</param>
    public sealed record Card(string Name, int Count, string? Set = null, string? Number = null, string Finish = "",
        string? Whole = null, bool Counted = true);

    /// <summary>A list as its tool wrote it, before anything is looked up.</summary>
    /// <param name="Aside">Cards the list keeps outside the main deck: sideboard, maybeboard, companion.</param>
    /// <param name="Unread">Lines that are neither a card nor a known heading.</param>
    /// <param name="Format">
    /// What a <c>FORMAT:</c> line of this application's own deck text says, where the list carries one. No other
    /// tool writes that line; it is kept so that the reader of deck files decides about it, not this class.
    /// </param>
    public sealed record Deck(Kind Kind, string? Name, IReadOnlyList<Card> Commanders, IReadOnlyList<Card> Main,
        IReadOnlyList<Card> Aside, IReadOnlyList<string> Unread, string? Format = null)
    {
        /// <summary>
        /// The Signature Spell lines of an Oathbreaker list that marks them: this application's <c>SIGNATURE:</c> line and
        /// a "Signature Spell" heading (MTG Carpenter's import guide and phase-rs's exporter use it). XMage and Forge keep
        /// the spell beside the Oathbreaker instead (<see cref="Commanders"/>); the translation tells them apart by type.
        /// </summary>
        public IReadOnlyList<Card> SignatureSpells { get; init; } = Array.Empty<Card>();
    }

    /// <summary>The same deck in this application's text, and what of the original it does not hold.</summary>
    /// <param name="Aside">Copies left out because they are outside the main deck.</param>
    /// <param name="OtherPrintings">Lines whose printing the catalogue does not have; the name's own printing was taken.</param>
    /// <param name="SecondCommanders">Commanders beyond the first, which were put into the main deck.</param>
    public sealed record Translation(string Text, Kind Kind, int Aside, int OtherPrintings,
        IReadOnlyList<string> SecondCommanders, IReadOnlyList<string> Unread)
    {
        /// <summary>
        /// The names of lines that were read by the first of their two names ("Front // Back"). For a card of two
        /// faces that is the card; for a split card the catalogue holds only as its two halves it is one half.
        /// </summary>
        public IReadOnlyList<string> FirstOfTwo { get; init; } = Array.Empty<string>();
    }

    private enum Zone { Main, Commander, Aside, Signature }

    /// <summary>
    /// No card line of any tool is longer than this. A longer line is not looked at: the patterns below would
    /// take time in the square of its length, and a pasted text is not to be able to stall the workshop.
    /// </summary>
    private const int LongestLine = 300;

    private static bool TooLong(string line, List<string> unread)
    {
        if (line.Length <= LongestLine) return false;
        unread.Add(line[..40]);
        return true;
    }

    private static bool IsFormatHeader(string line, ref string? format)
    {
        if (!line.StartsWith("FORMAT:", StringComparison.OrdinalIgnoreCase)) return false;
        format ??= line[7..].Trim();
        return true;
    }

    private static readonly Regex XMageLine = new(@"^(?<side>SB:\s*)?(?<count>\d+)\s*\[(?<set>[^\]:]+):(?<number>[^\]:]+)\]\s*(?<name>.+)$",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
    private static readonly Regex ForgeSection = new(@"^\[(?<name>[A-Za-z ]+)\]$", RegexOptions.CultureInvariant);
    private static readonly Regex CountLine = new(@"^(?<count>\d+)(?:\s*[xX](?=\s))?\s+(?<rest>.+)$", RegexOptions.CultureInvariant);
    private static readonly Regex Labels = new(@"\^[^^]*\^", RegexOptions.CultureInvariant);
    private static readonly Regex Angles = new(@"<[^<>]*>", RegexOptions.CultureInvariant);
    private static readonly Regex Stars = new(@"\*(?<mark>[A-Za-z][^*]*)\*", RegexOptions.CultureInvariant);
    private static readonly Regex Braces = new(@"\{[^{}]*\}", RegexOptions.CultureInvariant);
    private static readonly Regex TrailingBracket = new(@"^(?<head>.*\S)\s*\[(?<inside>[^\[\]]*)\]$", RegexOptions.CultureInvariant);
    private static readonly Regex LeadingSet = new(@"^\[(?<set>[^\]#:]+)(?:[#:](?<number>[^\]]+))?\]\s*(?<name>.+)$", RegexOptions.CultureInvariant);
    private static readonly Regex TrailingSet = new(@"^(?<name>.+?)\s*\((?<set>[^()]+)\)(?:\s+(?<number>\S+))?$", RegexOptions.CultureInvariant);
    private static readonly Regex SetCode = new(@"^[A-Z0-9]{2,6}$", RegexOptions.CultureInvariant);
    private static readonly Regex HeadingCount = new(@"\s*\(\d+\)$", RegexOptions.CultureInvariant);

    private static readonly HashSet<string> MainWords = new(StringComparer.OrdinalIgnoreCase)
        { "Deck", "Main", "Mainboard", "Maindeck", "Main Deck" };
    private static readonly HashSet<string> CommanderWords = new(StringComparer.OrdinalIgnoreCase) { "Commander", "Commanders" };
    // Oathbreaker headings, as MTG Carpenter's import guide names them ("Oathbreaker", "Signature Spell") and phase-rs
    // writes them ("Signature Spell"). The Oathbreaker is the deck's commander here.
    private static readonly HashSet<string> OathbreakerWords = new(StringComparer.OrdinalIgnoreCase) { "Oathbreaker", "Oathbreakers" };
    private static readonly HashSet<string> SignatureWords = new(StringComparer.OrdinalIgnoreCase) { "Signature Spell", "Signature Spells" };
    private static readonly HashSet<string> AsideWords = new(StringComparer.OrdinalIgnoreCase)
        { "Sideboard", "Side", "Sideboard cards", "Maybeboard", "Considering", "Companion", "Tokens" };
    // Headings of card kinds some tools print between the lines; they move no card anywhere.
    private static readonly HashSet<string> KindWords = new(StringComparer.OrdinalIgnoreCase)
    {
        "Land", "Lands", "Creature", "Creatures", "Planeswalker", "Planeswalkers", "Instant", "Instants", "Sorcery",
        "Sorceries", "Artifact", "Artifacts", "Enchantment", "Enchantments", "Battle", "Battles", "Other spells", "Spells",
    };

    // ------------------------------------------------------------------ reading

    /// <summary>Reads a list in whichever notation it is in. Nothing is looked up.</summary>
    /// <param name="commanderFormat">
    /// Whether the deck is being read for a format with a commander. XMage's <c>.dck</c> keeps the commander of
    /// such a deck as its first <c>SB:</c> line and a sideboard in the same lines otherwise; the file does not say
    /// which, so the format that is open does.
    /// </param>
    /// <param name="signatureFormat">
    /// Whether the deck is being read for a format with a Signature Spell (Oathbreaker). XMage keeps the Oathbreaker and
    /// the Signature Spell as its <c>SB:</c> lines (Mage.Deck.Constructed/Oathbreaker.java: "1 + 1 or 2 + 2" sideboard
    /// cards), so both are read into the commander zone, where the translation tells them apart by type.
    /// </param>
    public static Deck Read(string text, bool commanderFormat = false, bool signatureFormat = false)
    {
        ArgumentNullException.ThrowIfNull(text);
        var start = text.TrimStart('\uFEFF', ' ', '\t', '\r', '\n');
        if (start.StartsWith('<')) return ReadXml(start);

        var lines = text.Split('\n').Select(line => line.Trim('\r', ' ', '\t', '\uFEFF')).ToArray();
        var kept = lines.Where(line => line.Length <= LongestLine).ToArray();
        if (kept.Any(line => ForgeSection.Match(line) is { Success: true } section && ForgeZone(section.Groups["name"].Value) is not null))
            return ReadForge(lines);
        if (kept.Any(line => XMageLine.IsMatch(line))) return ReadXMage(lines, commanderFormat, signatureFormat);
        return ReadText(lines);
    }

    private static Deck ReadXMage(string[] lines, bool commanderFormat, bool signatureFormat = false)
    {
        string? name = null, format = null;
        var commanders = new List<Card>(); var main = new List<Card>(); var aside = new List<Card>(); var unread = new List<string>();
        foreach (var line in lines)
        {
            if (line.Length == 0 || line[0] == '#' || TooLong(line, unread) || IsFormatHeader(line, ref format)) continue;
            if (line.StartsWith("NAME:", StringComparison.OrdinalIgnoreCase)) { name = line[5..].Trim(); continue; }
            if (line.StartsWith("AUTHOR:", StringComparison.OrdinalIgnoreCase) || line.StartsWith("AUTHORS:", StringComparison.OrdinalIgnoreCase)
                || line.StartsWith("LAYOUT", StringComparison.OrdinalIgnoreCase))
                continue;
            var match = XMageLine.Match(line);
            if (!match.Success || !int.TryParse(match.Groups["count"].Value, NumberStyles.None, CultureInfo.InvariantCulture, out var count) || count < 1)
            {
                unread.Add(line); continue;
            }
            var card = new Card(match.Groups["name"].Value.Trim(), count, match.Groups["set"].Value.Trim(), match.Groups["number"].Value.Trim());
            if (!match.Groups["side"].Success) main.Add(card);
            // The engine's own reader of these files takes the first SB: line of a commander deck for the commander; an
            // Oathbreaker deck's two SB: lines are its Oathbreaker and its Signature Spell.
            // Two commanders (CR 702.124) and a companion: up to three command-zone lines are kept; Translate pairs them.
            else if (commanderFormat && commanders.Count < (signatureFormat ? 2 : 3) && card.Count == 1) commanders.Add(card);
            else aside.Add(card);
        }
        return new Deck(Kind.XMage, name, commanders, main, aside, unread, format);
    }

    private static Zone? ForgeZone(string section) => section.Trim().ToLowerInvariant() switch
    {
        "main" => Zone.Main,
        "commander" => Zone.Commander,
        "sideboard" or "avatar" or "planes" or "schemes" or "conspiracy" or "dungeon" or "attractions" or "contraptions" or "stickers" => Zone.Aside,
        _ => null,
    };

    private static Deck ReadForge(string[] lines)
    {
        string? name = null, format = null;
        var commanders = new List<Card>(); var main = new List<Card>(); var aside = new List<Card>(); var unread = new List<string>();
        Zone? zone = null; var metadata = false;
        foreach (var line in lines)
        {
            if (line.Length == 0 || line[0] == '#' || TooLong(line, unread) || IsFormatHeader(line, ref format)) continue;
            if (ForgeSection.Match(line) is { Success: true } section)
            {
                metadata = section.Groups["name"].Value.Trim().Equals("metadata", StringComparison.OrdinalIgnoreCase);
                zone = metadata ? null : ForgeZone(section.Groups["name"].Value) ?? Zone.Aside;
                continue;
            }
            if (metadata)
            {
                if (line.StartsWith("Name=", StringComparison.OrdinalIgnoreCase)) name = line[5..].Trim();
                continue;
            }
            var match = CountLine.Match(line);
            if (zone is null || !match.Success
                || !int.TryParse(match.Groups["count"].Value, NumberStyles.None, CultureInfo.InvariantCulture, out var count) || count < 1)
            {
                unread.Add(line); continue;
            }
            // Name|SET, Name|SET|artIndex or Name|SET|[collector number]; a + at the end of the name is Forge's foil.
            var parts = match.Groups["rest"].Value.Split('|');
            var cardName = parts[0].Trim(); var finish = "";
            if (cardName.EndsWith('+')) { cardName = cardName[..^1].TrimEnd(); finish = Foil; }
            var set = parts.Length > 1 && parts[1].Trim().Length > 0 ? parts[1].Trim() : null;
            var number = parts.Length > 2 && parts[2].Trim() is { Length: > 2 } third && third[0] == '[' && third[^1] == ']' ? third[1..^1].Trim() : null;
            if (cardName.Length == 0) { unread.Add(line); continue; }
            (zone switch { Zone.Commander => commanders, Zone.Aside => aside, _ => main }).Add(new Card(cardName, count, set, number, finish));
        }
        return new Deck(Kind.Forge, name, commanders, main, aside, unread, format);
    }

    private static Deck ReadXml(string text)
    {
        // No DTD and no resolver: a deck file declares nothing, and one that tries is not read at all.
        using var reader = XmlReader.Create(new StringReader(text), new XmlReaderSettings { DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null });
        var root = XDocument.Load(reader).Root ?? throw new XmlException("The file has no root element.");
        var main = new List<Card>(); var aside = new List<Card>(); var unread = new List<string>();
        // A card without a count is one copy, as Cockatrice reads it. A count that is no positive number is not
        // guessed at: the card is reported as a line that was not read.
        bool Count(string? value, string cardName, out int count)
        {
            count = 1;
            if (value is null || (int.TryParse(value.Trim(), NumberStyles.None, CultureInfo.InvariantCulture, out count) && count > 0)) return true;
            // An empty quantity is quoted as "", or the line would read as a card name with nothing wrong about it.
            var said = value.Trim();
            unread.Add($"{(said.Length == 0 ? "\"\"" : said)} {cardName}");
            return false;
        }
        if (root.Name.LocalName.Equals("cockatrice_deck", StringComparison.OrdinalIgnoreCase))
        {
            var name = root.Elements().FirstOrDefault(element => element.Name.LocalName == "deckname")?.Value.Trim();
            foreach (var zone in root.Elements().Where(element => element.Name.LocalName == "zone"))
                foreach (var card in zone.Elements().Where(element => element.Name.LocalName == "card"))
                {
                    if (card.Attribute("name")?.Value.Trim() is not { Length: > 0 } cardName) continue;
                    if (!Count(card.Attribute("number")?.Value, cardName, out var copies)) continue;
                    var entry = new Card(cardName, copies);
                    (string.Equals(zone.Attribute("name")?.Value, "main", StringComparison.OrdinalIgnoreCase) ? main : aside).Add(entry);
                }
            return new Deck(Kind.Cockatrice, string.IsNullOrEmpty(name) ? null : name, Array.Empty<Card>(), main, aside, unread);
        }
        if (root.Name.LocalName.Equals("Deck", StringComparison.OrdinalIgnoreCase))
        {
            var name = root.Elements().FirstOrDefault(element => element.Name.LocalName == "DeckName")?.Value.Trim();
            foreach (var card in root.Descendants().Where(element => element.Name.LocalName == "Cards"))
            {
                if (card.Attribute("Name")?.Value.Trim() is not { Length: > 0 } cardName) continue;
                if (!Count(card.Attribute("Quantity")?.Value, cardName, out var copies)) continue;
                var entry = new Card(cardName, copies);
                (string.Equals(card.Attribute("Sideboard")?.Value, "true", StringComparison.OrdinalIgnoreCase) ? aside : main).Add(entry);
            }
            return new Deck(Kind.MagicOnline, string.IsNullOrEmpty(name) ? null : name, Array.Empty<Card>(), main, aside, unread);
        }
        throw new XmlException("Not a deck file this application knows.");
    }


    private static Deck ReadText(string[] lines)
    {
        string? name = null, format = null;
        var commanders = new List<Card>(); var main = new List<Card>(); var aside = new List<Card>(); var unread = new List<string>();
        var signatures = new List<Card>();
        var zone = Zone.Main; var about = false;
        foreach (var raw in lines)
        {
            var line = raw;
            if (line.Length == 0 || TooLong(line, unread)) continue;
            if (line.StartsWith("//", StringComparison.Ordinal))
            {
                // Deckstats writes its sections as comments; any other comment moves nothing.
                if (Heading(line[2..].Trim()) is { } section) zone = section;
                continue;
            }
            if (line[0] == '#') continue;
            if (line.StartsWith("NAME:", StringComparison.OrdinalIgnoreCase)) { name = line[5..].Trim(); continue; }
            if (IsFormatHeader(line, ref format)) continue;
            if (line.StartsWith("COMMANDER:", StringComparison.OrdinalIgnoreCase))
            {
                var value = line[10..].Trim();
                if (value.Length > 0 && !value.Equals("NONE", StringComparison.OrdinalIgnoreCase)) commanders.Add(new Card(value, 1));
                continue;
            }
            // This application's own Signature Spell line (Oathbreaker), handed on for the reader of deck files to decide.
            if (line.StartsWith("SIGNATURE:", StringComparison.OrdinalIgnoreCase))
            {
                var value = line[10..].Trim();
                if (value.Length > 0 && !value.Equals("NONE", StringComparison.OrdinalIgnoreCase)) signatures.Add(new Card(value, 1));
                continue;
            }
            var word = HeadingCount.Replace(line.TrimEnd(':').TrimEnd(), "");
            if (about && word.StartsWith("Name ", StringComparison.OrdinalIgnoreCase)) { name = word[5..].Trim(); about = false; continue; }
            about = word.Equals("About", StringComparison.OrdinalIgnoreCase);
            if (about || KindWords.Contains(word)) continue;
            if (Heading(word) is { } heading) { zone = heading; continue; }

            var sideLine = line.StartsWith("SB:", StringComparison.OrdinalIgnoreCase);
            if (sideLine) line = line[3..].TrimStart();
            var match = CountLine.Match(line);
            var count = 1;
            if (match.Success && (!int.TryParse(match.Groups["count"].Value, NumberStyles.None, CultureInfo.InvariantCulture, out count) || count < 1))
            {
                unread.Add(raw); continue;
            }
            if (Decorated(match.Success ? match.Groups["rest"].Value : line, count, match.Success, out var commander, out var apart) is not { } card)
            {
                unread.Add(raw); continue;
            }
            (apart || sideLine ? aside : commander ? commanders
                : zone switch { Zone.Commander => commanders, Zone.Aside => aside, Zone.Signature => signatures, _ => main }).Add(card);
        }
        return new Deck(Kind.Text, name, commanders, main, aside, unread, format) { SignatureSpells = signatures };
    }

    private static Zone? Heading(string word) =>
        MainWords.Contains(word) ? Zone.Main : CommanderWords.Contains(word) || OathbreakerWords.Contains(word) ? Zone.Commander
        : SignatureWords.Contains(word) ? Zone.Signature : AsideWords.Contains(word) ? Zone.Aside : null;

    /// <summary>A card with what the deck sites hang on its line: markers, categories, labels, comments.</summary>
    private static Card? Decorated(string text, int count, bool counted, out bool commander, out bool apart)
    {
        var isCommander = false; var isApart = false; var finish = "";
        var rest = Angles.Replace(Labels.Replace(text, " "), " ");
        // Deckstats: "1 [C19] Atla Palani, Nest Tender # !Commander".
        var comment = rest.IndexOf(" #", StringComparison.Ordinal);
        if (comment >= 0)
        {
            var said = rest[(comment + 2)..];
            if (said.Contains("!Commander", StringComparison.OrdinalIgnoreCase)) isCommander = true;
            if (said.Contains("!Foil", StringComparison.OrdinalIgnoreCase)) finish = Foil;
            rest = rest[..comment];
        }
        // Moxfield and TappedOut: *F* foil, *E* etched, *CMDR* the commander, *CMPN* the companion.
        rest = Stars.Replace(rest, mark =>
        {
            switch (mark.Groups["mark"].Value.ToUpperInvariant())
            {
                case "F": case "F:PRE": finish = Foil; break;
                case "E": finish = Etched; break;
                case "CMDR": isCommander = true; break;
                case "CMPN": isApart = true; break;
            }
            return " ";
        }).Trim();

        string? set = null, number = null;
        if (TrailingBracket.Match(rest) is { Success: true } bracket)
        {
            var inside = bracket.Groups["inside"].Value.Trim();
            rest = bracket.Groups["head"].Value.Trim();
            // "Name [DOM]" names a set; Archidekt's "[Commander{top},Ramp]" names what the card is filed under.
            if (SetCode.IsMatch(inside)) set = inside;
            else
                foreach (var category in inside.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
                {
                    var title = Braces.Replace(category, "").Trim();
                    if (CommanderWords.Contains(title)) isCommander = true;
                    else if (AsideWords.Contains(title) || category.Contains("{noDeck}", StringComparison.OrdinalIgnoreCase)) isApart = true;
                }
        }
        commander = isCommander; apart = isApart;

        string? whole = null;
        if (LeadingSet.Match(rest) is { Success: true } lead)
        {
            // Deckstats: "1 [DOM] Llanowar Elves". A number after "#" or ":" inside the bracket is read as well; no
            // tool was seen to write it there.
            set = lead.Groups["set"].Value.Trim();
            number = lead.Groups["number"].Success ? lead.Groups["number"].Value.Trim() : null;
            rest = lead.Groups["name"].Value.Trim();
        }
        else if (set is null && TrailingSet.Match(rest) is { Success: true } tail)
        {
            whole = rest;
            set = tail.Groups["set"].Value.Trim();
            number = tail.Groups["number"].Success ? tail.Groups["number"].Value : null;
            rest = tail.Groups["name"].Value.Trim();
            // TappedOut's "(ATQ:1074)" carries a Gatherer id after the colon, which is no collector number.
            if (set.IndexOf(':') is var colon and > 0) set = set[..colon].Trim();
        }
        return rest.Length == 0 ? null : new Card(rest, count, set, number, finish, whole, counted);
    }

    // ------------------------------------------------------------------ translating

    /// <summary>
    /// The deck of another tool's list in this application's text, or null when the text holds no card line of
    /// any notation known here.
    /// </summary>
    /// <param name="fallbackName">The name to give a deck whose list has none: a file's name.</param>
    public static Translation? Translate(IDeckSource source, string text, string? fallbackName = null)
    {
        ArgumentNullException.ThrowIfNull(source);
        ArgumentNullException.ThrowIfNull(text);
        // Oathbreaker (MagicOathbreaker): the Signature Spell beside the Oathbreaker.
        var signatureFormat = source is TCGEngine.Games.Magic.MagicDeckSource { SupportsSignatureSpell: true };
        Deck deck;
        try { deck = Read(text, source.Rules.HasLeaderRules, signatureFormat); }
        catch (Exception ex) when (ex is XmlException or FormatException or ArgumentException or InvalidOperationException) { return null; }

        var byNumber = deck.Kind is Kind.Ydk or Kind.Ydke;
        Dictionary<string, CardDefinition>? byId = null;
        DeckPrintingLookup? printings = null;
        var unread = deck.Unread.ToList();
        var firstOfTwo = new List<string>();
        var otherPrintings = 0;

        // The card a line means, the printing it asks for where the catalogue has it, and the line that says so here.
        string? Line(Card card, bool header)
        {
            if (byNumber)
            {
                var counted = header ? "" : card.Count.ToString(CultureInfo.InvariantCulture) + " ";
                return (byId ??= ById(source)).TryGetValue(card.Name, out var numbered) ? counted + numbered.Id : counted + card.Name;
            }
            // A foil or etched copy keeps its marking, as this application writes it; the reader decides whether the
            // printing exists in that finish.
            return Marked(Unmarked(card, header), header ? "" : card.Finish);
        }

        static string? Marked(string? line, string finish) => line is null ? null : finish switch
        {
            Foil => line + " *F*",
            Etched => line + " *E*",
            _ => line,
        };

        string? Unmarked(Card card, bool header)
        {
            var prefix = header ? "" : card.Count.ToString(CultureInfo.InvariantCulture) + " ";

            // The whole line first, for a card whose own name ends in a parenthesis - as it is written, and never
            // by a part of it: what follows the name there is the printing the line asks for.
            var named = card.Whole is not null ? Named(source, card.Whole, false, out _) : null;
            var asked = named is null && (card.Set is not null || card.Number is not null);
            var byFirstName = false;
            named ??= Named(source, card.Name, true, out byFirstName);
            if (named is null)
            {
                // No number in front and no card of that name: a heading of the tool's own, not a card.
                if (!card.Counted) { unread.Add(card.Whole ?? card.Name); return null; }
                return prefix + (card.Whole ?? card.Name);
            }
            if (byFirstName) firstOfTwo.Add(card.Name);
            // A printing this application's own text names by its id is that printing, not the one its name stands for.
            var askedById = card.Name.Equals(named.Id, StringComparison.OrdinalIgnoreCase) && source.Find(named.Name)?.Id != named.Id;
            if (!asked) return prefix + (askedById ? named.Id : named.Name);

            printings ??= new DeckPrintingLookup(source.All, source.SetNamesFor);
            var printing = printings.Find(named.Name, card.Set, card.Number)
                // The set alone, where the tool counts its cards another way ("168p", a Gatherer id).
                ?? (card.Set is not null && card.Number is not null ? printings.Find(named.Name, card.Set, null) : null);
            if (printing is null) { otherPrintings++; return prefix + named.Name; }
            if (printing.Id == named.Id) return prefix + named.Name;
            var number = printing.CollectorNumber.Length > 0 ? printing.CollectorNumber : null;
            var readable = !header && printing.SetCode.Length > 0 && printing.SetCode.IndexOfAny(new[] { '(', ')' }) < 0
                && !printing.SetCode.Any(char.IsControl) && !printing.CollectorNumber.Any(char.IsWhiteSpace)
                && printings.Find(printing.Name, printing.SetCode, number)?.Id == printing.Id;
            return prefix + (readable ? $"{printing.Name} ({printing.SetCode})" + (number is null ? "" : " " + number) : printing.Id);
        }

        var lines = new List<string>(); string? commander = null; var second = new List<string>();
        // XMage and Forge keep an Oathbreaker deck's Signature Spell beside its Oathbreaker (SB: lines, [Commander]): one
        // planeswalker and one instant or sorcery are told apart by type (MagicOathbreaker.PairByType). A list that marks
        // the spell itself (SIGNATURE:, a "Signature Spell" heading) is taken as it says.
        var commanders = deck.Commanders.ToList();
        var signatures = deck.SignatureSpells.ToList();
        if (signatureFormat && signatures.Count == 0 && commanders.Count == 2
            && TCGEngine.Games.Magic.MagicOathbreaker.PairByType(new[] { commanders[0].Name, commanders[1].Name },
                name => Named(source, name, true, out _)) is { } pair)
        {
            var spell = commanders.First(card => card.Name == pair.SignatureSpell);
            commanders.Remove(spell);
            signatures.Add(spell);
        }
        string? partner = null;
        // A companion is not a commander (it goes aside); a second legend is the partner when both may partner (MagicPartner).
        var companions = commanders.Where(card => Named(source, card.Name, true, out _) is { } found && TCGEngine.Games.Magic.MagicPartner.IsCompanion(found)).ToList();
        foreach (var companion in companions) commanders.Remove(companion);
        if (!signatureFormat && commanders.Count >= 2 && Named(source, commanders[0].Name, true, out _) is { } firstCard
            && Named(source, commanders[1].Name, true, out _) is { } secondCard
            && TCGEngine.Games.Magic.MagicPartner.PairIssue(firstCard, secondCard) is null)
        {
            partner = Line(commanders[1] with { Counted = true }, header: true);
            // Also a counted card line: a reader that does not know PARTNER: (the workshop's builder) keeps the card.
            if (partner is not null) lines.Add("1 " + partner);
            commanders.RemoveAt(1);
        }
        foreach (var card in commanders)
        {
            if (commander is null)
            {
                commander = Line(card with { Counted = true }, header: true);
                // The commander's own copy carries its finish in the card lines; the header names the card only.
                if (commander is not null && card.Finish.Length > 0 && !byNumber)
                    lines.Add(Marked("1 " + commander, card.Finish)!);
            }
            else if (Line(card with { Counted = true }, header: false) is { } extra) { lines.Add(extra); second.Add(card.Name); }
        }
        string? signature = null;
        foreach (var card in signatures)
        {
            // A second Signature Spell has no place either (one Oathbreaker, one spell); it goes to the main deck, counted.
            if (signature is null) signature = Line(card with { Counted = true }, header: true);
            else if (Line(card with { Counted = true }, header: false) is { } extra) { lines.Add(extra); second.Add(card.Name); }
        }
        foreach (var card in deck.Main)
            if (Line(card, header: false) is { } line) lines.Add(line);
        if (lines.Count == 0 && commander is null && signature is null) return null;
        // A .ydk's and a ydke:// address's side part is the Side Deck of a format that keeps one: its own section.
        var sideLines = new List<string>();
        if (deck.Kind is Kind.Ydk or Kind.Ydke && source.Rules.MaxSideSize is > 0)
            foreach (var card in deck.Aside)
                if (Line(card, header: false) is { } line) sideLines.Add(line);

        var builder = new StringBuilder();
        var name = OneLine(deck.Name) ?? OneLine(fallbackName);
        if (name is not null) builder.Append("NAME: ").Append(name).Append('\n');
        // A text of this application that says which format it is for: the reader that refused it decides about
        // that again. Left out, a deck for another format would load as a list with nothing said.
        if (deck.Format is not null) builder.Append("FORMAT: ").Append(deck.Format).Append('\n');
        if (commander is not null) builder.Append("COMMANDER: ").Append(commander).Append('\n');
        if (partner is not null) builder.Append("PARTNER: ").Append(partner).Append('\n');
        // Handed on in every format: the reader of deck files refuses it where the format has no Signature Spell.
        if (signature is not null) builder.Append("SIGNATURE: ").Append(signature).Append('\n');
        foreach (var line in lines) builder.Append(line).Append('\n');
        if (sideLines.Count > 0)
        {
            builder.Append(DeckList.SideHeader).Append('\n');
            foreach (var line in sideLines) builder.Append(line).Append('\n');
        }
        return new Translation(builder.ToString(), deck.Kind, sideLines.Count > 0 ? 0 : deck.Aside.Sum(card => card.Count), otherPrintings, second, unread)
        {
            FirstOfTwo = firstOfTwo,
        };
    }

    private static string? OneLine(string? text) =>
        string.IsNullOrWhiteSpace(text) ? null : new string(text.Where(letter => !char.IsControl(letter)).ToArray()).Trim() is { Length: > 0 } clean ? clean : null;

    private static Dictionary<string, CardDefinition> ById(IDeckSource source)
    {
        var cards = new Dictionary<string, CardDefinition>(StringComparer.Ordinal);
        foreach (var card in source.All) cards.TryAdd(card.Id, card);
        return cards;
    }

    /// <summary>The card a name of another tool means, asked of the game's own lookup under each way the tools spell it.</summary>
    /// <param name="firstOfTwo">Whether "Front // Back" may be looked up by its first name.</param>
    /// <param name="byFirstName">Whether the card was found that way, and not under the name as it was written.</param>
    private static CardDefinition? Named(IDeckSource source, string name, bool firstOfTwo, out bool byFirstName)
    {
        byFirstName = false;
        foreach (var spelling in new[] { name, Unaccented(name) }.Distinct(StringComparer.Ordinal))
            if (source.Find(spelling) is { } card) return card;
        if (!firstOfTwo) return null;
        // A card of two faces, which the tools write "Front // Back": the catalogue lists it under its front. It
        // lists the back face too, and the two halves of a split card it does not hold whole, as cards of their
        // own, and nothing in it tells a face from a half. So the first name is taken and the caller says so. A
        // split card ("Fire // Ice", Magic Online's "Fire/Ice") the game's lookup finds as it is written, and one
        // slash alone is part of a name, never a reason to look for the part before it.
        foreach (var spelling in new[] { name, Unaccented(name) }.Distinct(StringComparer.Ordinal))
        {
            var faces = spelling.IndexOf("//", StringComparison.Ordinal);
            if (faces <= 0 || spelling[(faces + 2)..].Trim().Length == 0) continue;
            if (spelling[..faces].Trim() is { Length: > 0 } front && source.Find(front) is { } card)
            {
                byFirstName = true;
                return card;
            }
        }
        return null;
    }

    // The accented Latin letters card names are printed with, each followed by what the catalogue writes instead.
    // A table and not Unicode normalisation: the application runs with invariant globalisation, where
    // string.Normalize leaves these letters as they are.
    private const string Accents =
        "ÀAÁAÂAÃAÄAÅAÇCÈEÉEÊEËEÌIÍIÎIÏIÑNÒOÓOÔOÕOÖOØOÙUÚUÛUÜUÝYàaáaâaãaäaåaçcèeéeêeëeìiíiîiïiñnòoóoôoõoöoøoùuúuûuüuýyÿyŠSšsŽZžzŁLłlĆCćcČCčcĚEěeŇNňnŘRřrŤTťtŮUůu";

    /// <summary>The catalogue spells names without accents and ligatures: "Lim-Dul's Vault", "Aether Vial".</summary>
    private static string Unaccented(string name)
    {
        var plain = new StringBuilder(name.Length);
        foreach (var letter in name)
        {
            if (letter < '\u00C0') { plain.Append(letter); continue; }
            // Combining marks, for a name that arrives decomposed.
            if (letter is >= '\u0300' and <= '\u036F') continue;
            var at = Accents.IndexOf(letter);
            plain.Append(letter switch
            {
                'Æ' => "Ae", 'æ' => "ae", 'Œ' => "Oe", 'œ' => "oe", 'ß' => "ss", '’' or '‘' => "'",
                _ => at >= 0 && at % 2 == 0 ? Accents[at + 1].ToString() : letter.ToString(),
            });
        }
        return plain.ToString();
    }
}
