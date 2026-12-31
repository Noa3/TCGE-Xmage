// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

public sealed partial class MagicRules
{
    private void RemoveDepartedOffFieldCards(MatchState state)
    {
        if (!state.Players.Any(player => player.HasLost))
            return;
        var departed = state.Players.Where(player => player.HasLost).Select(player => player.Id).ToHashSet();

        // CR 800.4a removes owned objects from the game, not into another zone.
        // Battlefield/control and completed-stack cleanup require their own ordering.
        var removedGraveyardCard = false;
        foreach (var card in state.Cards.All().Where(card => departed.Contains(card.Owner)
            && card.Zone.Kind is ZoneKind.Hand or ZoneKind.Library or ZoneKind.Graveyard
                or ZoneKind.Exile or ZoneKind.CommandZone or ZoneKind.SchemeDeck).ToArray())
        {
            removedGraveyardCard |= card.Zone.Kind == ZoneKind.Graveyard;
            RemoveDepartedCardFromGame(state, card);
        }

        // Recompute options only after the departed owners' graveyards have been cleared.
        // The normal trigger placement pass either offers a new menu or skips an untargetable trigger.
        if (removedGraveyardCard)
            RefreshDepartedEntryTargets(state, static ability => TargetedEntryPrograms.For(ability) == TargetedEntryPrograms.GraveyardCardExile);

        // A departed owner has no remaining CR 903.9a option. Retire only this
        // module's return question, without answering it or closing other choices.
        foreach (var request in state.PendingDecisions.Where(request => departed.Contains(request.Player)
            && request.AbilityId?.StartsWith(CommanderReturnAbilityPrefix, StringComparison.Ordinal) == true).ToArray())
            state.RemovePendingDecision(request.Id);
    }
}
