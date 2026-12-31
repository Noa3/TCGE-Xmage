// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

public sealed partial class MagicRules
{
    private static bool CanBlockIntimidate(MatchState state, CardInstanceId attacker, CardInstanceId blocker)
    {
        var attacking = state.Cards.Get(attacker);
        if (!HasBlockingKeyword(state, attacking, MagicKeywords.Intimidate)) return true;
        // CR 702.13b: artifact creatures need no shared color. Use current characteristics
        // so neither a concealed printed artifact nor printed colors on a different face qualify.
        if (HasCurrentType(state, blocker, MagicCardTypes.Artifact)) return true;
        var attackingColors = ProtectionSourceColors(state, attacker);
        return attackingColors.Count != 0 && ProtectionSourceColors(state, blocker).Any(attackingColors.Contains);
    }
}
