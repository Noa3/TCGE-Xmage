// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>
/// Turns a parsed deck-list file into a deck the engine can hand to a player, and writes one back
/// out.
///
/// The hard part is that a decklist names cards the way they are printed ("Serra Avatar") while
/// the engine addresses them by id ("serra-avatar"). Resolution therefore tries several keys and
/// reports what it could not match, because a deck that quietly loses cards is indistinguishable
/// from a deck that works until someone opens it and finds 18 cards.
/// </summary>
public static partial class DeckListLoader
{
    /// <summary>What happened when a file was loaded into the pool.</summary>
    /// <param name="DeckId">
    /// The pool key the deck was registered under, or empty when nothing was.
    /// </param>
    /// <remarks>
    /// <para>
    /// Empty rather than the slug anyway, because the first version returned the slug whether or
    /// not a deck was registered. A deck whose cards all fail to resolve registers nothing, and a
    /// caller that then asked the pool for that id got a <c>KeyNotFoundException</c> from a loader
    /// that had just reported success.
    /// </para>
    /// <para>
    /// The failure is silent in the worst way: <c>Unresolved</c> is full, so a careful caller sees
    /// it, and a careless one gets an exception instead of an answer. The id is empty so that
    /// asking for it is a question with a checkable answer.
    /// </para>
    /// </remarks>
    public sealed record Result(
        string DeckId,
        string Name,
        string Format,
        string? Commander,
        int CardsRegistered,
        IReadOnlyList<string> Unresolved)
    {
        public bool Complete => Unresolved.Count == 0;

        /// <summary>Whether a deck was actually registered and can be played.</summary>
        public bool Registered => DeckId.Length > 0;

        /// <summary>The Signature Spell the file named (Oathbreaker), as written, or null.</summary>
        /// <summary>The header card under the neutral name the shared deck import uses: <see cref="Commander"/>.</summary>
        public string? Leader => Commander;

        public string? SignatureSpell { get; init; }

        /// <summary>The second commander the file named (CR 702.124), as written, or null.</summary>
        public string? Partner { get; init; }

        /// <summary>What the reading set aside and says so (a companion is not a commander).</summary>
        public IReadOnlyList<string> Notes { get; init; } = Array.Empty<string>();

        /// <summary>The lines whose foil or etched mark the copies do not get (<see cref="MagicFinishes.Split"/>).</summary>
        public IReadOnlyList<string> FinishesNotKept { get; init; } = Array.Empty<string>();

        /// <summary>The lines whose printing is not listed; another printing of the same card is dealt.</summary>
        public IReadOnlyList<string> PrintingsReplaced { get; init; } = Array.Empty<string>();
    }

    /// <summary>
    /// Registers every deck found in <paramref name="text"/> with the pool, under stable ids.
    ///
    /// The deck id is the slug of the deck's own NAME, so re-importing a renamed file does not
    /// silently create a second copy of the same list.
    /// </summary>
    public static Result Load(MagicCardPool pool, string text, string fallbackName = "Imported deck")
    {
        ArgumentNullException.ThrowIfNull(pool);

        // The format is detected rather than asked for, because a player should not have to know
        // which one their file is in. An xmage .dck and an Arena text file both hold deck lists and
        // both are what a real collection is full of, so reading one of them with the other parser
        // reports every card as unreadable and the file looks broken rather than unfamiliar.
        var parsed = DeckFormats.Read(text, fallbackName);
        // An XMage file's command zone: a companion set aside, a second commander paired when both may partner (MagicPartner).
        if (parsed.Commander is not null && parsed.SideboardEntries.Count > 0)
        {
            var nameIndex = BuildNameIndex(pool.GetAllDefinitions());
            parsed = MagicPartner.AssignXMageCommandZone(parsed, text,
                name => TryResolve(nameIndex, name, out var found) && found is not null ? pool.Find(found) : null);
        }

        if (parsed.Cards.Any(entry => entry.SplitName is not null)) parsed = DeckFormats.WithWholeCards(parsed, pool.Find);

        // Handed to the existing loader rather than resolved here, so the name index, the
        // last-writer-wins rule and the unresolved reporting stay in one place. Two formats in, one
        // resolution path out.
        return Load(pool, new DeckList.Parsed(
            parsed.Name,
            parsed.Format,
            parsed.Commander,
            parsed.Cards.Select(c => new DeckList.Entry(c.Name, c.Count, c.SetCode, c.CollectorNumber)).ToList(),
            parsed.Warnings) { SignatureSpell = parsed.SignatureSpell, Partner = parsed.Partner }) with { Notes = parsed.Notes };
    }

