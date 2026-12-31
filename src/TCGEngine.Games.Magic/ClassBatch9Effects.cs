// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>"Double the number of +1/+1 counters on target creature" (Ornery Tumblewagg).</summary>
internal sealed class DoubleCountersOnTargetEffect : EffectComponent
{
    public override string Id => "double-counters-on-target";

    public override string Describe() => "double the number of +1/+1 counters on target creature";

    public override void Resolve(EffectContext context)
    {
        if (context.TargetOrNull(0) is not { Zone.Kind: ZoneKind.Battlefield } target) return;
        var count = target.CounterTotal(MagicCounters.PlusOnePlusOne);
        if (count <= 0) return;
        context.Runtime.AddCounter(target.Id, MagicCounters.PlusOnePlusOne, count);
    }
}

/// <summary>"Target Mount you control becomes saddled until end of turn" (Guidelight Matrix).</summary>
internal sealed class BecomeSaddledTargetEffect : EffectComponent
{
    public override string Id => "become-saddled-target";

    public override string Describe() => "target Mount you control becomes saddled until end of turn";

    public override void Resolve(EffectContext context)
    {
        if (context.TargetOrNull(0) is { Zone.Kind: ZoneKind.Battlefield } target)
            Saddle.MarkSaddled(context.State, context.Runtime, target.Id, []);
    }
}

/// <summary>
/// "Target Vehicle you control becomes an artifact creature until end of turn" (Guidelight Matrix,
/// Kolodin): animated with the Vehicle's printed power and toughness.
/// </summary>
internal sealed class BecomeArtifactCreatureTargetEffect : EffectComponent
{
    public override string Id => "become-artifact-creature-target";

    public override string Describe() => "target Vehicle you control becomes an artifact creature until end of turn";

    public override void Resolve(EffectContext context)
    {
        if (context.TargetOrNull(0) is not { Zone.Kind: ZoneKind.Battlefield } target) return;
        var definition = context.State.Cards.GetDefinition(target.Id);
        var animation = new SelfAnimation.Animation(definition.Stats.Power, definition.Stats.Toughness, [], [], Artifact: true, []);
        var mark = new TurnBoundEffect(animation.Kind, null, context.State.TurnNumber);
        if (!target.TurnBound.Contains(mark)) target.TurnBound.Add(mark);
        context.Log($"{definition.Name} becomes an artifact creature until end of turn.");
    }
}

/// <summary>"It becomes saddled until end of turn" for the permanent whose entry the trigger watched (Kolodin).</summary>
internal sealed class BecomeSaddledEventObjectEffect : EffectComponent
{
    public override string Id => "become-saddled-event-object";

    public override string Describe() => "it becomes saddled until end of turn";

    public override void Resolve(EffectContext context)
    {
        if (context.Resolution.EventController is { Object: var id }
            && context.State.Cards.TryGet(id) is { Zone.Kind: ZoneKind.Battlefield })
            Saddle.MarkSaddled(context.State, context.Runtime, id, []);
    }
}

/// <summary>"It becomes an artifact creature until end of turn" for the entering Vehicle (Kolodin).</summary>
internal sealed class BecomeArtifactCreatureEventObjectEffect : EffectComponent
{
    public override string Id => "become-artifact-creature-event-object";

    public override string Describe() => "it becomes an artifact creature until end of turn";

    public override void Resolve(EffectContext context)
    {
        if (context.Resolution.EventController is not { Object: var id }
            || context.State.Cards.TryGet(id) is not { Zone.Kind: ZoneKind.Battlefield } target) return;
        var definition = context.State.Cards.GetDefinition(id);
        var animation = new SelfAnimation.Animation(definition.Stats.Power, definition.Stats.Toughness, [], [], Artifact: true, []);
        var mark = new TurnBoundEffect(animation.Kind, null, context.State.TurnNumber);
        if (!target.TurnBound.Contains(mark)) target.TurnBound.Add(mark);
        context.Log($"{definition.Name} becomes an artifact creature until end of turn.");
    }
}

/// <summary>
/// "Reveal the top card of your library and put it into your hand. You lose life equal to that
/// card's mana value if Caustic Bronco isn't saddled. Otherwise, each opponent loses that much life."
/// </summary>
internal sealed class RevealTopLifeEffect : EffectComponent
{
    public override string Id => "reveal-top-life";

    public override string Describe() => "reveal the top card of your library and put it into your hand; lose life equal to its mana value if this creature isn't saddled, otherwise each opponent loses that much life";

    public override void Resolve(EffectContext context)
    {
        var library = context.State.Zone(ZoneId.Of(ZoneKind.Library, context.Controller));
        if (library.Order.Count == 0) return;
        var top = library.Order[0];
        var definition = context.State.Cards.GetDefinition(top);
        context.Runtime.Log($"{context.Controller} reveals {definition.Name}.");
        context.Runtime.MoveCard(top, ZoneId.Of(ZoneKind.Hand, context.Controller));
        var loss = (int)MagicPermanentManaValue.OfDefinition(definition);
        if (loss <= 0) return;
        if (Saddle.IsSaddled(context.State, context.Resolution.Source))
        {
            foreach (var opponent in context.State.OpponentsOf(context.Controller))
                context.Runtime.LoseLife(opponent.Id, loss);
        }
        else
            context.Runtime.LoseLife(context.Controller, loss);
    }
}
