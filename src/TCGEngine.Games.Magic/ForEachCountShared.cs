// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

namespace TCGEngine.Games.Magic;

public static partial class ForEachCount
{
    /// <summary>
    /// "the greatest number of creatures you control that have a creature type in common" (Skemfar Shadowsage): the largest
    /// number of the controller's creatures that share one creature type, counted as the instruction resolves (CR 608.2h, 205.3m).
    /// A creature with changeling has every creature type (CR 702.73a), so it is in every tally.
    /// </summary>
    public static Count? ReadGreatestShared(string plural)
    {
        if (plural.Trim().TrimEnd('.') != "creatures you control that have a creature type in common") return null;
        return (state, source) =>
        {
            var tally = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
            foreach (var permanent in state.Battlefields)
            {
                if (permanent.Controller != source.Controller || !MagicRules.HasCurrentType(state, permanent.Id, MagicCardTypes.Creature)) continue;
                foreach (var type in MagicRules.CurrentSubtypeSymbols(state, permanent.Id).Where(CreatureTypes.Canonical.ContainsKey))
                    tally[type] = tally.GetValueOrDefault(type) + 1;
            }
            return tally.Count == 0 ? 0 : tally.Values.Max();
        };
    }
}
