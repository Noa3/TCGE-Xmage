// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

public sealed partial class MagicRules
{
    /// <summary>CR 506.4: the permanent stops being an attacking or blocking creature (regeneration, "remove it from combat").</summary>
    internal static void RemoveFromCombat(MatchState state, CardInstance card)
    {
        if (state.PhaseContext is not MagicCombatContext combat) return;
        if (combat.Attackers.Remove(card.Id)) combat.NoteAttackerRemoval(card.Id);
        combat.PruneAttackBands();
        combat.BlockingCreatures.Remove(card.Id);
        foreach (var other in state.Battlefields) other.BlockedBy.Remove(card.Id);
        card.BlockedBy.Clear();
        card.IsAttacking = false;
        card.HasBeenBlocked = false;
        combat.StrikeAssignments.RemoveAll(assignment => assignment.Attacker == card.Id);
        foreach (var assignment in combat.StrikeAssignments)
            for (var i = assignment.Blockers.Count - 1; i >= 0; --i)
                if (assignment.Blockers[i] == card.Id)
                {
                    assignment.Blockers.RemoveAt(i);
                    assignment.DamageToBlockers.RemoveAt(i);
                }
        combat.InitialStrikeParticipants.Remove(card.Id);
    }
}

/// <summary>"[untap it and] remove it from combat" about the source (Gustcloak Harrier).</summary>
internal sealed class RemoveSourceFromCombatEffect(bool untap) : EffectComponent
{
    internal bool Untap { get; } = untap;
    public override string Id => Untap ? "untap-and-remove-source-from-combat" : "remove-source-from-combat";
    public override string Describe() => Untap ? "untap this creature and remove it from combat" : "remove this creature from combat";

    public override void Resolve(EffectContext ctx)
    {
        if (ctx.State.Cards.TryGet(ctx.Resolution.Source) is not { Zone.Kind: ZoneKind.Battlefield } source) return;
        if (Untap) ctx.Runtime.Untap(source.Id);
        MagicRules.RemoveFromCombat(ctx.State, source);
    }
}

/// <summary>"... and remove it from combat" about the target (Spires of Orazca). It deals and is dealt no combat damage (CR 506.4).</summary>
internal sealed class RemoveTargetFromCombatEffect : EffectComponent
{
    public override string Id => "remove-target-from-combat";
    public override string Describe() => "remove the target from combat";

    public override void Resolve(EffectContext ctx)
    {
        if (ctx.TargetOrNull(0) is { Zone.Kind: ZoneKind.Battlefield } card) MagicRules.RemoveFromCombat(ctx.State, card);
    }
}
