// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>
/// "that player" / "they" in a trigger body: the player the triggering event names (the damaged player, the caster, the
/// player who drew), carried as the waiting trigger's and the resolution's EventController.
/// </summary>
internal interface IEventPlayerEffect;

internal static class EventPlayer
{
    internal static bool Uses(ICardAbility ability) => ability is TriggeredAbility { Targets: [EntryPermanentTargetSpec { ThatPlayer: true }] }
        // "target creature card from that player's graveyard" (Ink-Eyes): the damaged player.
        || ability is TriggeredAbility { Targets: [TargetSpec { Count: 1 } graveyardSpec] }
            && graveyardSpec.Describe().EndsWith("card in that player's graveyard", StringComparison.Ordinal)
        // "incubate X, where X is that spell's mana value": the cast spell is the event's object.
        || ability.Effects.Any(effect => effect is IncubateEffect { AmountValue: EventSpellManaValue })
        || ability.Effects.Any(effect => effect is IEventPlayerEffect
        || effect is OptionalTriggerEffect optional && optional.Inner.Any(inner => inner is IEventPlayerEffect)
        // "that player loses X life", X counted as it resolves: the counted program needs the player as much as a fixed one.
        || effect is CountedProgramEffect counted && counted.Effects().Any(inner => inner is IEventPlayerEffect)
        || effect is OptionalPaymentEffect { Unless: false } payment && payment.Inner.Any(inner => inner is CopyEventSpellEffect)
        // "... unless that player pays" (Esper Sentinel, Smothering Tithe): the event's player is the payer.
        || effect is OptionalPaymentEffect { EventPayer: true, Unless: true } eventPays && eventPays.Inner.All(inner => inner is not CounterWardedTargeterEffect));

    /// <summary>Trigger families whose collector records the event's player.</summary>
    internal static bool Supplied(TriggeredAbility ability) => ability.Trigger is TriggerType.OnSpellCast or TriggerType.OnDealtDamageToPlayer
        // "Whenever ~ deals combat damage to a player, ... target ... that player controls": the own combat hit records the
        // damaged player for its targeted body (MagicRules.CollectOwnCombatHit).
        || ability is { Trigger: TriggerType.OnCombatDamageDealt, Conditions.Count: 0, Step.Length: 0, Targets: [EntryPermanentTargetSpec { ThatPlayer: true }] }
        // "target creature card from that player's graveyard" (Ink-Eyes): the damaged player.
        || ability is { Trigger: TriggerType.OnCombatDamageDealt, Conditions.Count: 0, Step.Length: 0, Targets: [TargetSpec { Count: 1 } graveyardSpec] }
            && graveyardSpec.Describe().EndsWith("card in that player's graveyard", StringComparison.Ordinal)
        // "Whenever equipped creature deals combat damage to a player, ... that player ...": the equipment
        // collector records the damaged player (MagicRules.CollectOwnCombatHit).
        || ability is { Trigger: TriggerType.OnCombatDamageDealt, Conditions: [AttachedCombatDamageCondition] }
        // "one or more creatures an opponent controls attack you and aren't blocked, that player ...":
        // the unblocked collector records the attacking player (MagicRules' declare-blockers finish).
        || ability is { Trigger: TriggerType.OnBecomesBlocked, Conditions: [AttackedYouUnblockedCondition] }
        // "becomes the target of a spell or ability an opponent controls, that player ...": the targeting object's controller.
        || ability.Trigger is TriggerType.OnBecameTarget && ability.Conditions is [TargetedItselfCondition { Whose: 1 }]
        || ability.Conditions.Any(condition => condition is IEventPlayerCondition) || IsStepPlayer(ability)
        // Entry watchers whose body asks the arriving permanent's controller ("you may have that player lose 1 life").
        || ability is { Trigger: TriggerType.OnEnterBattlefield, Conditions: [EntryWatchCondition] }
            && EntryWatcher.ActsOnArrival(ability)
        // Oran-Rief Hydra: the own-landfall collector stamps the entered land as the event object.
        || ability.Trigger is TriggerType.OnLandEntersBattlefield
            && ability.Effects.Any(effect => effect is EnteredLandSubtypeCountersEffect or EmeriaShepherdReturnEffect);

    /// <summary>"At the beginning of each player's upkeep, that player ...": the step's active player is the event player.</summary>
    internal static bool IsStepPlayer(ICardAbility ability) => ability is TriggeredAbility { Step.Length: > 0 } step
        && (step.Text.StartsWith("At the beginning of each player's ", StringComparison.Ordinal)
            || step.Text.StartsWith("At the beginning of each opponent's ", StringComparison.Ordinal))
        && (Uses(step) || step.Effects.Any(effect => effect is DiscardEffect { Whom: DrawCardsEffect.EventPlayer } or DrawCardsEffect { Who: DrawCardsEffect.EventPlayer }));

