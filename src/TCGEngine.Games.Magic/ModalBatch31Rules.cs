// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

public sealed partial class MagicRules
{
    private ActionResult ValidateCardsInSingleGraveyardTargets(MatchState state, CardsInSingleGraveyardTargetSpec spec,
        IReadOnlyList<CardInstanceId> cards, IReadOnlyList<StackItemId> stack, PlayerId chooser, IReadOnlyList<PlayerId> players)
    {
        if (!CardsInSingleGraveyardTargetSpec.HasShape(state, cards, stack, players, spec.Maximum))
            return ActionResult.Rejected(spec.Maximum == 3 ? "Choose up to three distinct cards from a single graveyard."
                : $"Choose up to {spec.Maximum} distinct cards from a single graveyard.");
        return cards.All(id => CardsInSingleGraveyardTargetSpec.IsLegalCard(state, id)
                && CanTargetByShroudAndHexproof(state, chooser, id, Teams))
            ? ActionResult.AcceptedResult
            : ActionResult.Rejected("A selected card is not in a graveyard or cannot be targeted.");
    }

    private IEnumerable<(IReadOnlyList<CardInstanceId> Cards, IReadOnlyList<StackItemId> Stack, IReadOnlyList<PlayerId> Players)>
        EnumerateCardsInSingleGraveyardTargetOffers(MatchState state, CardsInSingleGraveyardTargetSpec spec,
            CardInstanceId source, int budget, IReadOnlyList<string>? announcedColors)
    {
        var chooser = state.PriorityPlayer;
        var graveyards = state.Cards.All()
            .Where(card => card.Zone.Kind == ZoneKind.Graveyard && !card.IsToken)
            .GroupBy(card => card.Zone)
            .OrderBy(group => group.Key.Owner?.Value ?? 0)
            .ToArray();
        var emitted = 0;
        var emittedEmpty = false;
        foreach (var graveyard in graveyards)
        {
            var candidates = graveyard
                .Where(card => CanTargetByShroudAndHexproof(state, chooser, card.Id, Teams)
                    && (!source.IsValid || !HasColorProtectedSpellTarget(state, source, [card.Id], announcedColors)))
                .Select(card => card.Id).OrderBy(id => id.Value).ToArray();
            for (var size = Math.Min(spec.Maximum, candidates.Length); size >= 0; size--)
            {
                if (size == 0)
                {
                    if (emittedEmpty) continue;
                    emittedEmpty = true;
                    if (emitted++ >= budget) yield break;
                    yield return (Array.Empty<CardInstanceId>(), Array.Empty<StackItemId>(), Array.Empty<PlayerId>());
                    continue;
                }
                foreach (var chosen in DividedAmongCombinations(candidates.Length, size))
                {
                    if (emitted++ >= budget) yield break;
                    yield return (chosen.Select(index => candidates[index]).ToArray(),
                        Array.Empty<StackItemId>(), Array.Empty<PlayerId>());
                }
            }
        }
        if (!emittedEmpty && emitted < budget)
            yield return (Array.Empty<CardInstanceId>(), Array.Empty<StackItemId>(), Array.Empty<PlayerId>());
    }
}
