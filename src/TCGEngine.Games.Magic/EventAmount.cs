// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using System.Globalization;
using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>
/// An effect that uses the amount of the event that triggered it: "that much life", "that many cards" (CR 608.2h). The
/// amount is captured when the trigger fires, kept on the waiting trigger, and carried on the stack as the resolution's single
/// chosen mode "amount:N", so a snapshot restores it with the trigger.
/// </summary>
internal interface IEventAmountEffect;

internal static class EventAmount
{
    private const string Prefix = "amount:";

    /// <summary>Trigger events that report an amount.</summary>
    internal static bool Supplied(TriggerType trigger) => trigger is TriggerType.OnLifeGained or TriggerType.OnLifeLost or TriggerType.OnDealtDamageToPlayer
        or TriggerType.OnDealsDamage or TriggerType.OnIsDealtDamage
        // A creature's own combat hit (MagicRules.CollectOwnCombatHit) carries the damage it dealt.
        or TriggerType.OnCombatDamageDealt
        // Rings of Brighthearth: the activation collector carries the activated resolution's id.
        or TriggerType.OnAbilityActivated;

    internal static bool Uses(ICardAbility ability) => ability.Effects.Any(effect => effect is IEventAmountEffect
        || effect is OptionalPaymentEffect { CapAtEventAmount: true }
        || effect is OptionalPaymentEffect payment && payment.Inner.Any(inner => inner is IEventAmountEffect)
        || effect is OptionalTriggerEffect optional && optional.Inner.Any(inner => inner is IEventAmountEffect));

    /// <summary>The waiting trigger with the event's amount when its ability uses one.</summary>
    internal static TriggerEngine.Pending With(TriggerEngine.Pending pending, long amount) =>
        Uses(pending.Ability) ? pending with { EventAmount = (int)Math.Clamp(amount, 0, int.MaxValue) } : pending;

    internal static IReadOnlyList<string> Modes(int amount) => [Prefix + amount.ToString(CultureInfo.InvariantCulture)];

    internal static bool IsValid(IReadOnlyList<string>? modes) => modes is [var mode] && Parse(mode) is not null;

    internal static int Of(AbilityResolution resolution) => resolution.ChosenModes is [var mode] && Parse(mode) is { } amount ? amount : 0;

    private static int? Parse(string mode) =>
        mode.StartsWith(Prefix, StringComparison.Ordinal)
        && int.TryParse(mode.AsSpan(Prefix.Length), NumberStyles.None, CultureInfo.InvariantCulture, out var amount) ? amount : null;
}

/// <summary>"you gain that much life".</summary>
internal sealed class GainEventAmountLifeEffect : EffectComponent, IEventAmountEffect
{
    public override string Id => "event-amount:gain-life";
    public override string Describe() => "you gain that much life";
    public override void Resolve(EffectContext ctx)
    {
        if (EventAmount.Of(ctx.Resolution) is > 0 and var amount) ctx.Runtime.GainLife(ctx.Controller, amount);
    }
}

/// <summary>"draw that many cards".</summary>
internal sealed class DrawEventAmountEffect : EffectComponent, IEventAmountEffect
{
    public override string Id => "event-amount:draw";
    public override string Describe() => "draw that many cards";
    public override void Resolve(EffectContext ctx)
    {
        if (EventAmount.Of(ctx.Resolution) is > 0 and var amount) ctx.Runtime.DrawCard(ctx.Controller, amount);
    }
}

/// <summary>"that player draws that many cards" (event amount, event player).</summary>
internal sealed class EventPlayerDrawEventAmountEffect : EffectComponent, IEventAmountEffect, IEventPlayerEffect
{
    public override string Id => "event-amount:that-player-draw";
    public override string Describe() => "that player draws that many cards";
    public override void Resolve(EffectContext ctx)
    {
        if (EventPlayer.Of(ctx) is not { } player) return;
        if (EventAmount.Of(ctx.Resolution) is > 0 and var amount) ctx.Runtime.DrawCard(player, amount);
    }
}

/// <summary>"create that many Treasure tokens" (event amount).</summary>
internal sealed class EventAmountCreateTreasureTokensEffect : EffectComponent, IEventAmountEffect, IDeclaresCardDependency
{
    public override string Id => "event-amount:create-treasure-tokens";
    public override string Describe() => "create that many Treasure tokens";
    public IEnumerable<string> DefinitionIds { get { yield return TreasureSpellRecipe.Treasure.DefinitionId; } }
    public override void Resolve(EffectContext ctx)
    {
        var count = EventAmount.Of(ctx.Resolution);
        if (count <= 0) return;
        new CreateTokenEffect(TreasureSpellRecipe.Treasure.DefinitionId, count).Resolve(ctx);
    }
}

