// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Server;
using TCGEngine.XMage;

namespace TCGEngine.XMage.Bridge;

// The sideboard step between two games of a match. XMage pushes SIDEBOARD with the seat's deck and the seconds it
// waits (TableController.sideboard, Match.SIDEBOARD_TIME = 180); the seat answers with deckSubmit. A client that shows
// the step (HelloMessage.SupportsSideboard) gets SideboardMessage and answers with SubmitSideboardMessage or with its
// rematch button, which keeps the deck as it is. Any other client keeps the old way: the deck goes in unchanged after
// a short pause (OnSideboarding).
public sealed partial class BridgeSession
{
    private bool _showsSideboard;
    private readonly Dictionary<Guid, XmageTableMessage> _sideboardPushes = new();
    private SideboardStep? _sideboard;

    /// <summary>One open step: the cards by the id the client sees, which of them are in the deck, and the clock.</summary>
    private sealed class SideboardStep
    {
        public required Guid TableId { get; init; }
        public required string EventId { get; init; }
        public required XmageTableMessage Push { get; init; }
        public required IReadOnlyList<(string Id, XmagePrinting Printing)> Cards { get; init; }
        public required IReadOnlyList<string> Main { get; init; }
        public required DateTime Until { get; init; }
        public bool Submitted { get; set; }
    }

    private void OnSideboardRequested(Guid tableId, XmageTableMessage message)
    {
        lock (_state) _sideboardPushes[tableId] = message;
    }

    /// <summary>Opens the step for a client that shows it; false leaves the seat to the pause of <see cref="OnSideboarding"/>.</summary>
    private bool OfferSideboard(Guid tableId)
    {
        XmageTableMessage? push;
        lock (_state) _sideboardPushes.Remove(tableId, out push);
        if (!_showsSideboard || push?.Deck is not { } deck || _joined != tableId || _game is { IsWatcher: true }) return false;
        var cards = deck.Main.Concat(deck.Sideboard).Select(card => (card.Id.ToString("N"), card)).ToList();
        var step = new SideboardStep
        {
            TableId = tableId,
            EventId = EventIdOfMatch(push.ParentTableId),
            Push = push,
            Cards = cards,
            Main = deck.Main.Select(card => card.Id.ToString("N")).ToList(),
            Until = DateTime.UtcNow + TimeSpan.FromSeconds(Math.Max(push.Time, 0)),
        };
        lock (_state) _sideboard = step;
        _betweenGames = tableId;
        _ = SendAsync(SideboardView(step, string.Empty));
        _ = Task.Run(async () =>
        {
            // Before XMage's own clock: its timeout completes a deck by its own rules, the player was told "as it is".
            try
            {
                var wait = step.Until - DateTime.UtcNow - TimeSpan.FromSeconds(3);
                if (wait > TimeSpan.Zero) await Task.Delay(wait, _closing.Token).ConfigureAwait(false);
                if (!step.Submitted && ReferenceEquals(_sideboard, step))
                {
                    var error = SubmitStep(step, step.Main, new Dictionary<string, int>());
                    if (error is not null) await Reject(string.Empty, error).ConfigureAwait(false);
                    else await SendAsync(SideboardView(step, string.Empty)).ConfigureAwait(false);
                }
            }
            catch (OperationCanceledException)
            {
            }
            catch (XmageException)
            {
                // XMage's own clock takes the deck.
            }
        });
        return true;
    }

    private SideboardMessage SideboardView(SideboardStep step, string requestId) => new()
    {
        RequestId = requestId,
        LobbyId = step.TableId.ToString("N"),
        EventId = step.EventId,
        DeckName = step.Push.Deck?.Name ?? string.Empty,
        Cards = step.Cards.Select(card => CardView(card.Id, card.Printing)).ToList(),
        MainDeck = step.Main,
        AddBasicLands = step.Push.Flag,
        SecondsLeft = Math.Max(0, (int)Math.Ceiling((step.Until - DateTime.UtcNow).TotalSeconds)),
        Submitted = step.Submitted,
    };

    /// <summary>A card of XMage's as the Limited screens show one: the name and rarity from <see cref="XmageCardIndex"/>.</summary>
    internal static LimitedCardView CardView(string id, XmagePrinting printing)
    {
        var known = XmageCardIndex.Shared.Find(printing.SetCode, printing.CardNumber);
        return new LimitedCardView
        {
            CardId = id,
            Name = known?.Name ?? $"{printing.SetCode} {printing.CardNumber}",
            Rarity = known?.Rarity ?? "special",
            SetCode = printing.SetCode,
            CollectorNumber = printing.CardNumber,
        };
    }

