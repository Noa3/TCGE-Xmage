// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>Actual damage history belongs to the current zone object and lasts through cleanup priority.</summary>
internal static class MagicTurnDamage
{
    internal const string Kind = "magic:damage_received_this_turn";

    internal static void Record(CardInstance card)
    {
        if (!card.HasTurnBound(Kind))
            // Null expiry deliberately survives damage removal and repeated cleanup in the same turn.
            card.TurnBound.Add(new TurnBoundEffect(Kind, null, null));
    }

    internal static void BeginNextTurn(MatchState state)
    {
        foreach (var card in state.Cards.All()) card.TurnBound.RemoveAll(effect => effect.Kind == Kind);
    }
}
