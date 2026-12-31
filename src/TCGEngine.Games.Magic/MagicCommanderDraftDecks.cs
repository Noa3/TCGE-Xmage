// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

namespace TCGEngine.Games.Magic;

/// <summary>
/// The deck rules of Commander Draft (CR 903.13e-f) and the deterministic choices a bot makes in its draft and at
/// deck building.
/// </summary>
/// <remarks>
/// <para>
/// <b>The rules.</b> A Commander Draft deck is a limited deck (only the player's pool and basic land cards, CR
/// 100.2b) built by the Commander deck rules (CR 903.5) with three exceptions (CR 903.13f): at least 60 cards and no
/// maximum, any number of cards with the same name from the pool, and - with Commander Masters boosters - a
/// one-colour commander has partner for deck building. Everything about the commander - its kind, that it is in the
/// deck once, and that every card's colour identity is inside its own (CR 903.5c-d) - is checked by
/// <see cref="CommanderDeckLegality"/>, the same check the match admission runs, so the event refuses exactly what
/// the match would refuse.
/// </para>
/// <para>
/// <b>What this server does not play yet</b>, each refused with its own sentence: two commanders (partner, partner
/// with, choose a Background, CR 702.124; Commander Masters' partner of CR 903.13f(3)); a second card of the
/// commander's own name in the same deck (the match deals every card of the commander's definition into the command
/// zone); adding The Prismatic Piper or Faceless One (CR 903.13e) - neither is certified, so no request can name one.
/// </para>
/// </remarks>
public static class MagicCommanderDraftDecks
{
    /// <summary>Spells a bot deck aims for besides its commander; the rest are lands.</summary>
    private const int BotSpellTarget = 36;

    /// <summary>Why this Commander Draft deck is not legal for this pool, or null when it is.</summary>
    public static string? DeckRefusal(MagicCardPool cards, MagicLimitedFormat format, IReadOnlyList<LimitedCard> pool,
        LimitedDeckSubmission deck, IReadOnlyDictionary<string, string> basicLandDefinitions)
    {
        ArgumentNullException.ThrowIfNull(cards);
        ArgumentNullException.ThrowIfNull(format);
        ArgumentNullException.ThrowIfNull(pool);
        ArgumentNullException.ThrowIfNull(deck);

        if (MagicLimitedDecks.DeckRefusal(pool, deck, format.MatchFormat.DeckSize!.Minimum) is { } limited)
            return limited;

        var commanders = deck.Commanders ?? Array.Empty<string>();
        if (commanders.Count == 0)
            return "Choose one card of your deck as its commander.";
        if (commanders.Count > 1)
            return "This server plays one commander per deck; partner commanders and Backgrounds are not supported yet.";
        var commanderId = commanders[0];
        if (commanderId is null || !deck.MainDeck.Contains(commanderId, StringComparer.Ordinal))
            return "Your commander must be one of the cards in your deck.";

        var commander = pool.First(card => string.Equals(card.CardId, commanderId, StringComparison.Ordinal));
        var dealt = MagicLimitedDecks.DealtCards(pool, deck, basicLandDefinitions);
        var counts = dealt.GroupBy(id => id, StringComparer.Ordinal).ToDictionary(group => group.Key, group => group.Count(), StringComparer.Ordinal);
        // A second card of the commander's own definition would be dealt into the command zone too (CR 903.13f(2) allows
        // it; this server does not yet) - asked only of a card that can be a commander at all, so the kind is refused first.
        if (counts[commander.DefinitionId] > 1 && cards.Find(commander.DefinitionId) is { } definition
            && CommanderDeckLegality.IsCommanderKind(format.MatchFormat, definition))
            return $"{commander.Name} is your commander, and this server cannot deal a second card with its name in the same deck yet.";
        return CommanderDeckLegality.Check(cards, format.MatchFormat, counts, commander.DefinitionId)?.Message;
    }

    /// <summary>The definition id of a deck's commander, or null for a deck without one.</summary>
    public static string? CommanderDefinition(IReadOnlyList<LimitedCard> pool, LimitedDeckSubmission deck) =>
        deck.Commanders is { Count: 1 } commanders
            ? pool.FirstOrDefault(card => string.Equals(card.CardId, commanders[0], StringComparison.Ordinal))?.DefinitionId
            : null;

    // ------------------------------------------------------------------ bots

    /// <summary>
    /// Whether a pool card can lead a bot's deck: a legendary creature (CR 903.3, the kind this server plays) with a
    /// known colour identity that has at least one colour - a colourless commander could add no basic land (CR 903.5d).
    /// </summary>
    private static string? CommanderIdentity(MagicCardPool cards, LimitedCard card) =>
        cards.Find(card.DefinitionId) is { } definition && definition.HasType("Legendary") && definition.HasType(MagicCardTypes.Creature)
        && MagicColorIdentity.Of(definition.Name) is { Identity.Length: > 0 } entry
            ? entry.Identity
            : null;