    private async Task SubmitSideboardAsync(SubmitSideboardMessage submit)
    {
        var step = _sideboard;
        if (step is { Submitted: true } && step.TableId.ToString("N") == submit.LobbyId)
        {
            await Reject(submit.RequestId, "Your deck for the next game is already in.").ConfigureAwait(false);
            return;
        }

        if (step is null || step.TableId.ToString("N") != submit.LobbyId || _betweenGames != step.TableId)
        {
            await Reject(submit.RequestId, "There is no sideboard step open at that table.").ConfigureAwait(false);
            return;
        }

        var error = SubmitStep(step, submit.MainDeck, submit.BasicLands);
        if (error is not null)
        {
            await Reject(submit.RequestId, error).ConfigureAwait(false);
            return;
        }

        await SendAsync(SideboardView(step, submit.RequestId)).ConfigureAwait(false);
    }

    /// <summary>Hands the step's deck to XMage; null when it took it, else the sentence why not.</summary>
    private string? SubmitStep(SideboardStep step, IReadOnlyList<string> main, IReadOnlyDictionary<string, int> basics)
    {
        var deck = DeckOf(step.Push.Deck?.Name ?? "Deck", step.Cards, main, basics, step.Push.Flag, out var error);
        if (deck is null) return error;
        if (!Gateway().SubmitDeck(step.TableId, deck, out var refusal)) return refusal;
        step.Submitted = true;
        _betweenGames = null;
        return null;
    }

    /// <summary>
    /// A deck from cards by id: the named ones in the deck, the others in the sideboard, and added basic lands where
    /// they are allowed. XMage loads a deck by set and number (<c>Deck.load</c>), so each card goes back as its printing.
    /// </summary>
    internal static XmageDeck? DeckOf(string name, IReadOnlyList<(string Id, XmagePrinting Printing)> cards,
        IReadOnlyList<string> main, IReadOnlyDictionary<string, int> basics, bool basicsAllowed, out string? error)
    {
        var known = cards.Select(card => card.Id).ToHashSet(StringComparer.Ordinal);
        var unknown = main.Where(id => !known.Contains(id)).ToList();
        if (unknown.Count > 0)
        {
            error = $"{unknown.Count} of the cards named for the deck are not among your cards.";
            return null;
        }

        if (main.Distinct(StringComparer.Ordinal).Count() != main.Count)
        {
            error = "A card was named twice for the deck.";
            return null;
        }

        var lands = new List<XmageDeckEntry>();
        foreach (var (land, amount) in basics)
        {
            if (amount <= 0) continue;
            if (!basicsAllowed)
            {
                error = "This match does not allow basic lands to be added; move cards between deck and sideboard instead.";
                return null;
            }

            if (amount > 60)
            {
                error = $"{amount} copies of {land} are more than a deck can use.";
                return null;
            }

            var sets = cards.Select(card => card.Printing.SetCode).Distinct(StringComparer.OrdinalIgnoreCase);
            if (!XmageCardIndex.BasicLandNames.Contains(land, StringComparer.Ordinal)
                || XmageCardIndex.Shared.BasicLand(land, sets) is not { } printing)
            {
                error = $"{land} is not a basic land.";
                return null;
            }

            lands.Add(new XmageDeckEntry(amount, land, printing.SetCode, printing.CardNumber));
        }

        var inDeck = main.ToHashSet(StringComparer.Ordinal);
        error = null;
        return new XmageDeck(name,
            Entries(cards.Where(card => inDeck.Contains(card.Id))).Concat(lands).ToList(),
            Entries(cards.Where(card => !inDeck.Contains(card.Id))).ToList());
    }

    private static IEnumerable<XmageDeckEntry> Entries(IEnumerable<(string Id, XmagePrinting Printing)> cards)
        => cards.GroupBy(card => (card.Printing.SetCode, card.Printing.CardNumber))
            .Select(group => new XmageDeckEntry(group.Count(),
                XmageCardIndex.Shared.Find(group.Key.SetCode, group.Key.CardNumber)?.Name ?? string.Empty,
                group.Key.SetCode, group.Key.CardNumber));

    /// <summary>
    /// The rematch button in an open step: the deck as it stands goes in. True when the step answered the request
    /// (submitted now or already in); false when there is no step and the old path applies.
    /// </summary>
    private async Task<bool> KeepSideboardAsync(Guid tableId, string requestId)
    {
        if (_sideboard is not { } step || step.TableId != tableId) return false;
        if (!step.Submitted && SubmitStep(step, step.Main, new Dictionary<string, int>()) is { } error)
        {
            await Reject(requestId, error).ConfigureAwait(false);
            return true;
        }

        await SendAsync(SideboardView(step, string.Empty)).ConfigureAwait(false);
        await SendAsync(new LobbyStateMessage { RequestId = requestId, Lobby = CurrentLobby() ?? LobbyView.Empty }).ConfigureAwait(false);
        return true;
    }
}
