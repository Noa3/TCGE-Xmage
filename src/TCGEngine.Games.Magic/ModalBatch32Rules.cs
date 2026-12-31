// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

public sealed partial class MagicRules
{
    private ActionResult ValidateAnyNumberPlayerTargets(MatchState state, IReadOnlyList<CardInstanceId> targets,
        IReadOnlyList<StackItemId> stack, IReadOnlyList<PlayerId> players, PlayerId chooser)
    {
        if (targets.Count != 0 || stack.Count != 0)
            return ActionResult.Rejected("Any number of target players needs only player targets.");
        if (players.Distinct().Count() != players.Count)
            return ActionResult.Rejected("The same player cannot be chosen twice as a target.");
        foreach (var id in players)
        {
            if (!state.TryGetPlayer(id, out var player) || player.HasLost)
                return ActionResult.Rejected("The selected player is no longer in the game.");
            if (PlayerShroudStatics.HoldsFor(state, id)
                || GainPlayerHexproofUntilEndOfTurnEffect.Holds(state, id)
                || PlayerHexproofStatics.HoldsFor(state, id, chooser, Teams)
                || PlayerProtection.FromEverything(state, id))
                return ActionResult.Rejected("The selected player cannot be targeted.");
        }
        return ActionResult.AcceptedResult;
    }

    private IEnumerable<(IReadOnlyList<CardInstanceId> Cards, IReadOnlyList<StackItemId> Stack, IReadOnlyList<PlayerId> Players)>
        EnumerateAnyNumberPlayerTargetOffers(MatchState state, int budget)
    {
        var chooser = state.PriorityPlayer;
        var legal = state.Players
            .Where(player => player.Id.IsValid && !player.HasLost)
            .Select(player => player.Id)
            .Where(id => !PlayerProtection.FromEverything(state, id)
                && !GainPlayerHexproofUntilEndOfTurnEffect.Holds(state, id)
                && !PlayerHexproofStatics.HoldsFor(state, id, chooser, Teams)
                && !PlayerShroudStatics.HoldsFor(state, id))
            .OrderBy(id => id.Value)
            .ToArray();
        var emitted = 0;

        IEnumerable<PlayerId[]> Subsets(int index, List<PlayerId> chosen)
        {
            if (index == legal.Length)
            {
                yield return chosen.ToArray();
                yield break;
            }
            foreach (var without in Subsets(index + 1, chosen))
                yield return without;
            chosen.Add(legal[index]);
            foreach (var with in Subsets(index + 1, chosen))
                yield return with;
            chosen.RemoveAt(chosen.Count - 1);
        }

        foreach (var subset in Subsets(0, []))
        {
            if (emitted++ >= budget) yield break;
            yield return (Array.Empty<CardInstanceId>(), Array.Empty<StackItemId>(), subset);
        }
    }
}
