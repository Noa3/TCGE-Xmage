// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>
/// "Destroy that creature at the beginning of the next end step" (Stone Giant): the target is tagged on
/// resolution and destroyed by the end-step sweep (the Blitz pattern in CollectStepTriggers).
/// </summary>
internal sealed class DelayedDestroyTargetEffect : EffectComponent
{
    internal const string Tag = "magic.delayed-destroy-target";

    public override string Id => "delayed-destroy-target";
    public override string Describe() => "destroy that creature at the beginning of the next end step";

    public override void Resolve(EffectContext context)
    {
        if (context.TargetOrNull(0) is not { } target) return;
        if (context.State.Cards.TryGet(target.Id) is not { Zone.Kind: ZoneKind.Battlefield } card) return;
        card.Tags.Add(Tag);
        context.Log($"{context.State.Cards.GetDefinition(card.Id).Name} will be destroyed at the beginning of the next end step.");
    }

    internal static void DestroyDue(MatchState state, IEffectRuntime runtime)
    {
        foreach (var card in state.Cards.All().Where(card => card.Tags.Contains(Tag) && card.Zone.Kind != ZoneKind.Battlefield))
            card.Tags.Remove(Tag);
        foreach (var card in state.Battlefields.Where(card => card.Tags.Contains(Tag)).ToArray())
        {
            card.Tags.Remove(Tag);
            runtime.DestroyPermanent(card.Id, "destroy target creature", true);
        }
    }
}
