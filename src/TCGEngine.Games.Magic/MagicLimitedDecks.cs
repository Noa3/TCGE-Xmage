// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>A deck a player submits from their Limited card pool: pool cards by id, plus added basic lands.</summary>
/// <param name="MainDeck">Pool card ids (<see cref="LimitedCard.CardId"/>) in the deck; the rest of the pool is the sideboard.</param>
/// <param name="BasicLands">Added basic lands by name (Plains, Island, Swamp, Mountain, Forest) and count.</param>
public sealed record LimitedDeckSubmission(IReadOnlyList<string> MainDeck, IReadOnlyDictionary<string, int> BasicLands)
{
    public int Count => MainDeck.Count + BasicLands.Values.Sum();

    /// <summary>Commander Draft: the pool card ids of <see cref="MainDeck"/> designated as the deck's commander (CR 903.13f).</summary>
    public IReadOnlyList<string> Commanders { get; init; } = Array.Empty<string>();
}

/// <summary>
/// The deck rules of Limited play and the deterministic choices a bot makes in a draft and at deck building.
/// </summary>
/// <remarks>
/// <para>
/// <b>The rules (CR 100.2b, 100.4b).</b> A limited deck is built "using only this product and basic land cards": every
/// card comes from the player's own pool - each pool card at most once, which is what "as many duplicates as are
/// included with the product" means card by card - and any number of the five basic lands may be added. The deck
/// holds at least 40 cards. What is left of the pool is the sideboard. In a team format (CR 100.4d) a pool card can
/// be in only one teammate's deck.
/// </para>
/// <para>
/// <b>The bots.</b> A simple, deterministic policy so a room can be filled: the same pack and the same earlier picks
/// always give the same pick, and the same pool always gives the same deck. It is a heuristic, not an evaluation of
/// card quality, and nothing in the rules depends on it.
/// </para>
/// </remarks>
public static class MagicLimitedDecks
{
    /// <summary>
    /// Why this submission is not a legal Limited deck for this pool, or null when it is.
    /// </summary>
    /// <param name="pool">The player's card pool (a team's pool in a team format).</param>
    /// <param name="usedByTeammates">Pool card ids already in a teammate's deck (CR 100.4d); empty for individual play.</param>
    public static string? DeckRefusal(IReadOnlyList<LimitedCard> pool, LimitedDeckSubmission deck, int minimumDeckSize,
        IReadOnlySet<string>? usedByTeammates = null)
    {
        ArgumentNullException.ThrowIfNull(pool);
        ArgumentNullException.ThrowIfNull(deck);

        var byId = pool.ToDictionary(card => card.CardId, StringComparer.Ordinal);
        var seen = new HashSet<string>(StringComparer.Ordinal);
        foreach (var id in deck.MainDeck)
        {
            // N3: a null id would throw inside Dictionary.TryGetValue (StringComparer.Ordinal rejects a null
            // key) before this method gets to answer with a refusal sentence - the same silent-crash shape
            // as the overflow below, just one line earlier.
            if (id is null)
                return "A card id in the deck list is missing.";
            if (!byId.TryGetValue(id, out var card))
                return $"The card {id} is not in your card pool.";
            if (!seen.Add(id))
                return $"{card.Name} ({id}) is listed twice, but your pool holds that card once.";
            if (usedByTeammates?.Contains(id) == true)
                return $"{card.Name} ({id}) is already in a teammate's deck.";
        }

        foreach (var (name, count) in deck.BasicLands)
        {
            if (!MagicBasicLands.All.Contains(name, StringComparer.Ordinal))
                return $"{name} is not a basic land that can be added to a Limited deck.";
            if (count < 0)
                return $"The number of {name} cannot be negative.";
            // N3: bound before anything sums these counts (deck.Count below, DealtCards' Enumerable.Repeat).
            // LINQ's int Sum() is checked and a huge count here threw OverflowException - "An unexpected
            // server error occurred" on the client instead of a refusal, with nothing mutated. No legal
            // Limited deck needs more of one basic land than the server's own maximum deck size.
            if (count > MagicLimitedFormats.MaximumDeckSize)
                return $"This server accepts at most {MagicLimitedFormats.MaximumDeckSize} of {name} in a Limited deck; this one has {count}.";
        }

        var size = deck.Count;
        if (size < minimumDeckSize)
            return $"A Limited deck needs at least {minimumDeckSize} cards; this one has {size}.";
        if (size > MagicLimitedFormats.MaximumDeckSize)
            return $"This server accepts at most {MagicLimitedFormats.MaximumDeckSize} cards in a Limited deck; this one has {size}.";
        return null;
    }

