// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

public sealed partial class MagicRules
{
    private static bool CanBlockFear(MatchState state, CardInstanceId attacker, CardInstanceId blocker)
    {
        if (!HasBlockingKeyword(state, state.Cards.Get(attacker), MagicKeywords.Fear)) return true;
        // CR 702.36b: the artifact exception is independent of either creature's color.
        return HasCurrentType(state, blocker, MagicCardTypes.Artifact) || HasCurrentColor(state, blocker, "black");
    }
}
