// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>Exiles the countered spell card instead of sending it to the graveyard.</summary>
internal sealed class CounterAndExileSpellEffect : EffectComponent
{
    private static readonly CounterTargetSpellEffect Counter = new();

    public override string Id => "counter_target_spell_to_exile";
    public override string Describe() => "counter target spell and exile it instead";

    public override void Resolve(EffectContext ctx)
    {
        if (ctx.StackTargetOrNull(0) is not { Kind: StackItemKind.Spell, Countered: false } target) return;
        Counter.Resolve(ctx);
        if (!target.Countered || !ctx.State.RemoveFromStack(target.Id)) return;

        // Retiring here bypasses the default graveyard move. A cardless copy only leaves the stack.
        if (target.SourceCard.IsValid && ctx.State.Cards.TryGet(target.SourceCard) is { Zone.Kind: ZoneKind.Stack } card)
            ctx.Runtime.MoveCard(card.Id, ZoneId.Of(ZoneKind.Exile, card.Owner));
    }
}
