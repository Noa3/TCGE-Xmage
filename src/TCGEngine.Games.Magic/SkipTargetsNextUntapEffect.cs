// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>A battlefield object skips its current controller's next turn-based untap.</summary>
internal sealed class SkipTargetsNextUntapEffect : EffectComponent
{
    internal const string Kind = "magic.skip-controllers-next-untap";
    public override string Id => Kind;
    public override string Describe() => "the target doesn't untap during its controller's next untap step";

    public override void Resolve(EffectContext context)
    {
        if (context.TargetOrNull(0) is not { Zone.Kind: ZoneKind.Battlefield } target) return;
        // Multiple restrictions before that step all expire at the same step, even if no untap is attempted.
        var mark = new TurnBoundEffect(Kind, null, null);
        if (!target.TurnBound.Contains(mark)) target.TurnBound.Add(mark);
    }

    internal static bool Consume(CardInstance card) => card.TurnBound.RemoveAll(effect => effect.Kind == Kind) != 0;
}

/// <summary>"Whenever ~ attacks, it doesn't untap during its controller's next untap step." (Lead Golem, Apes of Rath).</summary>
internal sealed class SkipSourceNextUntapEffect : EffectComponent
{
    public override string Id => "magic.skip-source-next-untap";
    public override string Describe() => "this creature doesn't untap during its controller's next untap step";

    public override void Resolve(EffectContext context)
    {
        if (context.State.Cards.TryGet(context.Resolution.Source) is not { Zone.Kind: ZoneKind.Battlefield } source) return;
        var mark = new TurnBoundEffect(SkipTargetsNextUntapEffect.Kind, null, null);
        if (!source.TurnBound.Contains(mark)) source.TurnBound.Add(mark);
    }
}
