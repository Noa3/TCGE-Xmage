// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using System.Globalization;
using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>Shared target specs for the batch 28 modal modes.</summary>
internal static class ModalBatch28Targets
{
    internal static readonly TargetSpec AuraAttachedToCreature = new("target Aura attached to a creature",
        (state, _, id) => state.Cards.TryGet(id) is { Zone.Kind: ZoneKind.Battlefield, AttachedTo: { } host }
            && AuraAttachment.IsAura(MagicRules.CurrentTypeSymbols(state, id))
            && state.Cards.TryGet(host) is { Zone.Kind: ZoneKind.Battlefield }
            && MagicRules.HasCurrentType(state, host, MagicCardTypes.Creature));

    internal static readonly TargetSpec NonattackingCreature = new("target nonattacking creature",
        (state, chooser, id) => MagicTargets.Creature.IsLegalTarget(state, id, chooser)
            && state.Cards.TryGet(id) is { IsAttacking: false });

    internal static readonly TargetSpec CreatureOrPlaneswalker = new("target creature or planeswalker",
        (state, _, id) => state.Cards.TryGet(id) is { Zone.Kind: ZoneKind.Battlefield }
            && (MagicRules.HasCurrentType(state, id, MagicCardTypes.Creature)
                || MagicRules.HasCurrentType(state, id, MagicCardTypes.Planeswalker)));

    internal static readonly TargetSpec OpponentCreature = new("target creature an opponent controls",
        (state, chooser, id) => MagicTargets.Creature.IsLegalTarget(state, id, chooser)
            && state.Cards.TryGet(id) is { } card && card.Controller != chooser
            && state.OpponentsOf(chooser).Any(player => player.Id == card.Controller && !player.HasLost));
}

/// <summary>"~ deals N damage to each creature with flying" (Take Down, Gruul Charm).</summary>
internal sealed class DamageEachFlyingCreatureEffect(int amount) : EffectComponent
{
    internal int Amount { get; } = amount;
    public override string Id => FormattableString.Invariant($"damage-each-flying-creature:{Amount}");
    public override string Describe() => $"deal {Amount} damage to each creature with flying";

    public override void Resolve(EffectContext context)
    {
        if (Amount <= 0) return;
        var creatures = context.State.Battlefields
            .Where(card => MagicRules.HasCurrentType(context.State, card.Id, MagicCardTypes.Creature)
                && MagicRules.HasBlockingKeyword(context.State, card, MagicKeywords.Flying))
            .Select(card => card.Id)
            .ToList();
        if (creatures.Count == 0) return;
        var affected = MagicRules.DealSourceDamageToPermanents(context.State, context.Runtime,
            context.Resolution.Source, creatures, Amount, Describe());
        if (affected > 0) context.Log($"{affected} creature(s) with flying were dealt damage.");
    }
}

/// <summary>"Remove two loyalty counters from each planeswalker" (Pestilent Haze).</summary>
internal sealed class RemoveLoyaltyCountersFromEachPlaneswalkerEffect(int count) : EffectComponent
{
    internal int Count { get; } = count;
    public override string Id => FormattableString.Invariant($"remove-loyalty-each-planeswalker:{Count}");
    public override string Describe() => $"remove {Count} loyalty counters from each planeswalker";

    public override void Resolve(EffectContext context)
    {
        var changed = 0;
        foreach (var walker in context.State.Battlefields
            .Where(card => MagicRules.HasCurrentType(context.State, card.Id, MagicCardTypes.Planeswalker)).ToArray())
        {
            var remove = Math.Min(Count, walker.CounterTotal(MagicCounters.Loyalty));
            if (remove <= 0) continue;
            new RemoveCountersCost(MagicCounters.Loyalty, remove).Pay(walker);
            changed++;
        }
        if (changed > 0)
            context.Log($"Removed {Count} loyalty counter(s) from each of {changed} planeswalker(s) where possible.");
    }
}

/// <summary>"Gain control of all permanents you own" (Gruul Charm).</summary>
internal sealed class GainControlOfOwnedPermanentsEffect : EffectComponent
{
    public override string Id => "gain-control-all-owned-permanents";
    public override string Describe() => "gain control of all permanents you own";

    public override void Resolve(EffectContext context)
    {
        var gained = 0;
        foreach (var card in context.State.Battlefields.ToArray())
        {
            if (card.Owner != context.Controller || card.Controller == context.Controller) continue;
            card.Controller = context.Controller;
            card.HasSummoningSickness = true;
            gained++;
        }
        if (gained > 0)
            context.Log($"{context.Controller} gains control of {gained} permanent(s) they own.");
    }
}

/// <summary>"Gain control of target nonland permanent with mana value 1 or less" (Archmage's Charm).</summary>
internal sealed class GainControlOfTargetPermanentEffect : EffectComponent
{
    public override string Id => "gain-control-target-permanent";
    public override string Describe() => "gain control of target nonland permanent";

