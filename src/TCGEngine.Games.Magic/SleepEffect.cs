// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>Taps a target player's creatures and binds that group to the same player's next untap step.</summary>
internal sealed class SleepEffect : EffectComponent
{
    public override string Id => "tap_and_freeze_target_players_creatures";
    public override string Describe() => "tap all creatures target player controls and prevent their next untap during that player's untap step";

    public override void Resolve(EffectContext context)
    {
        if (context.PlayerTargetOrNull(0) is not { } target) return;
        var group = context.State.Battlefields.Where(card => card.Controller == target.Id
            && MagicRules.HasCurrentType(context.State, card.Id, MagicCardTypes.Creature)).ToArray();
        context.Runtime.TapTogether(group.Select(card => card.Id).ToArray());
        // The second instruction also applies to creatures that were tapped before the first.
        foreach (var card in group) NextUntapRestriction.Apply(card, target.Id, NextUntapRestriction.SleepKind);
    }
}

/// <summary>"Creatures and lands target opponent controls don't untap during their next untap
/// step." (Exhaustion): stamps the target player's current creatures and lands for that
/// player's next untap step, without tapping anything.</summary>
internal sealed class ExhaustionEffect : EffectComponent
{
    public override string Id => "skip-next-untap-target-opponent-creatures-and-lands";
    public override string Describe() => "creatures and lands target opponent controls don't untap during their next untap step";

    public override void Resolve(EffectContext context)
    {
        if (context.PlayerTargetOrNull(0) is not { } target) return;
        var group = context.State.Battlefields.Where(card => card.Controller == target.Id
            && (MagicRules.HasCurrentType(context.State, card.Id, MagicCardTypes.Creature)
                || MagicRules.HasCurrentType(context.State, card.Id, MagicCardTypes.Land))).ToArray();
        foreach (var card in group) NextUntapRestriction.Apply(card, target.Id);
        context.Log($"{group.Length} permanent(s) won't untap during {target.Id}'s next untap step.");
    }
}