/// <summary>"investigate that many times" (event amount): create that many Clue tokens.</summary>
internal sealed class EventAmountInvestigateEffect : EffectComponent, IEventAmountEffect, IDeclaresCardDependency
{
    public override string Id => "event-amount:investigate";
    public override string Describe() => "investigate that many times";
    public IEnumerable<string> DefinitionIds { get { yield return InvestigateRecipe.Clue.DefinitionId; } }
    public override void Resolve(EffectContext ctx)
    {
        var count = EventAmount.Of(ctx.Resolution);
        if (count <= 0) return;
        new CreateTokenEffect(InvestigateRecipe.Clue.DefinitionId, count).Resolve(ctx);
    }
}

/// <summary>"put that many +1/+1 counters on it / that creature" for the event's creature (Necropolis Regent).</summary>
internal sealed class EventObjectEventAmountCountersEffect : EffectComponent, IEventAmountEffect
{
    public override string Id => "event-amount:event-object-counters";
    public override string Describe() => "put that many +1/+1 counters on that creature";
    public override void Resolve(EffectContext ctx)
    {
        if (EventAmount.Of(ctx.Resolution) is > 0 and var amount
            && ctx.Resolution.EventController is { Object: var id }
            && ctx.State.Cards.TryGet(id) is { Zone.Kind: ZoneKind.Battlefield })
            ctx.Runtime.AddCounter(id, MagicCounters.PlusOnePlusOne, amount);
    }
}

/// <summary>"put that many +1/+1 counters on ~".</summary>
internal sealed class SourceEventAmountCountersEffect : EffectComponent, IEventAmountEffect
{
    public override string Id => "event-amount:source-counters";
    public override string Describe() => "put that many +1/+1 counters on this permanent";
    public override void Resolve(EffectContext ctx)
    {
        if (EventAmount.Of(ctx.Resolution) is > 0 and var amount
            && ctx.State.Cards.TryGet(ctx.Resolution.Source) is { Zone.Kind: ZoneKind.Battlefield } source)
            ctx.Runtime.AddCounter(source.Id, MagicCounters.PlusOnePlusOne, amount);
    }
}

/// <summary>"it deals that much damage to any target / target player / target opponent".</summary>
internal sealed class EventAmountDamageEffect : EffectComponent, IEventAmountEffect
{
    public override string Id => "event-amount:damage";
    public override string Describe() => "it deals that much damage";
    public override void Resolve(EffectContext ctx)
    {
        if (EventAmount.Of(ctx.Resolution) is not (> 0 and var amount)) return;
        if (ctx.PlayerTargetOrNull(0) is { } player)
        {
            ctx.Runtime.DealDamageToPlayer(new PlayerDamage(ctx.Resolution.Source, ctx.Controller, player.Id, amount));
            return;
        }
        if (ctx.TargetOrNull(0) is { Zone.Kind: ZoneKind.Battlefield } target)
            MagicRules.DealSourceDamageToPermanent(ctx.State, ctx.Runtime, ctx.Resolution.Source, target.Id, amount, Describe());
    }
}

/// <summary>"it deals that much damage to you" (Jackal Pup, Shinka Gatekeeper).</summary>
internal sealed class EventAmountDamageToControllerEffect : EffectComponent, IEventAmountEffect
{
    public override string Id => "event-amount:damage-self";
    public override string Describe() => "it deals that much damage to you";
    public override void Resolve(EffectContext ctx)
    {
        if (EventAmount.Of(ctx.Resolution) is > 0 and var amount)
            ctx.Runtime.DealDamageToPlayer(new PlayerDamage(ctx.Resolution.Source, ctx.Controller, ctx.Controller, amount));
    }
}

/// <summary>"target player/opponent loses that much life".</summary>
internal sealed class TargetLosesEventAmountLifeEffect : EffectComponent, IEventAmountEffect
{
    public override string Id => "event-amount:target-loses-life";
    public override string Describe() => "target player loses that much life";
    public override void Resolve(EffectContext ctx)
    {
        if (EventAmount.Of(ctx.Resolution) is > 0 and var amount && ctx.PlayerTargetOrNull(0) is { } player)
            ctx.Runtime.LoseLife(player.Id, amount);
    }
}