    /// <summary>The definition ids a validated deck is dealt as, in a stable order.</summary>
    public static IReadOnlyList<string> DealtCards(IReadOnlyList<LimitedCard> pool, LimitedDeckSubmission deck,
        IReadOnlyDictionary<string, string> basicLandDefinitions)
    {
        var byId = pool.ToDictionary(card => card.CardId, StringComparer.Ordinal);
        var cards = deck.MainDeck.Select(id => byId[id].DefinitionId).ToList();
        foreach (var name in MagicBasicLands.All)
            if (deck.BasicLands.TryGetValue(name, out var count) && count > 0)
                cards.AddRange(Enumerable.Repeat(basicLandDefinitions[name], count));
        return cards;
    }

    // ------------------------------------------------------------------ bots

    /// <summary>The cards a bot takes from a pack: the highest-scoring ones, ties broken by card id.</summary>
    public static IReadOnlyList<string> BotPicks(MagicCardPool cardPool, IReadOnlyList<LimitedCard> pack, IReadOnlyList<LimitedCard> picked, int count)
    {
        ArgumentNullException.ThrowIfNull(cardPool);
        var colours = FavouredColours(cardPool, picked);
        var committed = picked.Count >= 6;
        return pack
            .OrderByDescending(card => PickScore(cardPool, card, colours, committed))
            .ThenBy(card => card.CardId, StringComparer.Ordinal)
            .Take(count)
            .Select(card => card.CardId)
            .ToArray();
    }

    /// <summary>
    /// A 40-card deck (or <paramref name="minimumDeckSize"/>) from a pool: the two colours with the most to play,
    /// their best 23 cards, and basic lands for the rest in proportion to the coloured mana symbols.
    /// </summary>
    /// <param name="unavailable">Pool cards a teammate already uses; a bot never takes them.</param>
    public static LimitedDeckSubmission BotDeck(MagicCardPool cardPool, IReadOnlyList<LimitedCard> pool, int minimumDeckSize = MagicLimitedFormats.MinimumDeckSize,
        IReadOnlySet<string>? unavailable = null)
    {
        ArgumentNullException.ThrowIfNull(cardPool);
        const int spellTarget = 23;
        var usable = pool.Where(card => unavailable?.Contains(card.CardId) != true).ToArray();
        var spells = usable
            .Where(card => cardPool.Find(card.DefinitionId) is { } definition && !definition.HasType(MagicCardTypes.Land))
            .ToArray();

        var pairs = new List<(MagicColors First, MagicColors Second)>();
        for (var i = 0; i < ColourOrder.Length; i++)
            for (var j = i + 1; j < ColourOrder.Length; j++)
                pairs.Add((ColourOrder[i], ColourOrder[j]));

        var best = pairs
            .Select(pair => (Pair: pair, Cards: Playable(cardPool, spells, pair).ToArray()))
            .Select(option => (option.Pair, option.Cards, Score: option.Cards
                .OrderByDescending(card => BaseScore(cardPool, card)).Take(spellTarget).Sum(card => BaseScore(cardPool, card))))
            .OrderByDescending(option => option.Score)
            .First();

        var chosen = best.Cards
            .OrderByDescending(card => BaseScore(cardPool, card))
            .ThenBy(card => card.CardId, StringComparer.Ordinal)
            .Take(spellTarget)
            .ToList();

        var lands = Math.Max(minimumDeckSize - chosen.Count, 0);
        var first = SymbolCount(cardPool, chosen, best.Pair.First);
        var second = SymbolCount(cardPool, chosen, best.Pair.Second);
        var firstLands = first + second == 0 ? lands / 2 : (int)Math.Round(lands * (double)first / (first + second), MidpointRounding.AwayFromZero);
        var basics = new Dictionary<string, int>(StringComparer.Ordinal)
        {
            [BasicLandOf(best.Pair.First)] = firstLands,
            [BasicLandOf(best.Pair.Second)] = lands - firstLands,
        };
        return new LimitedDeckSubmission(chosen.Select(card => card.CardId).ToArray(), basics);
    }

