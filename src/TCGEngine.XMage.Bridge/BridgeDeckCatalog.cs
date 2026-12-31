// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using System.Collections.Concurrent;

namespace TCGEngine.XMage.Bridge;

/// <summary>
/// The decks imported through this bridge, in the shape the client's picture dialog reads.
/// </summary>
/// <remarks>
/// <para>
/// <b>Why this exists.</b> A bridge deck lives only in the XMage server after the player uploads it; the
/// client knows a deck id and a name, not the cards. The picture dialog plans downloads from
/// <c>GET /decks/details</c>, so without this endpoint an imported XMage deck has no card list and the
/// dialog says there is nothing to download. The endpoint returns the printing identity the bridge
/// already has - name, set code and collector number - and never a card the deck did not name.
/// </para>
/// <para>
/// <b>No legality claim.</b> <c>LegalIn</c> is empty because legality on this server is XMage's, and
/// the bridge has no format rules to run. An empty map means "no format this bridge refuses", which is
/// the truth: the deck is offered and XMage answers at the join or start, in its own words.
/// </para>
/// <para>
/// <b>Process-wide, because the HTTP request carries no session.</b> The client's
/// <c>/decks/details</c> request is a plain HTTP GET without a session id. Deck ids are unique GUIDs, so
/// entries from different bridge sessions cannot collide; they are visible to each other's picture
/// dialog, which is the same trade-off the own server makes by publishing its deck list. A future
/// authenticated endpoint can narrow it without changing the deck shape.
/// </para>
/// </remarks>
public sealed class BridgeDeckCatalog
{
    private readonly ConcurrentDictionary<string, XmageDeck> _decks = new(StringComparer.Ordinal);

    /// <summary>Records a deck under the id the client was given.</summary>
    public void Add(string deckId, XmageDeck deck) => _decks[deckId] = deck;

    /// <summary>Every imported deck, oldest id order first so a list is stable between requests.</summary>
    public IReadOnlyList<BridgeDeckInfo> DeckInfos() => _decks
        .OrderBy(pair => pair.Key, StringComparer.Ordinal)
        .Select(pair => Infos(pair.Key, pair.Value))
        .ToList();

    private static BridgeDeckInfo Infos(string deckId, XmageDeck deck)
    {
        var cards = deck.Main.Concat(deck.Sideboard)
            .GroupBy(entry => (entry.Name, entry.SetCode, entry.CardNumber))
            .Select(group => new BridgeDeckCard(
                group.Key.Name,
                group.Key.SetCode,
                group.Key.CardNumber,
                group.Sum(entry => entry.Amount)))
            .ToArray();
        return new BridgeDeckInfo(
            deckId,
            deck.MainCards,
            cards.Length,
            new Dictionary<string, string?>(StringComparer.Ordinal),
            cards);
    }
}

/// <summary>
/// One deck row in the shape <c>/decks/details</c> publishes. Mirrors the own server's
/// <c>DeckInfoView</c> field for field so the client's existing reader needs no bridge case.
/// </summary>
public sealed record BridgeDeckInfo(
    string DeckId,
    int CardCount,
    int DistinctCards,
    IReadOnlyDictionary<string, string?> LegalIn,
    IReadOnlyList<BridgeDeckCard> Cards);

/// <summary>One distinct card of an imported XMage deck, with its printing.</summary>
public sealed record BridgeDeckCard(string Name, string SetCode, string CollectorNumber, int Count);
