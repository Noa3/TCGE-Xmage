// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>"Put target creature into its owner's library second from the top. Its controller gains N life."
/// (Oust): the life gain belongs to the controller the permanent had before it moved (CR 608.2h).</summary>
internal sealed class PutSecondFromTopWithControllerLifeEffect(int life) : EffectComponent
{
    internal int Life { get; } = life;
    public override string Id => $"put_second_from_top_with_controller_life:{Life}";
    public override string Describe() => $"put the target into its owner's library second from the top; its controller gains {Life} life";

    public override void Resolve(EffectContext context)
    {
        if (context.TargetOrNull(0) is not { Zone.Kind: ZoneKind.Battlefield } target) return;
        var lastController = target.Controller;
        var card = target;
        card.IsFaceDown = false;
        card.Controller = card.Owner;
        var previousTop = context.State.Zone(ZoneId.Of(ZoneKind.Library, card.Owner)).Order.FirstOrDefault();
        context.Runtime.MoveCardToLibraryTop(card.Id, card.Owner);
        if (previousTop.IsValid && previousTop != card.Id)
            context.Runtime.MoveCardToLibraryTop(previousTop, card.Owner);
        context.Log($"{card.Owner} puts {context.State.Cards.GetDefinition(card.Id).Name} second from the top of their library.");
        if (Life > 0 && lastController.IsValid) context.Runtime.GainLife(lastController, Life);
    }
}

/// <summary>"Destroy target ...; it deals N damage to that permanent's controller." (Smash to Smithereens,
/// Destructive Revelry, Consign to the Pit). The controller is read before the destroy, as the object last existed (CR 608.2h).</summary>
internal sealed class DestroyWithFixedControllerDamageEffect(int damage) : EffectComponent
{
    internal int Damage { get; } = damage;
    public override string Id => $"destroy_with_fixed_controller_damage:{Damage}";
    public override string Describe() => $"destroy the target and deal {Damage} damage to its controller";

    public override void Resolve(EffectContext context)
    {
        if (context.TargetOrNull(0) is not { Zone.Kind: ZoneKind.Battlefield } target) return;
        var lastController = target.Controller;
        context.Runtime.DestroyPermanent(target.Id, "destroy target");
        var survives = target.Zone == ZoneId.Battlefield;
        var controller = survives ? target.Controller : lastController;
        if (Damage > 0 && controller.IsValid)
            context.Runtime.DealDamageToPlayer(new PlayerDamage(context.Resolution.Source, context.Controller, controller, Damage));
    }
}

/// <summary>"Deals N damage to target player equal to the number of cards in that player's hand." is
/// PlayerScaledSpellEffects' HandSizeDamageToTargetPlayerEffect; this is the fixed player-target damage
/// partner for the two-target damage sentence.</summary>
internal sealed class DamageTargetPlayerEffect(int amount) : EffectComponent
{
    internal int Amount { get; } = amount;
    public override string Id => $"damage_target_player:{Amount}";
    public override string Describe() => $"deal {Amount} damage to target player";

    public override void Resolve(EffectContext context)
    {
        if (context.PlayerTargetOrNull(0) is not { HasLost: false } player) return;
        var dealt = context.Runtime.DealDamageToPlayer(new PlayerDamage(context.Resolution.Source, context.Controller, player.Id, Amount));
        if (dealt > 0) context.Log($"Deal {dealt} damage to {player.Id}.");
    }
}

/// <summary>"~ deals N damage to target player and M damage to each creature that player controls."
/// (Chandra's Fury, Radiating Lightning). The creature set is fixed before any damage is dealt (CR 608.2h).</summary>
internal sealed class DamageTargetPlayerAndControlledCreaturesEffect(int playerDamage, int creatureDamage) : EffectComponent
{
    internal int PlayerAmount { get; } = playerDamage;
    internal int CreatureAmount { get; } = creatureDamage;
    public override string Id => $"damage_target_player_and_controlled_creatures:{PlayerAmount}:{CreatureAmount}";
    public override string Describe() => $"deal {PlayerAmount} damage to target player and {CreatureAmount} damage to each creature that player controls";

    public override void Resolve(EffectContext context)
    {
        if (context.PlayerTargetOrNull(0) is not { HasLost: false } player) return;
        var creatures = context.State.Battlefields
            .Where(card => card.Controller == player.Id && MagicRules.HasCurrentType(context.State, card.Id, MagicCardTypes.Creature))
            .Select(card => card.Id).ToArray();
        var dealt = context.Runtime.DealDamageToPlayer(new PlayerDamage(context.Resolution.Source, context.Controller, player.Id, PlayerAmount));
        if (dealt > 0) context.Log($"Deal {dealt} damage to {player.Id}.");
        if (creatures.Length > 0 && CreatureAmount > 0)
            MagicRules.DealSourceDamageToPermanents(context.State, context.Runtime, context.Resolution.Source, creatures, CreatureAmount, Describe());
    }
}

/// <summary>"Prevent all damage that would be dealt to you and creatures you control this turn."
/// (Safe Passage): the player resource is stamped for this turn and consulted where damage is applied.
/// A creature receives the protection by being controlled by that player when damage is dealt, matching
/// the continuous replacement's effect on creatures that arrive later that turn.</summary>
internal sealed class PreventAllDamageToYouAndControlledCreaturesEffect : EffectComponent
{
    internal const string TurnKey = "magic.prevent-all-damage-to-you-and-creatures.turn";
    public override string Id => "prevent_all_damage_to_you_and_controlled_creatures:until_eot";
    public override string Describe() => "prevent all damage that would be dealt to you and creatures you control this turn";

    public override void Resolve(EffectContext context)
    {
        var player = context.Controller;
        if (!context.State.TryGetPlayer(player, out _)) return;
        var resources = context.State.Player(player).Resources;
        var before = resources[TurnKey];
        if (before != context.State.TurnNumber)
        {
            resources.Set(TurnKey, context.State.TurnNumber);
            context.Runtime.Emit(new ResourceChangedEvent(player, TurnKey, before, context.State.TurnNumber));
        }
        context.Log($"All damage that would be dealt to {player} and creatures they control is prevented this turn.");
    }

    internal static bool PreventsPlayerDamage(MatchState state, PlayerId player) =>
        state.TryGetPlayer(player, out var statePlayer) && statePlayer.Resources[TurnKey] == state.TurnNumber;

    internal static bool PreventsCreatureDamage(MatchState state, CardInstance card) =>
        card.Zone.Kind == ZoneKind.Battlefield
        && state.TryGetPlayer(card.Controller, out var controller)
        && controller.Resources[TurnKey] == state.TurnNumber
        && MagicRules.HasCurrentType(state, card.Id, MagicCardTypes.Creature);
}
