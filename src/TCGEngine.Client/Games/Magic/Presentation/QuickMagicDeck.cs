// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Games.Magic;
using TCGEngine.Core;

namespace TCGEngine.Client.Presentation;

/// <summary>One deck a local Magic game can be started with.</summary>
/// <param name="Id">What the last choice is remembered by: <c>example:3</c>, <c>file:My deck.txt</c> or <see cref="RandomId"/>.</param>
/// <param name="Label">A catalogue key for a packaged deck, the deck's own name for one of the player's.</param>
/// <param name="Picture">The <c>Assets/UI/Menu</c> picture that shows what the deck plays.</param>
/// <param name="Text">The complete deck text, read when the game starts; <c>null</c> for the surprise.</param>
/// <param name="OneOpponentOnly">It holds a card the rules engine refuses where attacks may go to several players.</param>
public sealed record QuickMagicDeck(string Id, string Label, string Picture, Func<string>? Text, bool OneOpponentOnly = false)
{
    public const string RandomId = "random";

    /// <summary>Any of the other decks on offer, drawn when the game starts.</summary>
    public static QuickMagicDeck Surprise { get; } = new(RandomId, "quick_magic.random_deck", "deck-surprise", null);

    /// <summary>The packaged decks of one of the two quick formats, in the order the dialog shows them.</summary>
    public static IReadOnlyList<QuickMagicDeck> Packaged(bool commander) => BundledMagicExampleDecks.For(commander)
        .Select(example => new QuickMagicDeck("example:" + example.Id, example.Label, "deck-" + example.Picture,
            () => BundledMagicExampleDecks.Read(example.Id))).ToArray();

    /// <summary>
    /// One deck of the player's folder, or <c>null</c> when it cannot be played as it is: unreadable, cards the engine does
    /// not play, or an open point in the format's rules. Asked of the same policy and the same rules as the workshop.
    /// </summary>
    public static QuickMagicDeck? Own(DeckLibrary library, IDeckSource source, DeckLibrary.Entry entry)
    {
        ArgumentNullException.ThrowIfNull(library);
        ArgumentNullException.ThrowIfNull(source);
        ArgumentNullException.ThrowIfNull(entry);
        if (entry.TooLarge || entry.Problem is not null) return null;
        try
        {
            var text = library.Read(entry);
            var deck = DeckFileLoadPolicy.Read(source, text);
            if (deck.ValidateIssues().Count > 0) return null;
            var names = deck.CardNames();
            return new QuickMagicDeck("file:" + (entry.FileName ?? entry.Name), entry.Name, "deck-" + MainColour(deck, names), () => text,
                deck.Cards.Any(id => names.TryGetValue(id, out var card) && MagicTableCards.NeedsASingleOpponent(card)));
        }
        catch (Exception ex) when (ex is InvalidDataException or IOException or UnauthorizedAccessException
            or ArgumentException or OverflowException or InvalidOperationException)
        {
            return null;
        }
    }

    // The colour most of the deck's cards share, by their colour identities; a deck without one is an artifact deck.
    private static string MainColour(DeckBuilder deck, IReadOnlyDictionary<string, CardDefinition> names)
    {
        var weight = new int[5];
        foreach (var id in deck.Cards)
        {
            if (!names.TryGetValue(id, out var card) || card.HasType("Land")) continue;
            foreach (var letter in MagicColorIdentity.Of(card.Name)?.Identity ?? "")
                if ("WUBRG".IndexOf(letter) is >= 0 and var colour) weight[colour] += deck.CountOf(id);
        }
        var most = weight.Max();
        return most == 0 ? "artifact" : new[] { "white", "blue", "black", "red", "green" }[Array.IndexOf(weight, most)];
    }
}
