// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

public sealed partial class MagicRules
{
    private void TrackHandTopSourceDeparture(MatchState state, CardInstanceId card, ZoneId from, ZoneId to)
    {
        if (from.Kind != ZoneKind.Stack || to.Kind == ZoneKind.Stack) return;
        var entry = state.Stack.LastOrDefault();
        if (entry is null || entry.SourceCard != card || !HandLibraryTopRequest.IsProgram(entry.Resolution.Ability)
            || !state.PendingDecisions.Any(request => HandLibraryTopRequest.IsBoundTo(entry, request)
                || IsCommanderDrawReplacementContinuation(entry, request))) return;
        // Reuse the existing snapshot-persistent physical incarnation ledger, scoped to this
        // already-running program. Normal completion has already popped its stack entry.
        _auraIncarnations[card] = checked(++_auraIncarnationSequence);
    }
}
