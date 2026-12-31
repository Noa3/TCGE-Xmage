// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>Exiles one permanent, with life changes based on its last battlefield information.</summary>
internal sealed class ExileWithLifeEffect(IDynamicValue lifeGain, int controllerLoss = 0) : EffectComponent
{
    public override string Id => $"exile_with_life:{controllerLoss}:{lifeGain.Describe()}";

    public override string Describe()
    {
        var gain = lifeGain is StaticValue fixedGain ? $"gain {fixedGain.Value} life" : $"gain life equal to {lifeGain.Describe()}";
        return controllerLoss == 0 ? $"exile target; {gain}"
            : $"exile target; its controller loses {controllerLoss} life and you {gain}";
    }

    public override void Resolve(EffectContext ctx)
    {
        if (ctx.TargetOrNull(0) is not { Zone.Kind: ZoneKind.Battlefield } target) return;

        // CR 608.2h / 400.7: the exile object is not the old permanent. Snapshot only the facts
        // these instructions need, before moving the card clears its battlefield characteristics.
        var controller = target.Controller;
        var gain = lifeGain.Amount(ctx.State, ctx.Resolution);
        ctx.Runtime.ExileCardsTogether([target.Id]);
        if (controllerLoss > 0) ctx.Runtime.LoseLife(controller, controllerLoss);
        // A negative value does not turn a life gain instruction into a loss (CR 107.1b).
        if (gain > 0) ctx.Runtime.GainLife(ctx.Controller, gain);
    }

    internal sealed class TargetCounterCount : IDynamicValue
    {
        public int Amount(MatchState state, AbilityResolution resolution) =>
            resolution.Targets is [var id] && state.Cards.TryGet(id) is { } target
                ? (int)Math.Min(int.MaxValue, target.Counters.Where(c => c.Amount > 0).Sum(c => (long)c.Amount))
                : 0;

        public string Describe() => "its counter count";
    }
}
