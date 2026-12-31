// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>
/// "When ~ enters [the battlefield], sacrifice it unless {U} was spent to cast it." (Azorius Herald,
/// Plaxmanta, Patagia Viper, ...): the entry trigger reads the cast colours preserved on the
/// permanent by <see cref="SpentManaEntry.Apply"/>; a permanent that was not cast with that colour
/// (including one put onto the battlefield without being cast) is sacrificed.
/// </summary>
internal sealed class SacrificeUnlessCastColorEffect(string color) : EffectComponent
{
    internal string Color { get; } = color;

    public override string Id => $"sacrifice-unless-cast-color:{Color}";
    public override string Describe() => $"sacrifice it unless {{{Color}}} was spent to cast it";

    public override void Resolve(EffectContext context)
    {
        if (context.State.Cards.TryGet(context.Resolution.Source) is not { Zone.Kind: ZoneKind.Battlefield } source) return;
        if (SpentManaEntry.RecordedArrivalColors(source).Contains(Color, StringComparison.Ordinal)) return;
        Sacrifices.One(context.Runtime, source.Id);
    }
}

/// <summary>
/// "if at least N mana was spent to cast it" on a spell-cast trigger (Prompto Argentum, Sahagin,
/// The Prima Vista, ...): checks the mana recorded on the cast spell named by the event.
/// </summary>
internal sealed record CastSpentManaAtLeastCondition(int Threshold) : IEventAwareCondition
{
    public bool IsMet(EffectContext context) => false;
    public string Describe() => $"at least {Threshold} mana was spent to cast it";

    public bool IsMetFor(EffectContext context, IReadOnlyList<CardInstanceId> spells) =>
        spells is [var spell, ..] && context.State.Cards.TryGet(spell) is { } cast
        && SpentManaEntry.SpentManaOf(cast) >= Threshold;
}

/// <summary>"for each mana from a Treasure spent to cast it" (Marut): the treasure-mana count recorded at payment.</summary>
internal sealed record ArrivalTreasureSpentValue : IDynamicValue
{
    public int Amount(MatchState state, AbilityResolution resolution) =>
        state.Cards.TryGet(resolution.Source) is { } source ? SpentManaEntry.RecordedArrivalTreasureSpent(source) : 0;

    public string Describe() => "each mana from a Treasure spent to cast it";
}

/// <summary>
/// "Return target creature card from your graveyard to the battlefield. If {G} was spent to cast it,
/// that creature enters with an additional +1/+1 counter on it." (Vigor Mortis): the counter is an
/// entry replacement, so the creature must enter with it already on it rather than receive it after.
/// </summary>
internal sealed class ReturnGraveyardCreatureWithConditionalCounterEffect(Func<CardInstance, bool> holds) : EffectComponent
{
    public override string Id => "returnGraveyardCreatureToBattlefield:conditional-counter";
    public override string Describe() =>
        "return target creature card from your graveyard to the battlefield; if the cast condition holds it enters with an additional +1/+1 counter";

    public override void Resolve(EffectContext ctx)
    {
        var target = ctx.TargetOrNull(0);
        if (target is null || target.Zone != ZoneId.Of(ZoneKind.Graveyard, ctx.Controller)
            || !ctx.State.Cards.GetDefinition(target.Id).HasType(MagicCardTypes.Creature)) return;
        var withCounter = ctx.State.Cards.TryGet(ctx.Resolution.Source) is { } source && holds(source);
        if (withCounter)
            ctx.Runtime.MoveCardToBattlefieldWithCounters(target.Id, [(MagicCounters.PlusOnePlusOne, 1)]);
        else
            ctx.Runtime.MoveCard(target.Id, ZoneId.Battlefield);
        ctx.Log($"Return {MagicCardNames.Name(ctx, target)} to the battlefield{(withCounter ? " with a +1/+1 counter" : "")}.");
    }
}

/// <summary>
/// "The Prima Vista becomes an artifact creature until end of turn." An artifact without printed
/// creature stats keeps its printed power and toughness (the Vehicle's 5/3), the same animation
/// the Vehicle-target and entering-Vehicle effects stamp.
/// </summary>
internal sealed class BecomeArtifactCreatureSelfEffect : EffectComponent
{
    public override string Id => "become-artifact-creature-self";
    public override string Describe() => "this permanent becomes an artifact creature until end of turn";

    public override void Resolve(EffectContext context)
    {
        if (context.State.Cards.TryGet(context.Resolution.Source) is not { Zone.Kind: ZoneKind.Battlefield } source) return;
        var definition = context.State.Cards.GetDefinition(source.Id);
        var animation = new SelfAnimation.Animation(definition.Stats.Power, definition.Stats.Toughness, [], [], Artifact: true, []);
        var mark = new TurnBoundEffect(animation.Kind, null, context.State.TurnNumber);
        if (!source.TurnBound.Contains(mark)) source.TurnBound.Add(mark);
        context.Log($"{definition.Name} becomes an artifact creature until end of turn.");
    }
}
