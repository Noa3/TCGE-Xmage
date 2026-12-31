// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

public sealed partial class MagicRules
{
    public IReadOnlyList<SourceCounterView> GetPlayerPublicCountersForView(MatchState state, PlayerId player)
    {
        if (Commander is null) return Array.Empty<SourceCounterView>();
        // Read the authoritative physical-source ledger, not life lost or current controller.
        // Commander designation is public; no current zone membership or printed identity travels here.
        return Commander.CommanderDamage
            .Where(entry => entry.Opfer == player && entry.Schaden > 0 && Commander.IsDesignatedCommander(entry.Commander))
            .OrderBy(entry => entry.Commander.Value)
            .Select(entry => new SourceCounterView("magic.commander.damage", entry.Commander, entry.Schaden, CommanderRules.CommanderDamageLimit))
            .ToArray();
    }
}
