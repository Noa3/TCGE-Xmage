// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>
/// "another target ..." (Baron Sengir: "{T}: Regenerate another target Vampire."): the ability's own source is not a legal
/// target. The offers already left it out (MagicRules' target enumeration); the validation of an activation now refuses it
/// too, so an action built by hand cannot name the source either (OfferBench found the rules accepting it).
/// </summary>
internal static class AnotherTargetRule
{
    internal static bool TargetsOwnSource(ActivatedAbility ability, CardInstanceId source, IReadOnlyList<CardInstanceId> targets)
    {
        if (targets.Count == 0 || !targets.Contains(source)) return false;
        // One card target per spec: the slot of an "another" spec must not be the source.
        if (ability.Targets.Count == targets.Count)
            return ability.Targets.Where((spec, index) => spec is EntryPermanentTargetSpec { Another: true } && targets[index] == source).Any();
        return ability.Targets.Any(spec => spec is EntryPermanentTargetSpec { Another: true });
    }
}
