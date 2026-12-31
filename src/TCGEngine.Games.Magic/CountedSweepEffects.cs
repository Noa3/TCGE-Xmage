// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>"Return an instant or sorcery card at random from your graveyard to your hand" (Charmbreaker Devils).</summary>
internal sealed class ReturnRandomGraveyardEffect : EffectComponent
{
    public override string Id => "return-random-graveyard:instant-or-sorcery";
    public override string Describe() => "return an instant or sorcery card at random from your graveyard to your hand";

    public override void Resolve(EffectContext context)
    {
        var candidates = context.State.Zone(ZoneId.Of(ZoneKind.Graveyard, context.Controller)).Order
            .Where(card => context.State.Cards.GetDefinition(card) is { } def
                && (def.HasType(MagicCardTypes.Instant) || def.HasType(MagicCardTypes.Sorcery))).ToArray();
        if (candidates.Length == 0) return;
        var chosen = candidates[context.Runtime.Rng.NextUnbiasedInt(candidates.Length)];
        context.Runtime.MoveCard(chosen, ZoneId.Of(ZoneKind.Hand, context.State.Cards.Get(chosen).Owner));
        context.Log($"{context.State.Cards.GetDefinition(chosen).Name} returns to hand at random.");
    }
}

/// <summary>
/// "Draw a card for each creature you control with a +1/+1 counter on it. Those creatures gain
/// indestructible until end of turn." (Inspiring Call): one instruction over the countered creatures.
/// </summary>
internal sealed class InspiringCallEffect : EffectComponent
{
    public override string Id => "inspiring-call";
    public override string Describe() => "draw a card for each creature you control with a +1/+1 counter on it; those creatures gain indestructible until end of turn";

    public override void Resolve(EffectContext context)
    {
        var creatures = context.State.Battlefields
            .Where(card => card.Controller == context.Controller
                && MagicRules.HasCurrentType(context.State, card.Id, MagicCardTypes.Creature)
                && card.CounterTotal(MagicCounters.PlusOnePlusOne) > 0)
            .ToArray();
        if (creatures.Length == 0) return;
        context.Runtime.DrawCard(context.Controller, creatures.Length);
        foreach (var creature in creatures)
            creature.TurnBound.Add(new TurnBoundEffect(
                GrantKeywordUntilEndOfTurnEffect.KindFor(MagicKeywords.Indestructible), MagicKeywords.Indestructible, null));
        context.Log($"{creatures.Length} creature(s) draw and gain indestructible.");
    }
}
