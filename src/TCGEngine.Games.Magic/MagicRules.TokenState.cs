// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

public sealed partial class MagicRules
{
    private static void ApplyOffBattlefieldTokenStateBasedActions(MatchState state, ICollection<string> applied)
    {
        // CR 111.7 / 704.5d: the real zone change happens first; ceasing is not another move or destruction.
        foreach (var token in state.Cards.All().Where(card => card.IsToken && card.Zone.Kind != ZoneKind.Battlefield
            // Emblems are command-zone objects, not tokens (CR 114): they persist off the battlefield.
            && !Emblems.IsEmblem(state.Cards.GetDefinition(card.Id))).ToArray())
        {
            state.Zone(token.Zone).Remove(token.Id);
            state.Cards.Remove(token.Id);
            applied.Add("A token outside the battlefield ceased to exist.");
        }
    }
}
