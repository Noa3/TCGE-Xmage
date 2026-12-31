// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

namespace TCGEngine.Server;

// ----------------------------------------------------------------- the sideboard step between the games of a match
//
// A match of more than one game stops between two games: every seat may change which of its cards are in the deck
// and which in the sideboard, within a time the server gives, and then the next game starts. A server that has this
// step pushes SideboardMessage to each seat that is asked; the seat answers with SubmitSideboardMessage, or with
// RematchMessage to keep the deck as it is. A server without the step never sends the push, and a client that does
// not show it says so in its hello (HelloMessage.SupportsSideboard), so the server keeps the pause short for it.

/// <summary>
/// The server waits for this seat's deck before the next game of its match: the cards it brought, which of them are
/// in the deck now, and how long it has.
/// </summary>
/// <remarks>
/// The same message, with <see cref="Submitted"/> set and the request id of the submission, is the answer to an
/// accepted <see cref="SubmitSideboardMessage"/>. A refusal is an <see cref="ErrorMessage"/> that names the problem;
/// the step stays open until the time runs out.
/// </remarks>
public sealed record SideboardMessage : ServerMessage
{
    /// <summary>The room of the match.</summary>
    public string LobbyId { get; init; } = string.Empty;

    /// <summary>The Limited event the match belongs to, or empty for a match of its own.</summary>
    public string EventId { get; init; } = string.Empty;

    /// <summary>The deck's name.</summary>
    public string DeckName { get; init; } = string.Empty;

    /// <summary>Every card of the deck and of the sideboard, each with an id of its own.</summary>
    public IReadOnlyList<LimitedCardView> Cards { get; init; } = Array.Empty<LimitedCardView>();

    /// <summary>The <see cref="LimitedCardView.CardId"/>s of <see cref="Cards"/> that are in the deck now; the rest is the sideboard.</summary>
    public IReadOnlyList<string> MainDeck { get; init; } = Array.Empty<string>();

    /// <summary>Basic lands the deck holds beyond <see cref="Cards"/>, by English name; empty for a deck that adds none.</summary>
    public IReadOnlyDictionary<string, int> BasicLands { get; init; } = new Dictionary<string, int>();

    /// <summary>Whether the seat may add basic lands of its own choice (a Limited deck); otherwise only cards move.</summary>
    public bool AddBasicLands { get; init; }

    /// <summary>The smallest deck the format accepts, or 0 when the server does not say; the server validates either way.</summary>
    public int MinimumDeckSize { get; init; }

    /// <summary>Seconds left when the message was sent; at zero the server keeps the deck as it is.</summary>
    public int SecondsLeft { get; init; }

    /// <summary>The server took this seat's deck; the next game starts once every seat is done.</summary>
    public bool Submitted { get; init; }
}

/// <summary>The seat's deck for the next game of its match: cards by id from <see cref="SideboardMessage.Cards"/>.</summary>
public sealed record SubmitSideboardMessage : ClientMessage
{
    /// <summary>The message as text, with every credential it carries redacted.</summary>
    public override string ToString() => Redact.Render(this);

    public string LobbyId { get; init; } = string.Empty;

    /// <summary>The <see cref="LimitedCardView.CardId"/>s that go into the deck; every other card goes into the sideboard.</summary>
    public IReadOnlyList<string> MainDeck { get; init; } = Array.Empty<string>();

    /// <summary>Added basic lands by English name and count; only where <see cref="SideboardMessage.AddBasicLands"/> allows them.</summary>
    public IReadOnlyDictionary<string, int> BasicLands { get; init; } = new Dictionary<string, int>();
}

