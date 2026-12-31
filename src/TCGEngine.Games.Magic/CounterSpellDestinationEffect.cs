// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

internal sealed class CounterSpellDestinationEffect(bool toHand = false) : EffectComponent
{
    private static readonly CounterTargetSpellEffect Counter = new();

    internal bool ToHand { get; } = toHand;
    public override string Id => ToHand ? "counter_target_spell_to_hand" : "counter_target_spell_to_library_top";
    public override string Describe() => ToHand ? "counter target spell and return it to its owner's hand instead"
        : "counter target spell and put it on top of its owner's library instead";

    public override void Resolve(EffectContext context) => Resolve(context, commandZone: false);

    internal void Resolve(EffectContext context, bool commandZone)
    {
        if (context.StackTargetOrNull(0) is not { Kind: StackItemKind.Spell, Countered: false } target) return;
        var card = context.State.Cards.TryGet(target.SourceCard);
        if (target.SourceCard.IsValid && card?.Zone != ZoneId.Stack) return;
        Counter.Resolve(context);
        if (!target.Countered || !context.State.RemoveFromStack(target.Id)) return;
        // A cardless spell copy has no physical card to put in the library.
        if (card is null) return;
        // CR 708.9: a face-down spell is revealed as it leaves the stack. The zone change emits its name.
        card.IsFaceDown = false;
        card.Controller = card.Owner;
        if (commandZone) context.Runtime.MoveCard(card.Id, ZoneId.Of(ZoneKind.CommandZone, card.Owner));
        else if (ToHand) context.Runtime.MoveCard(card.Id, ZoneId.Of(ZoneKind.Hand, card.Owner));
        else context.Runtime.MoveCardToLibraryTop(card.Id, card.Owner);
    }
}

/// <summary>"Put target spell or nonland permanent into its owner's library second from the top"
/// (Commit): a targeted spell leaves the stack without resolving (and without being countered);
/// either way the card lands second from the top of its owner's library.</summary>
internal sealed class PutSecondFromTopOfLibraryEffect : EffectComponent
{
    public override string Id => "put_second_from_top_of_library";
    public override string Describe() => "put target spell or nonland permanent into its owner's library second from the top";

    public override void Resolve(EffectContext context)
    {
        CardInstance? card;
        if (context.StackTargetOrNull(0) is { Kind: StackItemKind.Spell, Countered: false } entry)
        {
            card = context.State.Cards.TryGet(entry.SourceCard);
            if (entry.SourceCard.IsValid && card?.Zone != ZoneId.Stack) return;
            if (!context.State.RemoveFromStack(entry.Id)) return;
            if (card is null) return;
        }
        else if (context.TargetOrNull(0) is { Zone.Kind: ZoneKind.Battlefield } target)
        {
            card = target;
        }
        else return;
        // A face-down spell is revealed as it leaves the stack; a permanent keeps its controller record straight.
        card.IsFaceDown = false;
        card.Controller = card.Owner;
        var previousTop = context.State.Zone(ZoneId.Of(ZoneKind.Library, card.Owner)).Order.FirstOrDefault();
        context.Runtime.MoveCardToLibraryTop(card.Id, card.Owner);
        if (previousTop.IsValid && previousTop != card.Id)
            context.Runtime.MoveCardToLibraryTop(previousTop, card.Owner);
        context.Log($"{card.Owner} puts {context.State.Cards.GetDefinition(card.Id).Name} second from the top of their library.");
    }
}
