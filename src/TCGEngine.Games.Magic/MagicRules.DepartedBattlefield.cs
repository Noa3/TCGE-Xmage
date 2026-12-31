// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

public sealed partial class MagicRules
{
    private void RemoveDepartedBattlefieldCards(MatchState state, IEffectRuntime runtime)
    {
        var departed = state.Players.Where(player => player.HasLost).Select(player => player.Id).ToHashSet();
        if (departed.Count == 0)
            return;

        // CR 800.4a: effects that gave the departed player control end first, so only then do remaining
        // foreign-owned permanents they still control get exiled below.
        foreach (var card in state.Battlefields.Where(card => card.TurnBound.Count != 0).ToArray())
            ControlUntilEndOfTurn.End(state, runtime, card, (_, thief) => departed.Contains(thief));

        // CR 800.4a: owned permanents leave the game, not via destruction or a zone move.
        var owned = state.Cards.All().Where(card => card.Zone.Kind == ZoneKind.Battlefield
            && departed.Contains(card.Owner)).ToArray();
        // Observe the departing sources before any of the owned attachments leave play.
        foreach (var card in owned)
        {
            RecordDepartingCounterSource(state, card.Id);
            RememberDepartingInstillHost(state, card.Id);
            ObserveBlessingDeparture(state, card.Id);
        }
        foreach (var card in owned)
        {
            FreezeTriggerEventController(state, card.Id);
            CollectAnimateDeadDeparture(state, card.Id, runtime);
            RemoveDepartedCardFromGame(state, card);
        }

        // CR 800.4a: foreign-owned permanents still controlled by a departed player are exiled.
        // These are zone changes, unlike the owned objects removed above.
        foreach (var card in state.Cards.All().Where(card => card.Zone.Kind == ZoneKind.Battlefield
            && departed.Contains(card.Controller)).ToArray())
        {
            // CR 406.3 / 708.9: this exile is face up, including the zone-change disclosure.
            RecordDepartingCounterSource(state, card.Id);
            card.IsFaceDown = false;
            runtime.MoveCard(card.Id, ZoneId.Of(ZoneKind.Exile, card.Owner));
        }

        ReconcileCombatAssignments(state, runtime);
    }
}