    /// <summary>Registers one parsed deck with the pool.</summary>
    public static Result Load(MagicCardPool pool, DeckList.Parsed parsed)
    {
        ArgumentNullException.ThrowIfNull(pool);
        ArgumentNullException.ThrowIfNull(parsed);

        // Parsing warnings mean the requested deck could not be retained. Refuse before any name
        // resolution/registration so a readable subset cannot overwrite a previously valid deck.
        // Return diagnostics to the caller; never write private deck text to process-global logs.
        if (parsed.Warnings.Count > 0)
            return new Result(string.Empty, parsed.Name, parsed.Format, parsed.Commander, 0, parsed.Warnings) { SignatureSpell = parsed.SignatureSpell };
        if (parsed.Cards.Any(entry => entry.Count < 1))
            return new Result(string.Empty, parsed.Name, parsed.Format, parsed.Commander, 0,
                new[] { "The deck has an invalid card quantity; no cards were registered." }) { SignatureSpell = parsed.SignatureSpell };

        var definitions = pool.GetAllDefinitions();
        var index = BuildNameIndex(definitions);
        DeckPrintingLookup? printings = null;
        var deckId = Slug(parsed.Name);
        var cardIds = new List<string>();
        var unresolved = new List<string>();
        var replaced = new List<string>();

        foreach (var entry in parsed.Cards)
        {
            var qualified = entry.SetCode is not null || entry.CollectorNumber is not null;
            var cardId = qualified ? (printings ??= new DeckPrintingLookup(definitions, MagicSetCodes.NamesFor)).Find(entry.Name, entry.SetCode, entry.CollectorNumber)?.Id : null;
            var standIn = false;
            // A half of a card printed as a/b rows ("Cut" 223a) asked for by the card's one number ("[AKH:223] Cut // Ribbons").
            if (cardId is null && qualified && entry.CollectorNumber is { Length: > 0 } number && char.IsDigit(number[^1]))
                cardId = (printings!.Find(entry.Name, entry.SetCode, number + "a") ?? printings.Find(entry.Name, entry.SetCode, number + "b"))?.Id;
            // The card in another printing, where the catalogue does not list the one named.
            if (cardId is null && qualified)
                cardId = printings!.FindOrStandIn(entry.Name, entry.SetCode, entry.CollectorNumber,
                    (name, sameSet) => MagicDeckSource.StandIn(pool, name, sameSet), out standIn)?.Id;
            if (qualified ? cardId is not null : TryResolve(index, entry.Name, out cardId))
            {
                if (standIn) replaced.Add($"{entry.Name} ({entry.SetCode}) {entry.CollectorNumber}".TrimEnd());
                // A line of "4 Forest" means four instances, not four references to one.
                for (var i = 0; i < entry.Count; i++)
                    cardIds.Add(cardId!);
                continue;
            }

            // "Response // Resurgence": a split card whose halves the catalogue holds as two cards of their own (two rows
            // at one collector number, or a/b), and no card of both names. The line means both halves, as the xmage reader
            // already reads it (DeckFormats: one entry per half); a card of two faces (a creature front) stays unresolved.
            if (SplitHalves(entry, qualified, definitions, index, ref printings) is { } halves)
            {
                for (var i = 0; i < entry.Count; i++) cardIds.AddRange(halves);
                continue;
            }

            unresolved.Add(
                qualified ? $"Unavailable or ambiguous printing: {entry.Name} ({entry.SetCode}) {entry.CollectorNumber}"
                    : entry.Count > 1 ? $"{entry.Count}x {entry.Name}" : entry.Name);
        }

        // Nur registrieren, wenn jede Zeile aufgeloest wurde. "Ein Teil liess sich" ist kein
        // Deck: eine vier-Karten-Liste stand in der Deckauswahl des Raums und wurde dann an der
        // Startlinie mit "need at least 7" abgelehnt - ein Import, der aussah wie ein Erfolg
        // und mitten in der Partie brach.
        //
        // Den aufloesbaren Teil zu registrieren wuerde eine Liste auf den Tisch legen, die
        // kuerzer ist als das, was der Spieler geschrieben hat, und niemand wuerde es sagen,
        // bis es zaehlt.
        string? commanderId=null;
        if (parsed.Commander is { } commanderName)
        {
            if (!TryResolve(index,commanderName,out commanderId))
                unresolved.Add($"Commander: {commanderName}");
            else if (!cardIds.Contains(commanderId!))
                cardIds.Add(commanderId!);
            if (commanderId is not null && (printings ??= new DeckPrintingLookup(definitions, MagicSetCodes.NamesFor)).ConflictsWithLeader(commanderId, cardIds))
                unresolved.Add("The commander header and main-deck printing disagree; use the commander's exact definition id in the header.");
        }
        // Oathbreaker's Signature Spell: resolved and counted like the commander - one copy, never two.
        string? signatureId = null;
        if (parsed.SignatureSpell is { } signatureName)
        {
            if (!TryResolve(index, signatureName, out signatureId))
                unresolved.Add($"Signature Spell: {signatureName}");
            else if (!cardIds.Contains(signatureId!))
                cardIds.Add(signatureId!);
            if (signatureId is not null && (printings ??= new DeckPrintingLookup(definitions, MagicSetCodes.NamesFor)).ConflictsWithLeader(signatureId, cardIds))
                unresolved.Add("The Signature Spell header and main-deck printing disagree; use the Signature Spell's exact definition id in the header.");
        }
        // The second commander (CR 702.124): resolved and counted like the commander - one copy, never two.
        string? partnerId = null;
        if (parsed.Partner is { } partnerName)
        {
            if (!TryResolve(index, partnerName, out partnerId))
                unresolved.Add($"Partner: {partnerName}");
            else if (!cardIds.Contains(partnerId!))
                cardIds.Add(partnerId!);
            if (partnerId is not null && commanderId is not null && pool.PartnerRegistrationIssue(cardIds, commanderId, partnerId) is { } partnerIssue)
                unresolved.Add(partnerIssue);
        }
        var registered=false;
        if (cardIds.Count > 0 && unresolved.Count == 0)
        {
            try
            {
                if (signatureId is null)
                    pool.RegisterDeck(deckId,cardIds,commanderId);
                else
                    pool.RegisterDeck(deckId,cardIds,commanderId,signatureId);
                if (partnerId is not null) pool.RegisterDeckPartner(deckId, partnerId);
                registered=true;
            }
            catch (ArgumentException error)
            {
                unresolved.Add(error.Message);
            }
        }

        return new Result(
            registered ? deckId : string.Empty,
            parsed.Name,
            parsed.Format,
            parsed.Commander,
            cardIds.Count,
            unresolved) { SignatureSpell = parsed.SignatureSpell, Partner = parsed.Partner, PrintingsReplaced = replaced };
    }

