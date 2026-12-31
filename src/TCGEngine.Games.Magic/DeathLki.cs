// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using System.Globalization;
using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>
/// Last-known power/toughness of the creature a death trigger observed (CR 603.10a, 608.2h). The values are captured
/// when the creature leaves the battlefield and carried in the resolution's chosen modes, so a waiting trigger or a
/// stacked trigger keeps them across snapshot restore and after the card's modifiers have been retired.
/// </summary>
internal static class DeathLki
{
    private const string PowerPrefix = "death-power:";
    private const string ToughnessPrefix = "death-toughness:";

    internal static bool Uses(ICardAbility ability) => ability.Effects.Any(EffectUses);

    private static bool EffectUses(IEffect effect) => effect switch
    {
        ChangeLifeEffect { Value: DeathObjectPower or DeathObjectToughness } => true,
        DrawCardsEffect { Value: DeathObjectPower or DeathObjectToughness } => true,
        LoseLifeTargetPlayerEffect { Value: DeathObjectPower or DeathObjectToughness } => true,
        EventPlayerLosesLifeByValueEffect { Value: DeathObjectPower or DeathObjectToughness } => true,
        DamageTargetEffect { Amount: DeathObjectPower or DeathObjectToughness } => true,
        DeathObjectDamageTargetEffect { Amount: DeathObjectPower or DeathObjectToughness } => true,
        DeathObjectDamageEachOpponentEffect { Amount: DeathObjectPower or DeathObjectToughness } => true,
        DeathObjectDamageEachPlayerEffect { Amount: DeathObjectPower or DeathObjectToughness } => true,
        OptionalTriggerEffect optional => optional.Inner.Any(EffectUses),
        OptionalPaymentEffect payment => payment.Inner.Any(EffectUses),
        CompositeEffect composite => composite.Effects.Any(EffectUses),
        TargetedBody targeted => targeted.Effects.Any(EffectUses),
        _ => false,
    };

    internal static IReadOnlyList<string> Modes(int power, int toughness) =>
    [
        PowerPrefix + Math.Max(0, power).ToString(CultureInfo.InvariantCulture),
        ToughnessPrefix + Math.Max(0, toughness).ToString(CultureInfo.InvariantCulture),
    ];

    internal static bool IsValid(IReadOnlyList<string>? modes) =>
        TryRead(modes, out var power, out var toughness) && power >= 0 && toughness >= 0;

    internal static bool TryRead(IReadOnlyList<string>? modes, out int power, out int toughness)
    {
        power = toughness = 0;
        if (modes is not [var powerMode, var toughnessMode]) return false;
        if (!powerMode.StartsWith(PowerPrefix, StringComparison.Ordinal)
            || !toughnessMode.StartsWith(ToughnessPrefix, StringComparison.Ordinal)
            || !int.TryParse(powerMode.AsSpan(PowerPrefix.Length), NumberStyles.None, CultureInfo.InvariantCulture, out power)
            || !int.TryParse(toughnessMode.AsSpan(ToughnessPrefix.Length), NumberStyles.None, CultureInfo.InvariantCulture, out toughness))
            return false;
        return powerMode == PowerPrefix + power.ToString(CultureInfo.InvariantCulture)
            && toughnessMode == ToughnessPrefix + toughness.ToString(CultureInfo.InvariantCulture);
    }

    internal static int Power(AbilityResolution resolution) =>
        TryRead(resolution.ChosenModes, out var power, out _) ? power : 0;

    internal static int Toughness(AbilityResolution resolution) =>
        TryRead(resolution.ChosenModes, out _, out var toughness) ? toughness : 0;

    internal static IDynamicValue Stat(string stat) =>
        stat == "power" ? new DeathObjectPower() : new DeathObjectToughness();
}

/// <summary>"its power" of the creature that died (last-known information).</summary>
internal sealed record DeathObjectPower : IDynamicValue
{
    public int Amount(MatchState state, AbilityResolution resolution) => Math.Max(0, DeathLki.Power(resolution));
    public string Describe() => "its power";
}

/// <summary>"its toughness" of the creature that died (last-known information).</summary>
internal sealed record DeathObjectToughness : IDynamicValue
{
    public int Amount(MatchState state, AbilityResolution resolution) => Math.Max(0, DeathLki.Toughness(resolution));
    public string Describe() => "its toughness";
}

