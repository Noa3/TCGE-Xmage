// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;
using TCGEngine.Games.Magic;

namespace TCGEngine.Bots;

public sealed partial class HeuristicMagicBot
{
    private (int Count, int LifeLoss) TargetPlayerDrawPlan(CardDefinition definition)
    {
        // Inspect the actual registered recipe, not a name or a fragment of printed prose.
        var planned = _planningPool.Find(definition.Id);
        if (planned is null || !_planningPool.HasSpell(planned.Id)) return default;
        var recipe = _planningPool.AsSpellAbility(planned);
        if (recipe.Targets is not [PlayerTargetSpec]) return default;
        return recipe.Effects switch
        {
            [DrawTargetPlayerEffect draw] => (draw.Count, 0),
            [DrawTargetPlayerEffect { Count: 2 }, LoseLifeTargetPlayerEffect { Amount: 2 }] => (2, 2),
            _ => default,
        };
    }

    private bool ConsiderTargetPlayerDrawOffer(MatchState state, PlayerId self, GameAction action)
    {
        if (action is not PlayCardAction { Targets.Count: 0, StackTargets.Count: 0, PlayerTargets.Count: 1 } play
            || state.Cards.TryGet(play.Card) is not { } source) return true;
        var plan = TargetPlayerDrawPlan(state.Cards.GetDefinition(source.DefinitionId));
        if (plan.Count == 0) return true;
        // This is a conservative benefit preference, not a rules restriction on other recipients.
        return play.PlayerTargets[0] == self && CanTakeTargetPlayerDraw(state, self, plan.Count, plan.LifeLoss);
    }

    // Reuse exactly the public announcement producer used by PlayerView. Never inspect hidden
    // definitions, future library order, private continuations or the internal Countered flag.
    private static bool CanTakeTargetPlayerDraw(MatchState state, PlayerId self, int count, int lifeLoss)
        => MagicPublicPlanning.CanReserveDraw(self, state.Player(self).Life,
            state.Zone(ZoneId.Of(ZoneKind.Library, self)).Count, count, lifeLoss,
            state.Stack.Select(entry => MagicStackAnnouncements.PlayerDraw(state, entry)).ToArray());
}
