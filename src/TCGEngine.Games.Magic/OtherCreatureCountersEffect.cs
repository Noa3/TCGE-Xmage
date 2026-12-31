// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>Put one +1/+1 counter on each other creature the ability's controller now controls.</summary>
internal sealed class OtherCreatureCountersEffect(bool excludeOriginal = true) : EffectComponent
{
    public bool ExcludeOriginal { get; } = excludeOriginal;
    public override string Id => "counter-other-creatures";
    public override string Describe() => "put a +1/+1 counter on each other creature you control";

    public override void Resolve(EffectContext context)
    {
        var recipients = context.State.Battlefields.Where(card => card.Controller == context.Controller
            && (!ExcludeOriginal || card.Id != context.Resolution.Source)
            && MagicRules.HasCurrentType(context.State, card.Id, MagicCardTypes.Creature))
            .Select(card => card.Id).ToArray();
        foreach (var recipient in recipients)
            context.Runtime.AddCounter(recipient, MagicCounters.PlusOnePlusOne, 1);
    }
}
