// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>Which cards of the revealed hand the caster may choose.</summary>
internal enum HandPickFilter
{
    Any,
    NoncreatureNonland,
    Nonland,
    NonlandManaValueAtMostThree,
    CreatureOrPlaneswalker,
    Creature,
    Artifact,
    ArtifactOrCreature,
    InstantOrSorcery,
    Noncreature,
    Enchantment,
    NonlandPermanent,
    CreatureEnchantmentOrPlaneswalker,
    NonbasicLand,
    NonlegendaryNonland,
    ArtifactInstantOrSorcery,
    GreenOrWhiteCreature,
    SpiritOrArcane,
    ManaValueAtLeastThree,
    ManaValueAtLeastFour,
}

/// <summary>
/// "Target [player|opponent] reveals their hand. You choose [a card] from it. That player discards that card."
/// The caster chooses; the revealed hand is public (CR 701.20a, 701.9a). Thoughtseize also costs the caster life.
/// </summary>
internal sealed class HandPickDiscardEffect(HandPickFilter filter, bool opponentsOnly = true, int casterLifeLoss = 0) : EffectComponent
{
    public HandPickFilter Filter { get; } = filter;
    public bool OpponentsOnly { get; } = opponentsOnly;
    public int CasterLifeLoss { get; } = casterLifeLoss;

    public override string Id => Filter switch
    {
        HandPickFilter.Any => "reveal_hand_choose_discard",
        HandPickFilter.NoncreatureNonland => "reveal_hand_choose_noncreature_nonland_discard",
        HandPickFilter.Nonland => "reveal_hand_choose_nonland_discard",
        HandPickFilter.NonlandManaValueAtMostThree => "reveal_hand_choose_nonland_mv3_discard",
        HandPickFilter.CreatureOrPlaneswalker => "reveal_hand_choose_creature_or_planeswalker_discard",
        HandPickFilter.Creature => "reveal_hand_choose_creature_discard",
        HandPickFilter.Artifact => "reveal_hand_choose_artifact_discard",
        HandPickFilter.ArtifactOrCreature => "reveal_hand_choose_artifact_or_creature_discard",
        HandPickFilter.InstantOrSorcery => "reveal_hand_choose_instant_or_sorcery_discard",
        HandPickFilter.Noncreature => "reveal_hand_choose_noncreature_discard",
        HandPickFilter.Enchantment => "reveal_hand_choose_enchantment_discard",
        HandPickFilter.NonlandPermanent => "reveal_hand_choose_nonland_permanent_discard",
        HandPickFilter.CreatureEnchantmentOrPlaneswalker => "reveal_hand_choose_creature_enchantment_or_planeswalker_discard",
        HandPickFilter.NonbasicLand => "reveal_hand_choose_nonbasic_land_discard",
        HandPickFilter.NonlegendaryNonland => "reveal_hand_choose_nonlegendary_nonland_discard",
        HandPickFilter.ArtifactInstantOrSorcery => "reveal_hand_choose_artifact_instant_or_sorcery_discard",
        HandPickFilter.GreenOrWhiteCreature => "reveal_hand_choose_green_or_white_creature_discard",
        HandPickFilter.SpiritOrArcane => "reveal_hand_choose_spirit_or_arcane_discard",
        HandPickFilter.ManaValueAtLeastThree => "reveal_hand_choose_mv3_or_greater_discard",
        HandPickFilter.ManaValueAtLeastFour => "reveal_hand_choose_mv4_or_greater_discard",
        _ => throw new InvalidOperationException("Unknown hand-pick filter."),
    } + (CasterLifeLoss > 0 ? $"_lose{CasterLifeLoss}" : "");

    public override string Describe() => "target " + (OpponentsOnly ? "opponent" : "player") + " reveals their hand; you choose "
        + HandPickDiscardRequest.CardPhrase(Filter) + " from it; that player discards it"
        + (CasterLifeLoss > 0 ? $"; you lose {CasterLifeLoss} life" : "");

    public override void Resolve(EffectContext ctx)
    {
        if (ctx.PlayerTargetOrNull(0) is not { HasLost: false } target)
        {
            ctx.Log("The targeted player is no longer in the game.");
            return;
        }
        var hand = HandPickDiscardRequest.HandOf(ctx.State, target.Id);
        // Revealing is public to every player, unlike a private look at the choosing player's own cards.
        ctx.Log($"{target.Id} reveals their hand: "
            + (hand.Count == 0 ? "no cards" : string.Join(", ", hand.Select(card => ctx.State.Cards.GetDefinition(card).Name))) + ".");
        var options = HandPickDiscardRequest.OptionsFor(ctx.State, target.Id, Filter);
        switch (options.Length)
        {
            case 0:
                ctx.Log("There is no card to choose.");
                break;
            case 1:
                // A forced choice is still the caster's choice, but there is nothing to decide.
                ctx.Runtime.DiscardCardsTogether([options[0].Card!.Value]);
                break;
            default:
                var request = new DecisionRequest(ctx.Runtime.NewDecisionId(), ctx.Controller, DecisionKind.ChooseCard,
                    HandPickDiscardRequest.Prompt(target.Id, Filter), options, 1, 1,
                    HandPickDiscardRequest.KeyFor(ctx.Resolution));
                ctx.Resolution.SuspendForDecision(request.Id);
                ctx.Runtime.CreateDecision(request);
                return; // The life instruction follows the discard, after the caster's answer.
        }
        ApplyLifeLoss(ctx.Runtime, ctx.Controller);
    }

    /// <summary>The instruction after the discard; it does not depend on a card having been chosen.</summary>
    internal void ApplyLifeLoss(IEffectRuntime runtime, PlayerId caster)
    {
        if (CasterLifeLoss > 0) runtime.LoseLife(caster, CasterLifeLoss);
    }
}
