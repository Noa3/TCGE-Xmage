// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

public sealed partial class MagicRules
{
    private IEnumerable<(IReadOnlyList<CardInstanceId> Cards, IReadOnlyList<StackItemId> Stack, IReadOnlyList<PlayerId> Players)>
        EnumerateDividedDamageOffers(MatchState state, DividedDamageTargetSpec spec, CardInstanceId source, int budget,
            IReadOnlyList<string>? announcedColors = null)
    {
        // Filter before budgeting: an unusable protected recipient must not displace a legal offer.
        var chooser = state.PriorityPlayer;
        var cards = spec.GetLegalTargets(state, chooser)
            .Where(id => CanTargetByShroudAndHexproof(state, chooser, id, Teams)
                && (!source.IsValid || !HasColorProtectedSpellTarget(state, source, new[] { id }, announcedColors)))
            .Distinct().ToArray();
        var players = spec.GetLegalPlayerTargets(state, chooser).Distinct().ToArray();
        var recipients = (long)cards.Length + players.Length;
        var exhaustive = recipients * (recipients + 1) / 2 <= budget;
        var emitted = 0;

        // Always retain living-player singles and pairs, regardless of battlefield population.
        foreach (var player in players)
        {
            if (emitted++ >= budget) yield break;
            yield return (Array.Empty<CardInstanceId>(), Array.Empty<StackItemId>(), new[] { player });
        }
        for (var first = 0; first < players.Length; first++)
        for (var second = first + 1; second < players.Length; second++)
        {
            if (emitted++ >= budget) yield break;
            yield return (Array.Empty<CardInstanceId>(), Array.Empty<StackItemId>(), new[] { players[first], players[second] });
        }

        var singles = exhaustive ? cards.Length : Math.Max(0, budget / 2 - players.Length);
        foreach (var rank in DividedOfferRanks(cards.Length, singles))
        {
            if (emitted++ >= budget) yield break;
            yield return (new[] { cards[(int)rank] }, Array.Empty<StackItemId>(), Array.Empty<PlayerId>());
        }

        var mixed = (long)cards.Length * players.Length;
        var mixedBudget = exhaustive ? budget : budget / 4;
        foreach (var rank in DividedOfferRanks(mixed, mixedBudget))
        {
            if (emitted++ >= budget) yield break;
            yield return (new[] { cards[(int)(rank / players.Length)] }, Array.Empty<StackItemId>(),
                new[] { players[(int)(rank % players.Length)] });
        }

        // Sample across the entire pair domain, not a lexicographic prefix. Small domains remain
        // exhaustive; large domains intentionally remain bounded and do not promise every pair.
        var pairCount = (long)cards.Length * (cards.Length - 1) / 2;
        foreach (var rank in DividedOfferRanks(pairCount, budget - emitted))
        {
            var first = 0;
            var upper = cards.Length - 1;
            while (first + 1 < upper)
            {
                var middle = first + (upper - first) / 2;
                if (DividedPairPrefix(cards.Length, middle) <= rank) first = middle;
                else upper = middle;
            }
            var second = first + 1 + (int)(rank - DividedPairPrefix(cards.Length, first));
            emitted++;
            yield return (new[] { cards[first], cards[second] }, Array.Empty<StackItemId>(), Array.Empty<PlayerId>());
        }
    }

    private static long DividedPairPrefix(int count, int first) => (long)first * (2L * count - first - 1) / 2;

    private static IEnumerable<long> DividedOfferRanks(long count, int limit)
    {
        var take = (int)Math.Min(count, Math.Max(0, limit));
        if (take == 0) yield break;
        if (take == 1) { yield return 0; yield break; }
        // Quotient/remainder interpolation avoids multiplying a large untrusted domain by the budget.
        var quotient = (count - 1) / (take - 1);
        var remainder = (count - 1) % (take - 1);
        for (var index = 0; index < take; index++)
            yield return quotient * index + remainder * index / (take - 1);
    }
}
