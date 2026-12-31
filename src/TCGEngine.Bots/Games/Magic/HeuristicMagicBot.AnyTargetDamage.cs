// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;
using TCGEngine.Games.Magic;

namespace TCGEngine.Bots;

public sealed partial class HeuristicMagicBot
{
    private bool ConsiderAnyTargetDamageOffer(PlayerId self, GameAction action, MatchState state)
    {
        if (action is not PlayCardAction { StackTargets.Count: 0 } play
            || state.Cards.TryGet(play.Card) is not { } source)
            return true;
        var ownPlayer = play.Targets.Count == 0 && play.PlayerTargets.Count == 1 && play.PlayerTargets[0] == self;
        // Controller and current zone are public facts; never inspect a target's hidden printed definition.
        var ownPermanent = play.Targets.Count == 1 && play.PlayerTargets.Count == 0
            && state.Cards.TryGet(play.Targets[0]) is { } target
            && target.Controller == self && target.Zone.Kind == ZoneKind.Battlefield;
        if (!ownPlayer && !ownPermanent) return true;
        var planned = _planningPool.Find(source.DefinitionId);
        if (planned is null || !_planningPool.HasSpell(planned.Id)) return true;
        var recipe = _planningPool.AsSpellAbility(planned);
        // Only registered positive-damage programs are classified; other self-target programs may be useful.
        return !IsPositiveDamageSpell(recipe);
    }
}
