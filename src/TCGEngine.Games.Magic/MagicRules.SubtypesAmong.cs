// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

public sealed partial class MagicRules
{
    /// <summary>
    /// The types of <paramref name="types"/> the object has right now, each answered exactly as <see cref="HasCurrentSubtype"/>
    /// answers it, with the object's current subtypes (CurrentSubtypeSymbols: every continuous effect) worked out once
    /// instead of once per asked type. "Choose a creature type" asks about every creature type of every creature.
    /// </summary>
    internal static IEnumerable<string> CurrentSubtypesAmong(MatchState state, TCGEngine.Core.CardInstanceId id, IEnumerable<string> types)
    {
        IReadOnlySet<string>? symbols = null;
        foreach (var type in types)
        {
            if (LandSubtypes.Contains(type) ? HasCurrentSubtype(state, id, type)
                : (symbols ??= CurrentSubtypeSymbols(state, id)).Contains(CreatureTypes.Normalize(type)))
                yield return type;
        }
    }
}
