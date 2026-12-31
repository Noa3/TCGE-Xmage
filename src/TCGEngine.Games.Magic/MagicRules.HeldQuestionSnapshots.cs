// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>
/// The command zone questions a cast, an activation or a choice is held for (MagicRules.OathbreakerCostMoves.cs,
/// MagicRules.OathbreakerZoneMoves.cs), checked in a saved match before it is restored (second review, N3). They are bound
/// again when answered; here, both ways, before the match is touched: the question is asked of the moved card's owner, a held
/// cast or activation is one its actor could have submitted in the saved state - the actor holds priority, or pays a cost of
/// theirs while their payment question is open - and its question comes first; a held choice's question names a choice that
/// is open.
/// </summary>
public sealed partial class MagicRules
{
    private static bool TryValidateHeldQuestionSnapshot(MatchSnapshot.SnapshotState state, out string? error)
    {
        error = null;
        var pending = state.PendingDecisions;
        var open = pending.Select(saved => (saved.Player,
            Enum.TryParse<DecisionKind>(saved.Kind, out var kind) ? kind : (DecisionKind)(-1))).ToArray();
        bool LivePlayer(PlayerId player) => state.Players.Any(seat => seat.Id == player.Value && !seat.HasLost)
            && state.TurnOrder.Contains(player.Value);
        bool OwnedCard(long id, PlayerId owner) =>
            state.Cards.FirstOrDefault(card => card.Id == id) is { IsToken: false } card && card.Owner == owner;
        for (var index = 0; index < pending.Count; index++)
        {
            var saved = pending[index];
            if (saved.AbilityId is not { } key) continue;
            if (key.StartsWith(OathbreakerHeldActionPrefix, StringComparison.Ordinal))
            {
                if (index == 0 && TryReadOathbreakerHeldAction(key, out var held) && OwnedCard(held.Card.Value, saved.Player)
                    && LivePlayer(saved.Player) && LivePlayer(held.Action.Player)
                    && HeldActorMayAct(held.Action.Player, state.PriorityPlayer, open)
                    && (held.RandomDiscard is not { } pick || held.Action is ActivateAbilityAction
                        && state.Cards.FirstOrDefault(card => card.Id == pick.Value)?.Zone == ZoneId.Of(ZoneKind.Hand, held.Action.Player)))
                    continue;
            }
            else if (key.StartsWith(OathbreakerHeldMovePrefix, StringComparison.Ordinal))
            {
                if (TryReadOathbreakerHeldMove(key, out var move) && OwnedCard(move.Card.Value, saved.Player) && LivePlayer(saved.Player)
                    && pending.Any(choice => choice.Id == move.Choice.Value && choice.Id != saved.Id
                        && choice.AbilityId?.StartsWith(OathbreakerHeldMovePrefix, StringComparison.Ordinal) != true
                        && choice.AbilityId?.StartsWith(OathbreakerHeldActionPrefix, StringComparison.Ordinal) != true))
                    continue;
            }
            else continue;
            error = "The snapshot contains a command zone question that is not bound to its card and the choice that would move it.";
            return false;
        }
        return true;
    }
}
