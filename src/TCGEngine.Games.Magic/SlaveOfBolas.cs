// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>"Sacrifice it at the beginning of the next end step." (Slave of Bolas): tags the
/// resolved target; the tag is collected at the next end step's beginning like Blitz's
/// sacrifice (CollectStepTriggers), and dropped if the permanent leaves some other way.</summary>
internal sealed class ScheduleSacrificeAtEndStepEffect : EffectComponent
{
    public override string Id => "schedule-sacrifice-at-end-step";
    public override string Describe() => "sacrifice it at the beginning of the next end step";

    public override void Resolve(EffectContext context)
    {
        if (context.TargetOrNull(0) is not { Zone.Kind: ZoneKind.Battlefield } target) return;
        target.Tags.Add(SlaveSacrifice.Tag);
        context.Log($"{MagicCardNames.Name(context, target)} will be sacrificed at the beginning of the next end step.");
    }
}

/// <summary>The next-end-step sacrifice for Slave of Bolas's stolen creature.</summary>
internal static class SlaveSacrifice
{
    internal const string Tag = "magic.slave-sacrifice";

    internal static void SacrificeDue(MatchState state, IEffectRuntime runtime)
    {
        foreach (var card in state.Cards.All().Where(card => card.Tags.Contains(Tag) && card.Zone.Kind != ZoneKind.Battlefield))
            card.Tags.Remove(Tag);
        var due = state.Battlefields.Where(card => card.Tags.Contains(Tag)).Select(card => card.Id).ToArray();
        foreach (var id in due)
            if (state.Cards.TryGet(id) is { } card) card.Tags.Remove(Tag);
        if (due.Length > 0) Sacrifices.Together(runtime, due);
    }
}
