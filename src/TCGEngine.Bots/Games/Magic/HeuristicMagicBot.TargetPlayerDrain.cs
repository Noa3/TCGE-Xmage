// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;
using TCGEngine.Games.Magic;

namespace TCGEngine.Bots;

public sealed partial class HeuristicMagicBot
{
    private bool IsPlainTargetPlayerDrain(CardDefinition definition)
    {
        // Match the registered program by physical identity, never a name or prose fragment.
        var planned = _planningPool.Find(definition.Id);
        if (planned is null || !_planningPool.HasSpell(planned.Id)) return false;
        var recipe = _planningPool.AsSpellAbility(planned);
        return recipe.Targets is [PlayerTargetSpec]
            && recipe.Effects is [LoseLifeTargetPlayerEffect { Amount: > 0 } loss,
                ChangeLifeEffect { Who: null, Value: StaticValue } gain]
            && loss.Amount == gain.Amount;
    }

    private bool ConsiderTargetPlayerDrainOffer(MatchState state, PlayerId self, GameAction action)
    {
        if (action is not PlayCardAction { Targets.Count: 0, StackTargets.Count: 0, PlayerTargets.Count: 1 } play
            || state.Cards.TryGet(play.Card) is not { } source
            || !IsPlainTargetPlayerDrain(state.Cards.GetDefinition(source.DefinitionId))) return true;
        // Self-targeting is legal, but the balanced loss/gain consumes mana and a card for no benefit.
        // Filter before scoring AND Casual randomness; do not restrict the engine's legal offers.
        return play.PlayerTargets[0] != self;
    }
}
