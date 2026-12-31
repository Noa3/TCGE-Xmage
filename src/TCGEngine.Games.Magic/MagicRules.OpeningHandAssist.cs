// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using System.Numerics;
using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>
/// The room option "opening-hand assist": with <c>MatchConfig.Options["opening-hand-assist"] == "true"</c> every
/// seat's first opening hand holds two to five lands - which cards is random - as far as its library allows.
/// </summary>
/// <remarks>
/// <para>
/// <b>Which hand.</b> A uniformly random hand among all hands of the starting size whose land count lies in the
/// range: the hypergeometric distribution conditioned on the range, which is what "shuffle until the hand holds two
/// to five lands" deals, without the loop. The land count k is drawn with weight C(L,k)·C(N,H-k) over the allowed
/// counts (L lands and N other cards in the library, H the hand size), then k lands and H-k other cards are chosen
/// uniformly at random from the library, become the hand in a random order of their own, and the rest of the library
/// is shuffled again, so its order carries no trace of the choice. "Two lands and five others" would deal two-land
/// hands only; a uniform k would deal a 24-land deck's five-land hands three times as often as that deck does.
/// </para>
/// <para>
/// <b>When the library cannot deliver the range.</b> The allowed counts are [2, 5] intersected with what the library
/// can deliver, [max(0, H-N), min(H, L)]. When that intersection is empty the hand takes the single feasible count
/// nearest to the range: every land there is when the library holds fewer than two (a deck in the limited format
/// holds none), as many other cards as exist when it holds fewer than two of those (k above five). No loop, no
/// exception, and the hand still has H cards whenever the library has H. A library smaller than the hand is left
/// alone, so the deal does what it always did there.
/// </para>
/// </remarks>
public static class MagicOpeningHandAssist
{
    /// <summary>The <c>MatchConfig.Options</c> key a room sets; the module only reads it.</summary>
    public const string OptionKey = "opening-hand-assist";

    /// <summary>The only value that switches the assist on. Absent, or any other value, is off.</summary>
    public const string OnValue = "true";

    /// <summary>The fewest lands an assisted first hand holds when the library allows it.</summary>
    public const int FewestLands = 2;

    /// <summary>The most lands an assisted first hand holds when the library allows it.</summary>
    public const int MostLands = 5;

    /// <summary>Whether the room asked for the assist: the exact, case-sensitive value "true".</summary>
    public static bool IsRequested(MatchConfig config)
    {
        ArgumentNullException.ThrowIfNull(config);
        return config.Options.TryGetValue(OptionKey, out var value) && string.Equals(value, OnValue, StringComparison.Ordinal);
    }

    /// <summary>
    /// The land counts an assisted hand may hold: [<see cref="FewestLands"/>, <see cref="MostLands"/>] intersected with
    /// what the library can deliver, or the single feasible count nearest to that range when the two do not meet.
    /// </summary>
    /// <param name="lands">Cards in the library that count as lands.</param>
    /// <param name="others">Every other card in the library.</param>
    /// <param name="handSize">Cards the hand will hold.</param>
    /// <remarks>
    /// A library smaller than the hand is drawn whole, so its answer is its own land count. Negative counts are a
    /// caller's bug, not a deck: the deal computes them from list sizes.
    /// </remarks>
    public static (int Fewest, int Most) LandCounts(int lands, int others, int handSize)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(lands);
        ArgumentOutOfRangeException.ThrowIfNegative(others);
        ArgumentOutOfRangeException.ThrowIfNegative(handSize);
        if (handSize > lands + others)
            return (lands, lands);

        var feasibleFewest = Math.Max(0, handSize - others);
        var feasibleMost = Math.Min(handSize, lands);
        var fewest = Math.Max(feasibleFewest, FewestLands);
        var most = Math.Min(feasibleMost, MostLands);
        if (fewest <= most)
            return (fewest, most);

