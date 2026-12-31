// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>
/// "Whenever you discard a card, exile that card from your graveyard." (Necropotence and its relatives): the discard
/// trigger's event object is the discarded card (MagicRules sets it as the card leaves the hand). It is exiled only if it
/// is still in its owner's graveyard and that owner is the trigger's controller ("your graveyard"); a card discarded into
/// exile by madness, or one that has left the graveyard, is not followed (CR 400.7).
/// </summary>
internal sealed class ExileDiscardedCardFromGraveyardEffect : EffectComponent
{
    internal const string Clause = "exile that card from your graveyard";

    public override string Id => "exile-discarded-card-from-graveyard";
    public override string Describe() => Clause;

    public override void Resolve(EffectContext ctx)
    {
        if (ctx.Resolution.EventController is not { Object: var id } || ctx.State.Cards.TryGet(id) is not { } card
            || card.Zone != ZoneId.Of(ZoneKind.Graveyard, ctx.Controller) || card.Owner != ctx.Controller) return;
        ctx.Runtime.MoveCard(id, ZoneId.Of(ZoneKind.Exile, card.Owner));
        ctx.Log($"{ctx.State.Cards.GetDefinition(id).Name} is exiled from the graveyard.");
    }
}

/// <summary>
/// "Exile the top card of your library face down. Put that card into your hand at the beginning of your next end step."
/// (Necropotence's activation). The card is exiled face down (no player looks at it) and tagged with its controller; at the
/// beginning of that player's end step, MagicRules moves every such card still in exile to its owner's hand
/// (<see cref="ReturnDue"/>). A card exiled during that player's end step waits for the next one, because the step's
/// beginning has passed (CR 513.1).
/// </summary>
internal sealed class ExileTopFaceDownUntilEndStepEffect : EffectComponent
{
    internal const string Sentence =
        "Exile the top card of your library face down. Put that card into your hand at the beginning of your next end step.";

    internal const string Tag = "magic.hand-at-next-end-step:";

    public override string Id => "exile-top-face-down-hand-at-next-end-step";
    public override string Describe() =>
        "exile the top card of your library face down; put that card into your hand at the beginning of your next end step";

    /// <summary>The activation body, read whole, or null for any other text.</summary>
    internal static (IReadOnlyList<ITargetSpec> Targets, IReadOnlyList<IEffect> Effects)? ReadActivation(string body) =>
        body.Trim() == Sentence ? ([], [new ExileTopFaceDownUntilEndStepEffect()]) : null;

    private static string TagFor(PlayerId player) => Tag + player.Value.ToString(System.Globalization.CultureInfo.InvariantCulture);

    public override void Resolve(EffectContext ctx)
    {
        var library = ctx.State.Zone(ZoneId.Of(ZoneKind.Library, ctx.Controller)).Order;
        if (library.Count == 0)
        {
            ctx.Log("There is no card to exile.");
            return;
        }
        var top = library[0];
        ctx.Runtime.MoveCard(top, ZoneId.Of(ZoneKind.Exile, ctx.State.Cards.Get(top).Owner));
        if (ctx.State.Cards.TryGet(top) is not { Zone.Kind: ZoneKind.Exile } exiled) return;
        exiled.IsFaceDown = true;
        exiled.Tags.Add(TagFor(ctx.Controller));
        ctx.Log("The top card of the library is exiled face down until the next end step.");
    }

    /// <summary>At the beginning of an end step: the active player's face-down cards go to their owners' hands.</summary>
    internal static void ReturnDue(MatchState state, IEffectRuntime runtime)
    {
        var due = TagFor(state.ActivePlayer);
        foreach (var card in state.Cards.All().Where(card => card.Tags.Any(tag => tag.StartsWith(Tag, StringComparison.Ordinal))).ToArray())
        {
            if (card.Zone.Kind != ZoneKind.Exile)
            {
                card.Tags.RemoveWhere(tag => tag.StartsWith(Tag, StringComparison.Ordinal));
                continue;
            }
            if (!card.Tags.Contains(due)) continue;
            card.Tags.Remove(due);
            card.IsFaceDown = false;
            runtime.MoveCard(card.Id, ZoneId.Of(ZoneKind.Hand, card.Owner));
            runtime.Log($"{card.Owner} puts a card exiled face down into their hand.");
        }
    }
}
