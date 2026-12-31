// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

internal enum ReturnAllGroup
{
    Creatures,
    AttackingCreatures,
    Permanents,
    CreaturesExceptKrakenLeviathanOctopusSerpent,
    ArtifactsOwnedByTargetPlayer,
    NonlandPermanentsTargetPlayerControls,
    ArtifactsAndEnchantments,
    ArtifactsYouControl,
    CreaturesWithoutPlusOnePlusOneCounter,
    Lands,
}

/// <summary>
/// "Return all &lt;group&gt; to their owners' hands." Not targeted: the group is read as the spell resolves and
/// every member moves, so hexproof and protection do not stop it. Tokens cease to exist in the hand (CR 111.7).
/// </summary>
/// <remarks>
/// A commander's owner is asked CR 903.9b's command-zone replacement (and an Oathbreaker's owner rules page 906.10's) before
/// the group moves, as the resolution begins (MagicRules.CommanderMoveQuestions.cs, which reads <see cref="Members"/>).
/// </remarks>
internal sealed class ReturnAllToHandEffect(ReturnAllGroup group) : EffectComponent
{
    private static readonly string[] Excluded = ["Kraken", "Leviathan", "Octopus", "Serpent"];

    public override string Id => "return_all_to_hand:" + group;

    public override string Describe() => group switch
    {
        ReturnAllGroup.Creatures => "return all creatures to their owners' hands",
        ReturnAllGroup.AttackingCreatures => "return all attacking creatures to their owner's hand",
        ReturnAllGroup.Permanents => "return all permanents to their owners' hands",
        ReturnAllGroup.ArtifactsOwnedByTargetPlayer => "return all artifacts target player owns to their hand",
        ReturnAllGroup.NonlandPermanentsTargetPlayerControls => "return all nonland permanents target player controls to their owner's hand",
        ReturnAllGroup.ArtifactsAndEnchantments => "return all artifacts and enchantments to their owners' hands",
        ReturnAllGroup.ArtifactsYouControl => "return all artifacts you control to their owner's hand",
        ReturnAllGroup.CreaturesWithoutPlusOnePlusOneCounter => "return each creature without a +1/+1 counter on it to its owner's hand",
        ReturnAllGroup.Lands => "return all lands to their owners' hands",
        _ => "return all creatures except Krakens, Leviathans, Octopuses and Serpents to their owners' hands",
    };

    private static bool NeedsTargetPlayer(ReturnAllGroup value) =>
        value is ReturnAllGroup.ArtifactsOwnedByTargetPlayer or ReturnAllGroup.NonlandPermanentsTargetPlayerControls;

    public override void Resolve(EffectContext ctx)
    {
        PlayerId? targetPlayer = null;
        if (NeedsTargetPlayer(group))
        {
            if (ctx.PlayerTargetOrNull(0) is not { } target)
            {
                ctx.Log("The target player is gone.");
                return;
            }
            targetPlayer = target.Id;
        }
        var members = Members(ctx.State, targetPlayer, ctx.Controller).Select(id => (id, ctx.State.Cards.Get(id).Owner)).ToArray();
        foreach (var (id, owner) in members)
            ctx.Runtime.MoveCard(id, ZoneId.Of(ZoneKind.Hand, owner));
        ctx.Log($"{members.Length} permanent(s) returned to hand.");
    }

    /// <summary>The permanents this instruction returns, read as it resolves; none without the target player it needs.</summary>
    internal IReadOnlyList<CardInstanceId> Members(MatchState state, PlayerId? targetPlayer, PlayerId? controller = null)
    {
        if (NeedsTargetPlayer(group) && targetPlayer is null)
            return Array.Empty<CardInstanceId>();
        return state.Battlefields.Where(card => group switch
        {
            ReturnAllGroup.Permanents => true,
            ReturnAllGroup.ArtifactsOwnedByTargetPlayer => card.Owner == targetPlayer && MagicRules.HasCurrentType(state, card.Id, MagicCardTypes.Artifact),
            ReturnAllGroup.NonlandPermanentsTargetPlayerControls => card.Controller == targetPlayer
                && MagicCardTypes.IsPermanent(MagicRules.CurrentTypeSymbols(state, card.Id))
                && !MagicRules.HasCurrentType(state, card.Id, MagicCardTypes.Land),
            ReturnAllGroup.ArtifactsAndEnchantments => MagicRules.HasCurrentType(state, card.Id, MagicCardTypes.Artifact)
                || MagicRules.HasCurrentType(state, card.Id, MagicCardTypes.Enchantment),
            ReturnAllGroup.ArtifactsYouControl => card.Controller == (controller ?? targetPlayer) && MagicRules.HasCurrentType(state, card.Id, MagicCardTypes.Artifact),
            ReturnAllGroup.AttackingCreatures => card.IsAttacking && MagicRules.HasCurrentType(state, card.Id, MagicCardTypes.Creature),
            ReturnAllGroup.Creatures => MagicRules.HasCurrentType(state, card.Id, MagicCardTypes.Creature),
            ReturnAllGroup.CreaturesWithoutPlusOnePlusOneCounter => MagicRules.HasCurrentType(state, card.Id, MagicCardTypes.Creature)
                && card.CounterTotal(MagicCounters.PlusOnePlusOne) == 0,
            ReturnAllGroup.Lands => MagicRules.HasCurrentType(state, card.Id, MagicCardTypes.Land),
            _ => MagicRules.HasCurrentType(state, card.Id, MagicCardTypes.Creature)
                && !Excluded.Any(type => MagicRules.HasCurrentSubtype(state, card.Id, type)),
        }).Select(card => card.Id).ToArray();
    }
}
