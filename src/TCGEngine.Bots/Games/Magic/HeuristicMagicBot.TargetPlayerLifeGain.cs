// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;
using TCGEngine.Games.Magic;

namespace TCGEngine.Bots;

public sealed partial class HeuristicMagicBot
{
    private bool IsPlainTargetPlayerLifeGain(CardDefinition definition)
    {
        // Identify the registered single-effect program, not names or printed prose.
        if (!_planningPool.HasSpell(definition.Id)) return false;
        var recipe = _planningPool.AsSpellAbility(definition);
        return recipe.Targets is [PlayerTargetSpec]
            && recipe.Effects is [GainLifeTargetPlayerEffect gain]
            && (gain.Amount > 0 || gain.Value is ScaledValue { Factor: 2, Base: CountBattlefieldCreatures });
    }

    private bool ConsiderTargetPlayerLifeGainOffer(MatchState state, PlayerId self, GameAction action)
    {
        if (action is not PlayCardAction play
            || state.Cards.TryGet(play.Card) is not { } source
            || !IsPlainTargetPlayerLifeGain(state.Cards.GetDefinition(source.DefinitionId))) return true;
        // Legal human recipients stay unrestricted; this conservative bot spends plain healing on itself.
        return play.PlayerTargets.Count == 1 && play.PlayerTargets[0] == self;
    }
}