/// <summary>"its controller loses life equal to its power/toughness" (Death Watch, Banewasp Affliction).</summary>
internal sealed class EventPlayerLosesLifeByValueEffect(IDynamicValue value) : EffectComponent, IEventPlayerEffect
{
    internal IDynamicValue Value { get; } = value;
    public override string Id => $"event-player-loses-value:{Value.Describe()}";
    public override string Describe() => $"that player loses life equal to {Value.Describe()}";

    public override void Resolve(EffectContext ctx)
    {
        if (EventPlayer.Of(ctx) is not { } player) return;
        var amount = Math.Max(0, Value.Amount(ctx.State, ctx.Resolution));
        if (amount > 0) ctx.Runtime.LoseLife(player, amount);
    }
}

/// <summary>"it deals damage equal to its power to target player/planeswalker" where "it" is the dying creature.</summary>
internal sealed class DeathObjectDamageTargetEffect(IDynamicValue amount) : EffectComponent
{
    internal IDynamicValue Amount { get; } = amount;
    public override string Id => $"event-object-damage-target:{Amount.Describe()}";
    public override string Describe() => $"that creature deals damage equal to {Amount.Describe()} to the target";

    public override void Resolve(EffectContext ctx)
    {
        var amount = Math.Max(0, Amount.Amount(ctx.State, ctx.Resolution));
        if (amount <= 0) return;
        var source = ctx.Resolution.EventController?.Object is { IsValid: true } id ? id : ctx.Resolution.Source;
        var controller = ctx.Resolution.EventController?.Player is { IsValid: true } owner ? owner : ctx.Controller;
        if (ctx.PlayerTargetOrNull(0) is { HasLost: false } player)
        {
            ctx.Runtime.DealDamageToPlayer(new PlayerDamage(source, controller, player.Id, amount));
            return;
        }
        if (ctx.TargetOrNull(0) is { Zone.Kind: ZoneKind.Battlefield } target)
            MagicRules.DealSourceDamageToPermanent(ctx.State, ctx.Runtime, source, target.Id, amount, Describe());
    }
}

/// <summary>"it deals damage equal to its power to each opponent" where "it" is the dying creature.</summary>
internal sealed class DeathObjectDamageEachOpponentEffect(IDynamicValue amount) : EffectComponent
{
    internal IDynamicValue Amount { get; } = amount;
    public override string Id => $"event-object-damage-each-opponent:{Amount.Describe()}";
    public override string Describe() => $"that creature deals damage equal to {Amount.Describe()} to each opponent";

    public override void Resolve(EffectContext ctx)
    {
        var amount = Math.Max(0, Amount.Amount(ctx.State, ctx.Resolution));
        if (amount <= 0) return;
        var source = ctx.Resolution.EventController?.Object is { IsValid: true } id ? id : ctx.Resolution.Source;
        var controller = ctx.Resolution.EventController?.Player is { IsValid: true } owner ? owner : ctx.Controller;
        foreach (var opponent in ctx.State.OpponentsOf(controller).Where(player => !player.HasLost).Select(player => player.Id).ToArray())
            ctx.Runtime.DealDamageToPlayer(new PlayerDamage(source, controller, opponent, amount));
    }
}

/// <summary>"it deals damage equal to its power to each player" where "it" is the dying creature.</summary>
internal sealed class DeathObjectDamageEachPlayerEffect(IDynamicValue amount) : EffectComponent
{
    internal IDynamicValue Amount { get; } = amount;
    public override string Id => $"event-object-damage-each-player:{Amount.Describe()}";
    public override string Describe() => $"that creature deals damage equal to {Amount.Describe()} to each player";

    public override void Resolve(EffectContext ctx)
    {
        var amount = Math.Max(0, Amount.Amount(ctx.State, ctx.Resolution));
        if (amount <= 0) return;
        var source = ctx.Resolution.EventController?.Object is { IsValid: true } id ? id : ctx.Resolution.Source;
        var controller = ctx.Resolution.EventController?.Player is { IsValid: true } owner ? owner : ctx.Controller;
        foreach (var player in ctx.State.Players.Where(player => !player.HasLost).Select(player => player.Id).ToArray())
            ctx.Runtime.DealDamageToPlayer(new PlayerDamage(source, controller, player, amount));
    }
}