    /// <summary>
    /// Reads and registers a complete deck file. Parse warnings are returned as a failed result,
    /// never as permission to register the readable subset.
    /// </summary>
    public static Result LoadFile(MagicCardPool pool, string path, string? fallbackName = null)
    {
        ArgumentNullException.ThrowIfNull(pool);
        ArgumentException.ThrowIfNullOrWhiteSpace(path);

        if (!File.Exists(path))
            throw new FileNotFoundException($"Deck file not found: {path}", path);

        // A BOM is common in files written by Windows editors and would otherwise end up in the
        // first card name, making the first line unresolvable for no visible reason.
        var text = File.ReadAllText(path);
        if (text.Length > 0 && text[0] == '﻿')
            text = text[1..];

        // Der Dateiname ist der Name, und nicht ein Fallback fuer einen fehlenden. Sonst bekommen
        // 82 Decks aus 82 Dateien alle "Imported deck" und damit DECKEN-ID "importeddeck" - und
        // weil der Nameindex last-registration-wins hat, ueberschreibt das zuletzt geladene Deck
        // alle anderen still. Drei Decks aus dem Korpus teilten sich so eine Id und spielten
        // gegeneinander dasselbe Deck.
        return Load(pool, text, fallbackName ?? Path.GetFileNameWithoutExtension(path));
    }