    internal static readonly MagicColors[] ColourOrder =
        { MagicColors.White, MagicColors.Blue, MagicColors.Black, MagicColors.Red, MagicColors.Green };

    internal static string BasicLandOf(MagicColors colour) => colour switch
    {
        MagicColors.White => MagicBasicLands.Plains,
        MagicColors.Blue => MagicBasicLands.Island,
        MagicColors.Black => MagicBasicLands.Swamp,
        MagicColors.Red => MagicBasicLands.Mountain,
        _ => MagicBasicLands.Forest,
    };

    /// <summary>The colours of a card's mana cost, from the definition the pool deals.</summary>
    internal static IReadOnlyList<MagicColors> ColoursOf(MagicCardPool cardPool, LimitedCard card) =>
        cardPool.Find(card.DefinitionId) is { } definition
            ? definition.ManaColors.Select(ParseColour).Where(colour => colour != MagicColors.Colorless).Distinct().ToArray()
            : Array.Empty<MagicColors>();

    private static MagicColors ParseColour(string name) =>
        Enum.TryParse<MagicColors>(name, ignoreCase: true, out var colour) ? colour : MagicColors.Colorless;

    private static IEnumerable<LimitedCard> Playable(MagicCardPool cardPool, IEnumerable<LimitedCard> spells, (MagicColors First, MagicColors Second) pair) =>
        spells.Where(card => ColoursOf(cardPool, card).All(colour => colour == pair.First || colour == pair.Second));

    internal static int SymbolCount(MagicCardPool cardPool, IEnumerable<LimitedCard> cards, MagicColors colour) =>
        cards.Sum(card => cardPool.Find(card.DefinitionId)?.ManaColors.Count(name => ParseColour(name) == colour) ?? 0);

    internal static int BaseScore(MagicCardPool cardPool, LimitedCard card)
    {
        var definition = cardPool.Find(card.DefinitionId);
        if (definition is null || MagicBasicLands.Is(definition))
            return -100;
        var score = card.Rarity switch
        {
            BoosterRarity.Mythic => 40,
            BoosterRarity.Rare => 35,
            BoosterRarity.Uncommon => 20,
            BoosterRarity.Common => 10,
            _ => 0,
        };
        if (definition.HasType(MagicCardTypes.Creature))
            score += 5;
        return score;
    }

    private static IReadOnlyList<MagicColors> FavouredColours(MagicCardPool cardPool, IReadOnlyList<LimitedCard> picked) =>
        ColourOrder
            .Select(colour => (Colour: colour, Weight: picked.Where(card => ColoursOf(cardPool, card).Contains(colour)).Sum(card => BaseScore(cardPool, card))))
            .Where(entry => entry.Weight > 0)
            .OrderByDescending(entry => entry.Weight)
            .ThenBy(entry => Array.IndexOf(ColourOrder, entry.Colour))
            .Take(2)
            .Select(entry => entry.Colour)
            .ToArray();

    private static int PickScore(MagicCardPool cardPool, LimitedCard card, IReadOnlyList<MagicColors> favoured, bool committed)
    {
        var score = BaseScore(cardPool, card);
        if (score < 0)
            return score;
        var colours = ColoursOf(cardPool, card);
        if (colours.Count == 0)
            return score + 5;
        if (!committed || favoured.Count < 2)
            return score;
        return colours.All(favoured.Contains) ? score + 15 : score - 10;
    }
}