    private static bool Fits(MagicCardPool cards, LimitedCard card, string identity) =>
        cards.Find(card.DefinitionId) is { } definition && MagicColorIdentity.Of(definition.Name) is { } entry && entry.FitsInside(identity);

    /// <summary>
    /// The cards a bot takes from a Commander Draft pack: until it has a legendary creature that can lead a deck, the
    /// best of those first; afterwards cards inside the colours of its first commander score higher.
    /// </summary>
    public static IReadOnlyList<string> BotPicks(MagicCardPool cards, IReadOnlyList<LimitedCard> pack, IReadOnlyList<LimitedCard> picked, int count)
    {
        ArgumentNullException.ThrowIfNull(cards);
        var leader = picked.Select(card => CommanderIdentity(cards, card)).FirstOrDefault(identity => identity is not null);
        int Score(LimitedCard card)
        {
            var score = MagicLimitedDecks.BaseScore(cards, card);
            if (score < 0)
                return score;
            if (leader is null)
                return CommanderIdentity(cards, card) is null ? score : score + 60;
            return Fits(cards, card, leader) ? score + 15 : score - 10;
        }

        return pack
            .OrderByDescending(Score)
            .ThenBy(card => card.CardId, StringComparer.Ordinal)
            .Take(count)
            .Select(card => card.CardId)
            .ToArray();
    }

    /// <summary>
    /// A legal deck from a pool, or null when the pool holds no legendary creature that can lead one: the commander
    /// with the most to play inside its colours, its best spells, the pool's lands that fit and basic lands for the rest.
    /// </summary>
    public static LimitedDeckSubmission? BotDeck(MagicCardPool cards, MagicLimitedFormat format, IReadOnlyList<LimitedCard> pool)
    {
        ArgumentNullException.ThrowIfNull(cards);
        ArgumentNullException.ThrowIfNull(format);
        var minimum = format.MatchFormat.DeckSize!.Minimum;

        var options = pool
            .Select(card => (Card: card, Identity: CommanderIdentity(cards, card)))
            .Where(option => option.Identity is not null)
            .Select(option =>
            {
                var playable = pool
                    .Where(card => card.CardId != option.Card.CardId && card.DefinitionId != option.Card.DefinitionId)
                    .Where(card => cards.Find(card.DefinitionId) is { } definition && !MagicBasicLands.Is(definition))
                    .Where(card => Fits(cards, card, option.Identity!))
                    .ToArray();
                var spells = playable.Where(card => !cards.Find(card.DefinitionId)!.HasType(MagicCardTypes.Land))
                    .OrderByDescending(card => MagicLimitedDecks.BaseScore(cards, card))
                    .ThenBy(card => card.CardId, StringComparer.Ordinal)
                    .Take(BotSpellTarget)
                    .ToArray();
                var lands = playable.Where(card => cards.Find(card.DefinitionId)!.HasType(MagicCardTypes.Land))
                    .OrderBy(card => card.CardId, StringComparer.Ordinal)
                    .ToArray();
                var score = MagicLimitedDecks.BaseScore(cards, option.Card) + spells.Sum(card => MagicLimitedDecks.BaseScore(cards, card));
                return (option.Card, Identity: option.Identity!, Spells: spells, Lands: lands, Score: score);
            })
            .OrderByDescending(option => option.Score)
            .ThenBy(option => option.Card.CardId, StringComparer.Ordinal)
            .ToArray();
        if (options.Length == 0)
            return null;

        var best = options[0];
        var main = new List<LimitedCard> { best.Card };
        main.AddRange(best.Spells);
        main.AddRange(best.Lands.Take(Math.Max(0, minimum - main.Count)));

        // Basic lands of the commander's colours only (CR 903.5d), in proportion to the coloured symbols.
        var colours = MagicLimitedDecks.ColourOrder
            .Where(colour => best.Identity.Contains(Letter(colour), StringComparison.Ordinal))
            .ToArray();
        var lands = Math.Max(minimum - main.Count, 0);
        var symbols = colours.Select(colour => Math.Max(1, MagicLimitedDecks.SymbolCount(cards, main, colour))).ToArray();
        var basics = new Dictionary<string, int>(StringComparer.Ordinal);
        var given = 0;
        for (var i = 0; i < colours.Length; i++)
        {
            var share = i == colours.Length - 1
                ? lands - given
                : (int)Math.Round(lands * (double)symbols[i] / symbols.Sum(), MidpointRounding.AwayFromZero);
            share = Math.Clamp(share, 0, lands - given);
            given += share;
            if (share > 0)
                basics[MagicLimitedDecks.BasicLandOf(colours[i])] = share;
        }

        return new LimitedDeckSubmission(main.Select(card => card.CardId).ToArray(), basics)
        {
            Commanders = new[] { best.Card.CardId },
        };
    }

    private static string Letter(MagicColors colour) => colour switch
    {
        MagicColors.White => "W",
        MagicColors.Blue => "U",
        MagicColors.Black => "B",
        MagicColors.Red => "R",
        _ => "G",
    };
}
