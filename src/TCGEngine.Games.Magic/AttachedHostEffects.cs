// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>
/// Effects that act on the permanent this Aura is attached to ("that land's controller", "its controller"
/// in an enchanted-land trigger): the player is the host's controller at resolution.
/// </summary>
internal static class AttachedHost
{
    internal static PlayerId? ControllerOf(EffectContext context) =>
        context.State.Cards.TryGet(context.Resolution.Source) is { AttachedTo: { } host }
        && context.State.Cards.TryGet(host) is { } hostCard ? hostCard.Controller : null;
}

/// <summary>"~ deals N damage to that land's controller" (Psychic Venom).</summary>
internal sealed class AttachedHostDamageEffect(int amount) : EffectComponent
{
    internal int Amount { get; } = amount;
    public override string Id => $"host-damage:{Amount}";
    public override string Describe() => $"deals {Amount} damage to the enchanted land's controller";

    public override void Resolve(EffectContext context)
    {
        if (AttachedHost.ControllerOf(context) is not { } player
            || context.State.TryGetPlayer(player, out var target) && target.HasLost) return;
        context.Runtime.DealDamageToPlayer(new PlayerDamage(context.Resolution.Source, context.Controller, player, Amount));
    }
}

/// <summary>"its controller loses N life" when the enchanted land becomes tapped (Corrupted Roots, Pooling Venom).</summary>
internal sealed class AttachedHostLosesLifeEffect(int amount) : EffectComponent
{
    internal int Amount { get; } = amount;
    public override string Id => $"host-loses-life:{Amount}";
    public override string Describe() => $"its controller loses {Amount} life";

    public override void Resolve(EffectContext context)
    {
        if (AttachedHost.ControllerOf(context) is { } player)
            context.Runtime.LoseLife(player, Amount);
    }
}

/// <summary>"its controller puts the top N cards of their library into their graveyard" (Chronic Flooding).</summary>
internal sealed class AttachedHostMillEffect(int count) : EffectComponent
{
    internal int Count { get; } = count;
    public override string Id => $"host-mill:{Count}";
    public override string Describe() => $"its controller mills {Count} cards";

    public override void Resolve(EffectContext context)
    {
        if (AttachedHost.ControllerOf(context) is not { } player) return;
        var cards = context.State.Zone(ZoneId.Of(ZoneKind.Library, player)).Order.Take(Count).ToArray();
        if (cards.Length > 0) context.Runtime.MillCardsTogether(player, cards);
    }
}

/// <summary>"Destroy enchanted land." (Pooling Venom's activation): destroy the Aura's host.</summary>
internal sealed class DestroyAttachedHostEffect : EffectComponent
{
    public override string Id => "destroy-attached-host";
    public override string Describe() => "destroy enchanted land";

    public override void Resolve(EffectContext context)
    {
        if (context.State.Cards.TryGet(context.Resolution.Source) is not { AttachedTo: { } host } aura) return;
        if (context.State.Cards.TryGet(host) is not { Zone.Kind: ZoneKind.Battlefield } target) return;
        context.Runtime.DestroyPermanent(host, Describe(), true);
        context.Log($"Destroy {context.State.Cards.GetDefinition(target.Id).Name}.");
    }
}
