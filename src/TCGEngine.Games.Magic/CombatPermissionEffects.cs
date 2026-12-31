// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>
/// Combat permissions created for one turn: "~ can attack this turn as though it didn't have defender"
/// (CR 702.3b / 609.4) and "~ loses defender until end of turn" (CR 613.1f). The permission is a
/// turn-bound mark on the creature; the defender loss is a layer-6 keyword removal on the same card.
/// </summary>
internal static class AttackIgnoringDefenderPermission
{
    internal const string Kind = "magic.can-attack-ignoring-defender";

    internal static void Apply(MatchState state, CardInstance creature)
    {
        var entry = new TurnBoundEffect(Kind, null, state.TurnNumber);
        if (!creature.TurnBound.Contains(entry)) creature.TurnBound.Add(entry);
    }

    internal static bool Active(CardInstance creature) => creature.HasTurnBound(Kind);
}

/// <summary>"Wall of One Thousand Cuts can attack this turn as though it didn't have defender."</summary>
internal sealed class SourceCanAttackIgnoringDefenderEffect : EffectComponent
{
    public override string Id => "source-can-attack-ignoring-defender";
    public override string Describe() => "this permanent can attack this turn as though it didn't have defender";

    public override void Resolve(EffectContext context)
    {
        if (context.State.Cards.TryGet(context.Resolution.Source) is not { Zone.Kind: ZoneKind.Battlefield } source) return;
        AttackIgnoringDefenderPermission.Apply(context.State, source);
        context.Log($"{MagicCardNames.Name(context, source)} can attack this turn as though it didn't have defender.");
    }
}

/// <summary>"Target creature with defender can attack this turn as though it didn't have defender."</summary>
internal sealed class TargetCanAttackIgnoringDefenderEffect : EffectComponent
{
    public override string Id => "target-can-attack-ignoring-defender";
    public override string Describe() => "target creature can attack this turn as though it didn't have defender";

    public override void Resolve(EffectContext context)
    {
        if (context.TargetOrNull(0) is not { Zone.Kind: ZoneKind.Battlefield } target) return;
        AttackIgnoringDefenderPermission.Apply(context.State, target);
        context.Log($"{MagicCardNames.Name(context, target)} can attack this turn as though it didn't have defender.");
    }
}