    /// <summary>Writes a deck in deck-list text, using the printed card names from the pool.</summary>
    /// <param name="signatureSpell">An Oathbreaker deck's Signature Spell, written as its <c>SIGNATURE:</c> line; null writes none.</param>
    public static void SaveFile(string path, MagicCardPool pool, string deckId, string? format = null, string? commander = null,
        string? signatureSpell = null)
    {
        ArgumentNullException.ThrowIfNull(pool);
        ArgumentException.ThrowIfNullOrWhiteSpace(path);

        var cardIds = pool.GetDeckById(deckId);

        // Group identical cards so the file is a real decklist rather than 60 near-identical lines.
        var definitions = pool.GetAllDefinitions();
        var byId = definitions.ToDictionary(card => card.Id, StringComparer.Ordinal);
        var printings = new DeckPrintingLookup(definitions, MagicSetCodes.NamesFor);
        var nameIndex = BuildNameIndex(definitions);
        string ExportIdentity(string id)
        {
            if (!byId.TryGetValue(id, out var definition)) return id;
            if (definition.SetCode.Length > 0 && !definition.SetCode.Contains(')')
                && !definition.SetCode.Any(char.IsControl) && !definition.CollectorNumber.Any(char.IsWhiteSpace)
                && printings.Find(definition.Name, definition.SetCode, definition.CollectorNumber)?.Id == id)
                return $"{definition.Name} ({definition.SetCode})" + (definition.CollectorNumber.Length > 0 ? $" {definition.CollectorNumber}" : string.Empty);
            // Name-only text is safe only if this loader would resolve it to the same definition.
            return TryResolve(nameIndex, definition.Name, out var namedId) && namedId == id ? definition.Name : id;
        }

        var grouped = cardIds
            .GroupBy(id => id, StringComparer.Ordinal)
            .Select(g => (Name: ExportIdentity(g.Key), Count: g.Count()))
            .OrderByDescending(e => e.Count)
            .ThenBy(e => e.Name, StringComparer.Ordinal)
            .ToList();

        var directory = Path.GetDirectoryName(Path.GetFullPath(path));
        if (!string.IsNullOrEmpty(directory))
            Directory.CreateDirectory(directory);

        // The count has to travel with the name. Passing names alone would write "1 Forest" for a
        // four-of, which then round-trips into a four-card deck.
        File.WriteAllText(
            path,
            DeckList.WriteText(deckId, format ?? "Custom", grouped.Select(e => (e.Name, e.Count)), commander, signatureSpell));
    }

    /// <summary>
    /// Maps every way a player might name a card to its definition id.
    ///
    /// The lookup is case- and punctuation-insensitive, because a decklist typed by hand will not
    /// match a printed name byte for byte, and failing on "serra avatar" while "Serra Avatar"
    /// works would be a pointless trap.
    /// </summary>
    /// <remarks>
    /// Collisions are resolved towards the <em>last</em> definition registered for a name, because
    /// that is the one the caller loaded most recently and therefore meant: a card file loaded after
    /// the starters overrides them, and a catalogue loaded after a card file overrides that. The
    /// earlier behaviour - first one wins - meant a hand-written starter called "Llanowar Elves" hid
    /// the printed card of that name for the rest of the session, and a deck file naming it silently
    /// built a different deck.
    ///
    /// The id keys are not affected: a card id is unique by construction, so overriding one would
    /// only ever be a programming error, and those are left to the first writer.
    /// </remarks>
    private static Dictionary<string, string> BuildNameIndex(IEnumerable<CardDefinition> definitions)
    {
        var index = new Dictionary<string, string>(StringComparer.Ordinal);
        var ids = new HashSet<string>(StringComparer.Ordinal);

        foreach (var definition in definitions)
        {
            if (ids.Add(definition.Id))
            {
                index[definition.Id] = definition.Id;
                if (PrepareSpells.IsInset(definition))
                    continue;
                index[definition.Name] = definition.Id;
                index[Normalise(definition.Name)] = definition.Id;

            }
        }

        return index;
    }

    private static bool TryResolve(Dictionary<string, string> index, string name, out string? cardId)
    {
        // Exact id first, then the printed name, then a punctuation-free match. Ordered by how
        // specific the evidence is, so a real id is never overridden by a coincidental name.
        if (index.TryGetValue(name, out cardId))
            return true;

        if (index.TryGetValue(Normalise(name), out cardId))
            return true;

        cardId = null;
        return false;
    }

    private static string Normalise(string value) =>
        new string(value.Where(c => char.IsLetterOrDigit(c)).ToArray()).ToLowerInvariant();

    /// <summary>Turns a deck name into a stable id: "Mono Green v2" becomes "mono-green-v2".</summary>
    public static string Slug(string name)
    {
        ArgumentNullException.ThrowIfNull(name);

        var slug = Normalise(name).Replace(" ", "-");
        return slug.Length == 0 ? "imported-deck" : slug;
    }
}
