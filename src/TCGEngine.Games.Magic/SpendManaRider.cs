// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>
/// Spend riders on mana abilities: mana whose restriction text carries a rider that fires when the
/// mana is spent on a spell — "that spell can't be countered" (Cavern of Souls, Boseiju, Who Shelters
/// All) or "it gains haste" (Hall of the Bandit Lord). The rider restrictions are payment-transparent
/// markers (see ManaRestriction.Parse): the pool they land in is usable like ordinary mana, and the
/// rider is read from the restrictions recorded on the spell card when its cost was paid
/// (<see cref="SpentManaEntry.RecordedRestrictions"/>).
/// </summary>
internal static class SpendManaRider
{
    /// <summary>Boseiju's {C}: spendable on anything; only an instant or sorcery spell it pays for is uncounterable.</summary>
    internal const string Boseiju = "to cast an instant or sorcery spell (can't be countered)";

    /// <summary>Hall of the Bandit Lord's {C}: spendable on anything; a creature spell it pays for gains haste.</summary>
    internal const string Hall = "any spell (gains haste if creature)";

    internal const string UncounterableSuffix = " (can't be countered)";

    /// <summary>Whether mana spent on this spell makes it uncounterable (CR 101.2, the rider on the spend).</summary>
    internal static bool PreventsCounter(IReadOnlyList<string> restrictions, CardDefinition spell) =>
        restrictions.Any(restriction =>
            restriction == Boseiju
                ? spell.HasType(MagicCardTypes.Instant) || spell.HasType(MagicCardTypes.Sorcery)
                : restriction.EndsWith(UncounterableSuffix, StringComparison.Ordinal));

    /// <summary>Whether mana spent on this creature spell makes the creature gain haste as it enters (CR 702.10).</summary>
    internal static bool GrantsHaste(IReadOnlyList<string> restrictions, CardDefinition spell) =>
        spell.HasType(MagicCardTypes.Creature) && restrictions.Contains(Hall);
}
