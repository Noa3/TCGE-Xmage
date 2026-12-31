// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>"Untap it and all Samurai you control." (Godo): untaps the source, then untaps each
/// controlled creature with the named subtype through the ordinary replacement-aware runtime.</summary>
internal sealed class UntapSourceAndControlledSubtypeCreaturesEffect(string subtype) : EffectComponent
{
    internal string Subtype { get; } = subtype;

    public override string Id => $"untap-source-and-controlled-{Subtype.ToLowerInvariant()}-creatures";
    public override string Describe() => $"untap it and all {Subtype} you control";

    public override void Resolve(EffectContext ctx)
    {
        var source = ctx.Resolution.Source;
        if (source.IsValid)
            ctx.Runtime.Untap(source);
        var recipients = ctx.State.Battlefields.Where(card => card.Controller == ctx.Controller
            && MagicRules.HasCurrentType(ctx.State, card.Id, MagicCardTypes.Creature)
            && MagicRules.HasCurrentSubtype(ctx.State, card.Id, Subtype))
            .Select(card => card.Id).ToArray();
        foreach (var id in recipients)
            ctx.Runtime.Untap(id);
    }
}