        // Nothing feasible lies in the range. Below it: every land there is. Above it: as few as the other cards allow.
        var nearest = feasibleMost < FewestLands ? feasibleMost : feasibleFewest;
        return (nearest, nearest);
    }

    /// <summary>
    /// Draws the land count of an assisted hand: k in <see cref="LandCounts"/> with weight C(lands,k)·C(others,handSize-k),
    /// one <see cref="IRandomSource.NextDouble"/> when more than one count is allowed and none otherwise.
    /// </summary>
    /// <remarks>
    /// The weights are exact binomials, converted to <see cref="double"/> only for the draw; every operation is plain
    /// IEEE arithmetic, so a seed draws the same count on every platform. The 53 random bits of the draw resolve
    /// probabilities far below anything a hand of a deck can show.
    /// </remarks>
    public static int ChooseLandCount(int lands, int others, int handSize, IRandomSource random)
    {
        ArgumentNullException.ThrowIfNull(random);
        var (fewest, most) = LandCounts(lands, others, handSize);
        if (fewest == most)
            return fewest;

        var weights = new double[most - fewest + 1];
        var total = 0.0;
        for (var k = fewest; k <= most; k++)
        {
            weights[k - fewest] = (double)(Binomial(lands, k) * Binomial(others, handSize - k));
            total += weights[k - fewest];
        }

        var point = random.NextDouble() * total;
        var cumulative = 0.0;
        for (var k = fewest; k < most; k++)
        {
            cumulative += weights[k - fewest];
            if (point < cumulative)
                return k;
        }

        return most;
    }

    /// <summary>
    /// The order an assisted library takes, as indexes into <paramref name="isLand"/>: the first
    /// <paramref name="handSize"/> indexes are the hand, the rest the library below it.
    /// </summary>
    /// <param name="isLand">For each card of the library, top first, whether it counts as a land.</param>
    /// <param name="handSize">Cards the hand will hold.</param>
    /// <param name="random">The match's random source.</param>
    /// <remarks>
    /// Uniform whatever order the library is handed in: each kind is shuffled before its cards are taken. The identity
    /// when there is nothing to arrange (no hand, or a library smaller than the hand); then no random number is drawn.
    /// </remarks>
    public static int[] Arrange(IReadOnlyList<bool> isLand, int handSize, IRandomSource random)
    {
        ArgumentNullException.ThrowIfNull(isLand);
        ArgumentNullException.ThrowIfNull(random);
        if (handSize <= 0 || isLand.Count < handSize)
            return Enumerable.Range(0, isLand.Count).ToArray();

        var lands = new List<int>();
        var others = new List<int>();
        for (var index = 0; index < isLand.Count; index++)
            (isLand[index] ? lands : others).Add(index);

        var landCount = ChooseLandCount(lands.Count, others.Count, handSize, random);
        // A uniformly random choice of each kind: shuffle each kind, take its first cards. Then the hand gets a random
        // order of its own and the rest of the library is shuffled again, so neither order says which cards were taken.
        var landPile = lands.ToArray();
        var otherPile = others.ToArray();
        Shuffle(landPile, random);
        Shuffle(otherPile, random);
        var hand = landPile.Take(landCount).Concat(otherPile.Take(handSize - landCount)).ToArray();
        var rest = landPile.Skip(landCount).Concat(otherPile.Skip(handSize - landCount)).ToArray();
        Shuffle(hand, random);
        Shuffle(rest, random);
        return hand.Concat(rest).ToArray();
    }

    // The Fisher-Yates of Zone.Shuffle, so an assisted library is shuffled the way every library is.
    private static void Shuffle(int[] items, IRandomSource random)
    {
        for (var i = items.Length - 1; i > 0; i--)
        {
            var j = random.NextInt(i + 1);
            (items[i], items[j]) = (items[j], items[i]);
        }
    }

    private static BigInteger Binomial(int n, int k)
    {
        if (k < 0 || k > n)
            return BigInteger.Zero;
        k = Math.Min(k, n - k);
        var result = BigInteger.One;
        for (var i = 1; i <= k; i++)
            result = result * (n - k + i) / i;
        return result;
    }
}

public sealed partial class MagicRules
{
    /// <summary>Arranges a freshly shuffled library so the next <paramref name="handSize"/> draws are an assisted hand.</summary>
    /// <remarks>
    /// <para>
    /// <b>Only the first hand.</b> Called from <c>Setup</c>, between the ordinary shuffle and the draw of the first
    /// hand, for every seat - bots included, every format and seat count. Nothing else reads the option: every
    /// mulligan redraw (<c>MagicRules.Mulligans.cs</c>) is the room's rule unchanged - London, Vancouver, Paris, the
    /// free first mulligan at a table of three or more, or none - so the hand goes back, the library is shuffled and
    /// the new hand is drawn exactly as without the assist.
    /// </para>
    /// <para>
    /// <b>Off is the old deal.</b> Without the option this is never called and no random number is drawn, so the
    /// match consumes its random source exactly as before. With it, every number comes from the match's random source
    /// after the ordinary shuffle, so a replay - its config carries the option - deals the same hands again.
    /// </para>
    /// <para>
    /// <b>What counts as a land.</b> A card its owner can play as a land: its own type line holds Land (a land
    /// creature, a Pathway face), or it is a modal double-faced card whose land back face this module lets its owner
    /// play (<see cref="MagicCardPool.PlayableLandBackOf"/>, CR 712). A transforming card with a land back face
    /// (Search for Azcanta) does not count: it is cast, and becomes a land only by transforming on the battlefield.
    /// Only the library is counted, so a commander waiting in the command zone is not part of the arithmetic.
    /// </para>
    /// <para>
    /// <b>Nothing public.</b> The assist sends no message: a deck's land count is nobody else's business, and the
    /// hand itself is its only trace. The library's final order is recorded like any shuffle's.
    /// </para>
    /// </remarks>
    private void ArrangeAssistedOpeningHand(MatchState state, PlayerId player, int handSize, IEffectRuntime runtime)
    {
        var library = state.Zone(ZoneId.Of(ZoneKind.Library, player));
        if (handSize <= 0 || library.Count < handSize)
            return;

        var cards = library.Order.ToArray();
        var arranged = MagicOpeningHandAssist.Arrange(cards.Select(id => CountsAsLandForOpeningHand(state, id)).ToArray(),
            handSize, runtime.Rng);
        var order = arranged.Select(index => cards[index]).ToArray();
        library.Reorder(order);
        runtime.Emit(new ShuffleEvent(player, order[0].Value, order));
    }

    /// <summary>Whether a library card counts as a land for the assist: one its owner can play as a land.</summary>
    private bool CountsAsLandForOpeningHand(MatchState state, CardInstanceId id)
    {
        var definition = state.Cards.GetDefinition(id);
        return IsLand(definition) || _pool.PlayableLandBackOf(definition) is not null;
    }
}
