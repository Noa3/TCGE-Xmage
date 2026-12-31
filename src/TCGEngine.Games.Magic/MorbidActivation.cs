// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>
/// "Activate only if a creature died this turn." (Morbid, Skirsdag High Priest): a limit on activating (CR 602.5b) that asks
/// this turn's history. It reads the snapshot-safe fact MagicRules records on every player when a creature dies
/// (<see cref="TragicSlipEffect.CreatureDiedTurnKey"/>, set to the turn number), so a restored match answers the same.
/// </summary>
internal static class MorbidActivation
{
    internal static Func<MatchState, CardInstance, bool>? Read(string condition) =>
        condition == "a creature died this turn" ? (state, _) => TragicSlipEffect.CreatureDiedThisTurn(state) : null;
}