    public override void Resolve(EffectContext context)
    {
        if (context.TargetOrNull(0) is not { Zone.Kind: ZoneKind.Battlefield } target) return;
        if (target.Controller != context.Controller)
        {
            target.Controller = context.Controller;
            target.HasSummoningSickness = true;
        }
        context.Log($"{context.Controller} gains control of {MagicCardNames.Name(context, target)}.");
    }
}

/// <summary>"Exile all artifacts with mana value 3 or less" (Ruinous Rampage).</summary>
internal sealed class ExileArtifactsManaValueOrLessEffect(int maximumManaValue) : EffectComponent
{
    internal int MaximumManaValue { get; } = maximumManaValue;
    public override string Id => FormattableString.Invariant($"exile-artifacts-mana-value-or-less:{MaximumManaValue}");
    public override string Describe() => $"exile all artifacts with mana value {MaximumManaValue} or less";

    public override void Resolve(EffectContext context)
    {
        var cards = context.State.Battlefields
            .Where(card => MagicRules.HasCurrentType(context.State, card.Id, MagicCardTypes.Artifact)
                && MagicPermanentManaValue.Of(context.State, card) <= MaximumManaValue)
            .Select(card => card.Id)
            .ToArray();
        if (cards.Length == 0) return;
        context.Runtime.ExileCardsTogether(cards);
        context.Log($"{cards.Length} artifact(s) with mana value {MaximumManaValue} or less were exiled.");
    }
}

/// <summary>
/// "Mill five cards, then you may put a land card from your graveyard onto the battlefield tapped"
/// (Wreck and Rebuild): the choice is over the controller's graveyard when the spell resolves.
/// </summary>
internal sealed class MayPutLandFromGraveyardOntoBattlefieldTappedEffect : ResolutionChoiceEffect
{
    public override string Id => "may-put-land-from-graveyard-tapped";
    public override string Describe() => "you may put a land card from your graveyard onto the battlefield tapped";
    internal override string Prompt(MatchState state, PlayerId controller) =>
        "You may put a land card from your graveyard onto the battlefield tapped.";
    internal override int MinSelections(int options) => 1;
    internal override int MaxSelections(int options) => Math.Min(1, options);

    internal override DecisionOption[] Options(MatchState state, PlayerId controller, CardInstanceId source)
    {
        var lands = state.Zone(ZoneId.Of(ZoneKind.Graveyard, controller)).Order
            .Where(id => state.Cards.TryGet(id) is { IsToken: false } card
                && state.Cards.GetDefinition(id).HasType(MagicCardTypes.Land))
            .Select(id => new DecisionOption($"card:{id.Value}", state.Cards.GetDefinition(id).Name, id))
            .ToList();
        if (lands.Count == 0) return [];
        lands.Add(new DecisionOption(DecisionOptions.Decline, "Do not put a land onto the battlefield"));
        return [.. lands];
    }

    internal override void Apply(MatchState state, IEffectRuntime runtime, PlayerId controller, IReadOnlyList<string> selected)
    {
        if (selected is not [var chosen] || chosen == DecisionOptions.Decline) return;
        var id = CardOf(chosen);
        if (state.Cards.TryGet(id) is not { Zone.Kind: ZoneKind.Graveyard, IsToken: false } card
            || card.Zone != ZoneId.Of(ZoneKind.Graveyard, controller)
            || !state.Cards.GetDefinition(id).HasType(MagicCardTypes.Land)) return;
        runtime.MoveCardToBattlefieldTapped(id);
        runtime.Log($"{controller} puts {state.Cards.GetDefinition(id).Name} onto the battlefield tapped.");
    }
}

/// <summary>
/// "Target player discards all cards in their hand, then draws that many cards" (Collective Defiance):
/// one synchronous player-targeted wheel, so it slices safely in a combined modal program.
/// </summary>
internal sealed class TargetPlayerDiscardsHandThenDrawsSameEffect : EffectComponent
{
    public override string Id => "target-player-discard-hand-draw-same";
    public override string Describe() => "target player discards their hand, then draws that many cards";

    public override void Resolve(EffectContext context)
    {
        if (context.PlayerTargetOrNull(0) is not { HasLost: false } target) return;
        var hand = context.State.Cards.InZone(ZoneId.Of(ZoneKind.Hand, target.Id))
            .Where(card => !card.IsToken).Select(card => card.Id).ToArray();
        if (hand.Length > 0) context.Runtime.DiscardCardsTogether(hand);
        if (hand.Length > 0) context.Runtime.DrawCard(target.Id, hand.Length);
        context.Log($"{target.Id} discards {hand.Length} card(s) and draws {hand.Length} card(s).");
    }
}