    internal static PlayerId? Of(EffectContext ctx) =>
        ctx.Resolution.EventController is { Player.IsValid: true } witness && ctx.State.TryGetPlayer(witness.Player, out var player) && !player.HasLost
            ? witness.Player : null;
}

/// <summary>"~ deals N damage to that player" (dealt by the source).</summary>
internal sealed class EventPlayerDamageEffect(int amount) : EffectComponent, IEventPlayerEffect
{
    internal int Amount { get; } = amount;
    public override string Id => $"event-player-damage:{Amount}";
    public override string Describe() => $"deals {Amount} damage to that player";
    public override void Resolve(EffectContext ctx)
    {
        if (EventPlayer.Of(ctx) is { } player)
            ctx.Runtime.DealDamageToPlayer(new PlayerDamage(ctx.Resolution.Source, ctx.Controller, player, Amount));
    }
}

/// <summary>"that player loses N life" / "they lose N life".</summary>
internal sealed class EventPlayerLosesLifeEffect(int amount) : EffectComponent, IEventPlayerEffect
{
    internal int Amount { get; } = amount;
    public override string Id => $"event-player-loses:{Amount}";
    public override string Describe() => $"that player loses {Amount} life";
    public override void Resolve(EffectContext ctx)
    {
        if (EventPlayer.Of(ctx) is { } player) ctx.Runtime.LoseLife(player, Amount);
    }
}

/// <summary>"that player mills N cards".</summary>
internal sealed class EventPlayerMillsEffect(int count) : EffectComponent, IEventPlayerEffect
{
    internal int Count { get; } = count;
    public override string Id => $"event-player-mills:{Count}";
    public override string Describe() => $"that player mills {Count}";
    public override void Resolve(EffectContext ctx)
    {
        if (EventPlayer.Of(ctx) is not { } player) return;
        var cards = ctx.State.Zone(ZoneId.Of(ZoneKind.Library, player)).Order.Take(Count).ToArray();
        if (cards.Length > 0) ctx.Runtime.MillCardsTogether(player, cards);
    }
}

/// <summary>"That player discards their hand." (Nicol Bolas): the damaged opponent discards every card in hand.</summary>
internal sealed class EventPlayerDiscardHandEffect : EffectComponent, IEventPlayerEffect
{
    public override string Id => "event-player-discard-hand";
    public override string Describe() => "that player discards their hand";
    public override void Resolve(EffectContext ctx)
    {
        if (EventPlayer.Of(ctx) is not { } player) return;
        var hand = ctx.State.Zone(ZoneId.Of(ZoneKind.Hand, player)).Order.ToArray();
        if (hand.Length > 0)
        {
            ctx.Runtime.DiscardCardsTogether(hand);
            ctx.Log($"{player} discards their hand.");
        }
    }
}

/// <summary>"That player loses the game." (Vraska's emblem): the event's player is made to lose
/// the game by reducing their life total to zero, where the state-based loss applies (CR 704.5a).</summary>
internal sealed class EventPlayerLosesGameEffect : EffectComponent, IEventPlayerEffect
{
    public override string Id => "event-player-loses-game";
    public override string Describe() => "that player loses the game";
    public override void Resolve(EffectContext ctx)
    {
        if (EventPlayer.Of(ctx) is { } player
            && ctx.State.Player(player).Life is var life and > 0)
        {
            ctx.Runtime.LoseLife(player, life);
            ctx.Log($"{player} loses the game.");
        }
    }
}

/// <summary>"It gains &lt;keyword&gt; until end of turn" of a cast trigger: the cast spell (the
/// event's object) gains the keyword; the stamp rides the card onto the battlefield.</summary>
internal sealed class EventSpellGrantKeywordEffect(string keyword) : EffectComponent, IEventPlayerEffect
{
    internal string Keyword { get; } = keyword;
    public override string Id => $"event-spell-gains:{Keyword}";
    public override string Describe() => $"it gains {Keyword} until end of turn";
    public override void Resolve(EffectContext ctx)
    {
        if (ctx.Resolution.EventController is { Object: var id } && id.IsValid
            && ctx.State.Cards.TryGet(id) is { } spell
            && GrantKeywordUntilEndOfTurnEffect.TryGrant(spell, Keyword, ctx.State.TurnNumber))
            ctx.Log($"{MagicCardNames.Name(ctx, spell)} gains {Keyword} until end of turn.");
    }
}

/// <summary>"Whenever an opponent draws a card": the drawing opponent is the event's player.</summary>
internal sealed class OpponentDrewCondition : IEventPlayerCondition
{
    public bool IsMet(EffectContext context) => true;
    public string Describe() => "an opponent drew a card";
}

