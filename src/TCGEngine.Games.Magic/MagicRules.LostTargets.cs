// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

public sealed partial class MagicRules
{
    /// <summary>
    /// CR 608.2b for a spell or ability with several targets: each target is checked again as it begins to resolve. One that
    /// has become illegal is not affected - "Return three target creatures to their owners' hands." must not fetch the one that
    /// died in response out of the graveyard - and the others are. Returns true when no target is left, so that it does not
    /// resolve at all. A single target is checked before this, together with its lock on the object it was (CR 400.7).
    /// </summary>
    private bool LosesEveryTarget(MatchState state, StackEntry entry)
    {
        var resolution = entry.Resolution;
        if (resolution.Targets.Count == 0 || SlotSpecs(resolution) is not { } specs) return false;
        var lost = resolution.Targets.Where((target, slot) => !IsStillLegal(state, entry, specs[slot], target)).Distinct().ToArray();
        if (lost.Length == 0) return false;
        // A permanent chosen for two slots ("target artifact, target creature") is lost only when neither may keep it.
        lost = lost.Where(target => !resolution.Targets.Where((other, slot) => other == target && IsStillLegal(state, entry, specs[slot], other)).Any()).ToArray();
        resolution.LoseTargets(lost);
        return resolution.StackTargets.Count == 0 && resolution.PlayerTargets.Count == 0 && resolution.Targets.All(resolution.IsLostTarget);
    }

    // A copy of a spell has no card; its colors are the copied card's (CR 707.10), and so is the source a protection asks about.
    private bool IsStillLegal(MatchState state, StackEntry entry, ITargetSpec spec, CardInstanceId target) =>
        ValidateTargets(state, [spec], [target], [], entry.Controller, []).Accepted
        && !(entry.Kind == StackItemKind.Spell && HasColorProtectedSpellTarget(state, SpellCardOf(entry), [target], spell: true));

    /// <summary>The printed target of every card target, or null when the slots cannot be told apart from here.</summary>
    private static ITargetSpec[]? SlotSpecs(AbilityResolution resolution)
    {
        var specs = resolution.Ability.Targets;
        if (specs is [UpToTargetsSpec upTo]) return Enumerable.Repeat<ITargetSpec>(upTo.Single, resolution.Targets.Count).ToArray();
        if (specs.Count < 2 || specs.Any(spec => spec is not (TargetSpec { Count: 1 } or EntryPermanentTargetSpec { UpToOne: false } or StackTargetSpec or PlayerTargetSpec)))
            return null;
        var cards = specs.Where(spec => spec is not (StackTargetSpec or PlayerTargetSpec)).ToArray();
        return cards.Length == resolution.Targets.Count ? cards : null;
    }
}
