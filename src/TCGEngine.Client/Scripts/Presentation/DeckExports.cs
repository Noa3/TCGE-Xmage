// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Games.Magic;
using System.Globalization;
using System.Text;
using TCGEngine.Core;

namespace TCGEngine.Client.Presentation;

/// <summary>
/// Writes a deck of the workshop in the notation of another tool.
/// </summary>
/// <remarks>
/// <para>
/// <b>Beside the deck file, not instead of it.</b> The file the workshop saves and uploads is the engine's own
/// text (<see cref="DeckBuilder.ToDeckFile"/>). These are what a player copies into Arena, a deck site, XMage or
/// another game's simulator: the cards and, where the player picked one and the other tool has a word for it, the
/// printing.
/// </para>
/// <para>
/// <b>A set is written by its code only from the list of sets</b> (<see cref="MagicSetCodes"/>). A printing whose
/// set has no code there is written by the card's name alone, which every tool reads.
/// </para>
/// <para>
/// <b>A finish only where the tool has a mark for it.</b> Arena and XMage know no foil: their deck lists have no word
/// for it (XMage's deck entry is a name, a set, a number and a count), and a mark they do not know would cost the
/// line. So those two are written without one, and <see cref="CopiesWithAFinish"/> says how many copies that leaves
/// ordinary. The text for Moxfield and the deck sites that read its marks carries <c>*F*</c> and <c>*E*</c>
/// (<see cref="SiteText"/>).
/// </para>
/// </remarks>
public static class DeckExports
{
    private sealed record Line(CardDefinition Card, int Count, bool Picked, string Finish = CardFinish.None);

    /// <summary>
    /// The cards of the deck apart from the commander's one copy, most copies first, then by name; with
    /// <paramref name="byFinish"/> the copies of a printing in different finishes are a line each.
    /// </summary>
    private static List<Line> Lines(IDeckSource source, DeckBuilder deck, out CardDefinition? commander, bool byFinish = false)
    {
        var cards = deck.CardNames();
        commander = deck.Leader;
        var lines = new List<Line>();
        foreach (var id in deck.Cards)
        {
            if (!cards.TryGetValue(id, out var card)) continue;
            var isCommander = commander is not null && commander.Id.Equals(id, StringComparison.OrdinalIgnoreCase);
            var count = deck.CountOf(id) - (isCommander ? 1 : 0);
            if (count <= 0) continue;
            if (!byFinish)
            {
                lines.Add(new Line(card, count, Picked(source, card)));
                continue;
            }
            // The commander's copy has its own section, in the finish most of the printing's copies have.
            var commanderFinish = isCommander ? deck.FinishOf(id) : null;
            foreach (var (finish, copies) in deck.FinishCopies(id))
            {
                var left = copies - (finish == commanderFinish ? 1 : 0);
                if (left > 0) lines.Add(new Line(card, left, Picked(source, card), finish));
            }
        }
        return lines.OrderByDescending(line => line.Count).ThenBy(line => line.Card.Name, StringComparer.Ordinal)
            .ThenBy(line => line.Card.Id, StringComparer.Ordinal)
            .ThenBy(line => line.Finish == CardFinish.Etched ? 2 : line.Finish == CardFinish.Foil ? 1 : 0).ToList();
    }

    /// <summary>Whether the deck holds another printing than the one the card's name stands for.</summary>
    private static bool Picked(IDeckSource source, CardDefinition card) => source.Find(card.Name)?.Id != card.Id;

    private static string? Code(CardDefinition card) => MagicSetCodes.CodeFor(card.SetCode);

    private static string OneLine(string text) => new string(text.Where(letter => !char.IsControl(letter)).ToArray()).Trim();

    /// <summary>The copies of the deck, its commander's included, that are foil or etched.</summary>
    /// <remarks>What a text for Arena or an XMage file writes as ordinary copies, for the status to say.</remarks>
    public static int CopiesWithAFinish(DeckBuilder deck)
    {
        ArgumentNullException.ThrowIfNull(deck);
        return deck.Cards.Sum(id => deck.FinishCopies(id).Where(copy => copy.Finish != CardFinish.None).Sum(copy => copy.Count));
    }

    /// <summary><c>Llanowar Elves (DOM) 168</c> where the printing is written, and the card's name alone otherwise.</summary>
    private static string Printed(CardDefinition card, bool picked) =>
        picked && Code(card) is { } code && card.CollectorNumber.Length > 0 && !card.CollectorNumber.Any(char.IsWhiteSpace)
            ? $"{card.Name} ({code}) {card.CollectorNumber}" : card.Name;

