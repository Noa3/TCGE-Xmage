// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;
using TCGEngine.Games.Magic;

namespace TCGEngine.Bots;

public sealed partial class HeuristicMagicBot
{
    private bool IsPlainCounter(CardDefinition definition)
    {
        var planned = _planningPool.Find(definition.Id) ?? _planningPool.Find(definition.Name);
        if (planned is null || !_planningPool.HasSpell(planned.Id)) return false;
        var recipe = _planningPool.AsSpellAbility(planned);
        // Only the exact registered controller-draw recipe joins this bounded counter policy.
        if (recipe.Effects is [CounterTargetSpellEffect { Slot: 0 }, DrawStackControllerEffect { Slot: 0 }, DrawCardsEffect { Count: 1, Who: null }])
            return recipe.Targets is [StackTargetSpec];
        if (recipe.Effects is [CounterTargetSpellEffect { Slot: 0 }, LoseLifeStackControllerEffect { Slot: 0, Amount: 2 or 3 }])
            return recipe.Targets is [StackTargetSpec];
        if (recipe.Effects is [CounterTargetSpellEffect { Slot: 0 }, ChangeLifeEffect { Value: StaticValue { Value: 3 or 5 }, Who: null }])
            return recipe.Targets is [StackTargetSpec];
        if (recipe.Effects is [CounterTargetSpellEffect { Slot: 0 }, LoseLifeStackControllerEffect { Slot: 0, Amount: 3 },
                ChangeLifeEffect { Value: StaticValue { Value: 3 }, Who: null }])
            return recipe.Targets is [StackTargetSpec];
        if (recipe.Effects is [UnlessPaymentEffect { Condition: { Payer: PaymentPayer.TargetController, Amount: StaticValue { Value: 4 } },
                Inner: CounterTargetSpellEffect { Slot: 0 } }, ChangeLifeEffect { Value: StaticValue { Value: 4 }, Who: null }])
            return recipe.Targets is [StackTargetSpec];
        if (recipe.Effects is [UnlessPaymentEffect { Condition: { Payer: PaymentPayer.TargetController, Amount: StaticValue { Value: 2 } },
                Inner: CounterTargetSpellEffect { Slot: 0 }, WhenPaid: CreateTokenEffect { Amount: StaticValue { Value: 1 } } }])
            return recipe.Targets is [StackTargetSpec];
        return (recipe.Effects.Count == 1 || (recipe.Effects.Count == 2 && recipe.Effects[1] is DrawCardsEffect { Count: 1 }))
            && recipe.Effects[0] is CounterTargetSpellEffect
            && recipe.Targets.Count == 1 && recipe.Targets[0] is StackTargetSpec;
    }

    private bool ConsiderCounterOffer(MatchState state, PlayerId self, GameAction action)
    {
        if (action is not PlayCardAction { Targets.Count: 0, StackTargets.Count: 1 } play
            || state.Cards.TryGet(play.Card) is not { } source || !IsPlainCounter(state.Cards.GetDefinition(source.DefinitionId))) return true;
        // This policy reads the public stack controller, not the target's printed identity or another hand.
        return IsOtherWaitingStackEntry(state, self, play.StackTargets[0]);
    }

    private static bool IsOtherWaitingStackEntry(MatchState state, PlayerId self, StackItemId id)
        => MagicPublicPlanning.IsOtherWaitingStackEntry(self, id,
            state.Stack.Where(entry => entry.Id == id).Take(2)
                .Select(entry => KeyValuePair.Create(entry.Id, entry.Controller)).ToArray());
}