internal enum LifeLossWho { You, Opponent, Any }

/// <summary>"Whenever an opponent / a player loses life": whose loss; the collector passes the loser as the event's player.</summary>
internal sealed class LifeLossCondition(LifeLossWho who) : IEventPlayerCondition
{
    internal LifeLossWho Who { get; } = who;
    public bool IsMet(EffectContext context) => true;
    public string Describe() => Who == LifeLossWho.Opponent ? "an opponent lost life" : "a player lost life";
}

/// <summary>"that player draws N [additional] card(s)" (the event's player, e.g. the player whose draw step it is).</summary>
internal sealed class EventPlayerDrawEffect(int count) : EffectComponent, IEventPlayerEffect
{
    internal int Count { get; } = count;
    public override string Id => $"event-player-draw:{Count}";
    public override string Describe() => $"that player draws {Count} card(s)";
    public override void Resolve(EffectContext ctx)
    {
        if (EventPlayer.Of(ctx) is { } player) ctx.Runtime.DrawCard(player, Count);
    }
}

/// <summary>
/// "&lt;player&gt; loses half their life, rounded up" (CR 107.1a): the controller ("you lose half your life"), each opponent, or the
/// targeted player loses half of their current life total, rounded up. The event player's form is
/// <see cref="EventPlayerLosesHalfLifeEffect"/>.
/// </summary>
internal class LoseHalfLifeEffect(string whom) : EffectComponent
{
    internal const string Event = "that player", You = "you", Opponents = "each opponent", Target = "target player";
    internal string Whom { get; } = whom;
    public override string Id => "lose-half-life:" + Whom;
    public override string Describe() => Whom == You ? "you lose half your life, rounded up" : Whom + " loses half their life, rounded up";

    public override void Resolve(EffectContext ctx)
    {
        IEnumerable<PlayerId> players = Whom switch
        {
            You => [ctx.Controller],
            Event => EventPlayer.Of(ctx) is { } player ? [player] : [],
            Opponents => ctx.State.OpponentsOf(ctx.Controller).Where(opponent => !opponent.HasLost).Select(opponent => opponent.Id),
            _ => ctx.PlayerTargetOrNull(0) is { HasLost: false } target ? [target.Id] : [],
        };
        foreach (var id in players.ToArray())
        {
            var life = ctx.State.Player(id).Life;
            if (life <= 0) continue;
            ctx.Runtime.LoseLife(id, (life + 1) / 2);
        }
    }

    /// <summary>The clause for a whole lower-case instruction, or null.</summary>
    internal static LoseHalfLifeEffect? Read(string clause) => clause switch
    {
        "that player loses half their life, rounded up" => new EventPlayerLosesHalfLifeEffect(),
        "you lose half your life, rounded up" => new LoseHalfLifeEffect(You),
        "each opponent loses half their life, rounded up" => new LoseHalfLifeEffect(Opponents),
        _ => null,
    };
}

/// <summary>"that player loses half their life, rounded up": the triggering event's player.</summary>
internal sealed class EventPlayerLosesHalfLifeEffect() : LoseHalfLifeEffect(Event), IEventPlayerEffect;

/// <summary>
/// "look at target player's hand": the controller sees the cards (a private log line for that player only); nothing moves and no
/// one else learns them.
/// </summary>
internal sealed class LookAtTargetPlayerHandEffect : EffectComponent
{
    public override string Id => "look-at-target-hand";
    public override string Describe() => "look at target player's hand";

    public override void Resolve(EffectContext ctx)
    {
        if (ctx.PlayerTargetOrNull(0) is not { HasLost: false } target) return;
        var hand = ctx.State.Zone(ZoneId.Of(ZoneKind.Hand, target.Id)).Order;
        ctx.Runtime.Log($"{ctx.Controller} looks at {target.Id}'s hand: "
            + (hand.Count == 0 ? "no cards" : string.Join(", ", hand.Select(card => ctx.State.Cards.GetDefinition(card).Name))) + ".", ctx.Controller);
    }
}

/// <summary>"that player gets N poison counters" (CR 122.1f).</summary>
internal sealed class EventPlayerPoisonEffect(int amount) : EffectComponent, IEventPlayerEffect
{
    internal int Amount { get; } = amount;
    public override string Id => $"event-player-poison:{Amount}";
    public override string Describe() => $"that player gets {Amount} poison counter(s)";
    public override void Resolve(EffectContext ctx)
    {
        if (EventPlayer.Of(ctx) is { } player) PoisonDamage.Give(ctx.State, ctx.Runtime, player, Amount);
    }
}
