// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>
/// "Return target spell to its owner's hand." (Failure, Reprieve, Take It Back): the spell leaves the stack without being
/// countered (a spell that can't be countered is still returned) and its card goes to its owner's hand; a copy ceases to exist.
/// </summary>
internal sealed class ReturnSpellToHandEffect : EffectComponent
{
    public override string Id => "return_target_spell_to_hand";
    public override string Describe() => "return target spell to its owner's hand";

    public override void Resolve(EffectContext context)
    {
        if (context.StackTargetOrNull(0) is not { Kind: StackItemKind.Spell, Countered: false } target) return;
        var card = context.State.Cards.TryGet(target.SourceCard);
        if (target.SourceCard.IsValid && card?.Zone != ZoneId.Stack) return;
        if (!context.State.RemoveFromStack(target.Id)) return;
        if (card is null) return;
        // CR 708.9: a face-down spell is revealed as it leaves the stack.
        card.IsFaceDown = false;
        card.Controller = card.Owner;
        context.Runtime.MoveCard(card.Id, ZoneId.Of(ZoneKind.Hand, card.Owner));
        context.Log($"Return {MagicCardNames.Name(context, card)} to its owner's hand.");
    }
}