    /// <summary>
    /// The text Arena reads, and with it most deck sites: sections <c>Commander</c> and <c>Deck</c>, lines
    /// <c>4 Llanowar Elves</c>, and <c>4 Llanowar Elves (DOM) 168</c> for a printing the player picked. No finish:
    /// Arena has none.
    /// </summary>
    public static string ArenaText(IDeckSource source, DeckBuilder deck)
    {
        ArgumentNullException.ThrowIfNull(source);
        ArgumentNullException.ThrowIfNull(deck);
        var lines = Lines(source, deck, out var commander);
        var text = new StringBuilder();
        if (commander is not null)
            text.Append("Commander\n1 ").Append(Printed(commander, Picked(source, commander))).Append("\n\n");
        text.Append("Deck\n");
        foreach (var line in lines)
            text.Append(line.Count.ToString(CultureInfo.InvariantCulture)).Append(' ').Append(Printed(line.Card, line.Picked)).Append('\n');
        return text.ToString();
    }

    /// <summary>
    /// The text Moxfield writes, read by the deck sites that follow it (Mana Pool, Forge and others): the text for
    /// Arena, with a foil copy's line ending in <c>*F*</c> and an etched one's in <c>*E*</c>.
    /// </summary>
    /// <remarks>
    /// Two foil copies beside two ordinary ones of a printing are two lines. A line with a mark names its printing by
    /// set and number wherever the list of sets has a code for it, picked or not: the finish is the printing's, and a
    /// site that takes its usual printing for a bare name could make another one foil. The workshop's own reader takes
    /// the text back as the same deck, finishes included.
    /// </remarks>
    public static string SiteText(IDeckSource source, DeckBuilder deck)
    {
        ArgumentNullException.ThrowIfNull(source);
        ArgumentNullException.ThrowIfNull(deck);
        var lines = Lines(source, deck, out var commander, byFinish: true);
        string Marked(CardDefinition card, bool picked, string finish) =>
            Printed(card, picked || finish != CardFinish.None) + DeckBuilder.FinishMark(finish);
        var text = new StringBuilder();
        if (commander is not null)
            text.Append("Commander\n1 ").Append(Marked(commander, Picked(source, commander), deck.FinishOf(commander.Id))).Append("\n\n");
        text.Append("Deck\n");
        foreach (var line in lines)
            text.Append(line.Count.ToString(CultureInfo.InvariantCulture)).Append(' ').Append(Marked(line.Card, line.Picked, line.Finish)).Append('\n');
        return text.ToString();
    }

    /// <summary>
    /// An XMage <c>.dck</c>: <c>4 [DOM:168] Llanowar Elves</c>, the commander as the <c>SB:</c> line. XMage reads
    /// no line without a set and number, so a card the catalogue lists without them is written with another of
    /// its printings, and counted in <paramref name="leftOut"/> when it has none. No finish: XMage has none.
    /// </summary>
    public static string XMage(IDeckSource source, DeckBuilder deck, out int leftOut)
    {
        ArgumentNullException.ThrowIfNull(source);
        ArgumentNullException.ThrowIfNull(deck);
        var lines = Lines(source, deck, out var commander);
        Dictionary<string, CardDefinition>? printable = null;
        static bool Writable(CardDefinition card) =>
            MagicSetCodes.XMageCodeFor(card.SetCode) is not null && card.CollectorNumber.Length > 0
            && card.CollectorNumber.IndexOfAny(new[] { ']', ':', ' ', '\t' }) < 0;
        CardDefinition? Printing(CardDefinition card)
        {
            if (Writable(card)) return card;
            if (printable is null)
            {
                printable = new Dictionary<string, CardDefinition>(StringComparer.OrdinalIgnoreCase);
                foreach (var other in source.All)
                    if (Writable(other)) printable.TryAdd(other.Name, other);
            }
            return printable.GetValueOrDefault(card.Name);
        }

        var missing = 0;
        var text = new StringBuilder();
        text.Append("NAME:").Append(OneLine(deck.Name)).Append('\n');
        void Write(string prefix, CardDefinition card, int count)
        {
            if (Printing(card) is not { } printing) { missing += count; return; }
            text.Append(prefix).Append(count.ToString(CultureInfo.InvariantCulture)).Append(" [")
                .Append(MagicSetCodes.XMageCodeFor(printing.SetCode)).Append(':').Append(printing.CollectorNumber).Append("] ")
                .Append(card.Name).Append('\n');
        }
        foreach (var line in lines) Write("", line.Card, line.Count);
        if (commander is not null) Write("SB: ", commander, 1);
        leftOut = missing;
        return text.ToString();
    }
}
