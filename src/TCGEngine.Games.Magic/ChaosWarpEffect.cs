// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>
/// "The owner of target permanent shuffles it into their library, then reveals the top card of their
/// library. If it's a permanent card, they put it onto the battlefield."
/// </summary>
/// <remarks>
/// <para>
/// Chaos Warp, in 15 of the 82 real decks - the most common card there that the engine could not read.
/// It is one sentence, but it is four events that have to happen in this order and none of them may
/// happen if an earlier one does not.
/// </para>
/// <para>
/// The order is the card. The target goes into the library, the library is shuffled, the top card is
/// revealed, and only a permanent is put onto the battlefield. Shuffling before the target is in
/// would shuffle a library the target is not yet part of, and revealing before shuffling would reveal
/// a card the shuffle was supposed to bury.
/// </para>
/// <para>
/// "If it's a permanent card" is read from the card's own type line, not from whether it happens to
/// be able to be a permanent: a creature that a counter has turned into a 0/0 is still a creature
/// card, and a plain card that is on the battlefield for some other card's sake is still not a
/// permanent card.
/// </para>
/// <para>
/// The revealed card is chosen by the library's own order, not by a coin toss. Chaos Warp says
/// "reveals the top card" and the top card is what the shuffle left there - which is why the shuffle
/// has to run first, and why the result is reproducible from the match seed for a replay.
/// </para>
/// </remarks>
public sealed class ChaosWarpEffect : EffectComponent
{
    public ChaosWarpEffect(int slot = 0) => Slot = slot;

    /// <summary>Which target slot holds the permanent to warp.</summary>
    public int Slot { get; }

    public override string Id => "chaos_warp";

    public override string Describe() =>
        "the owner shuffles it into their library, then reveals the top card and puts a permanent onto the battlefield";

    public override void Resolve(EffectContext ctx) => ResolveWithEntry(ctx, null);

    internal void ResolveWithEntry(EffectContext ctx, Func<CardInstance, CardInstance, bool>? offerEntry)
    {
        var permanent = ctx.TargetOrNull(Slot);

        if (permanent is null)
        {
            ctx.Log("Chaos Warp: the targeted permanent is no longer there.");
            return;
        }

        var owner = permanent.Owner;
        var library = ZoneId.Of(ZoneKind.Library, owner);
        var libraryZone = ctx.State.Zone(library);

        // Into the library first, at the bottom: "shuffles it into their library" puts it in the
        // library, and the shuffle that follows decides where it ends up. Inserting at the top would
        // be a different card, and one that could return the same permanent every time.
        // A token makes the same zone change and takes part in the shuffle. It ceases to exist
        // only when state-based actions run after this resolution (CR 111.7, 704.4).
        ctx.Runtime.MoveCard(permanent.Id, library);

        // Then the shuffle, over the library that now contains it.
        ctx.Runtime.Shuffle(library);

        var revealed = libraryZone.Order.FirstOrDefault(id => id.IsValid);

        if (!revealed.IsValid)
        {
            // A player with an empty library cannot reveal a card. Said out loud, because "the card
            // did nothing" and "there was no card" are different facts and a player watching cannot
            // tell them apart.
            ctx.Log($"Chaos Warp: {ctx.State.Player(owner).DisplayName} has no library left to reveal.");
            return;
        }

        var top = ctx.State.Cards.Get(revealed);

        // Use the actual shuffled top, not the next physical card. A token is not a card
        // and cannot move again after leaving the battlefield (CR 111.6, 111.8).
        if (top.IsToken)
        {
            ctx.Log($"Chaos Warp: {Name(ctx, top)} is on top, but a token is not a permanent card.");
            return;
        }

        if (!ctx.State.Cards.TryGetDefinition(top.DefinitionId, out var def))
        {
            ctx.Log("Chaos Warp: the revealed card is not a card the engine knows.");
            return;
        }

        if (!IsPermanentCard(def))
        {
            // Not an error. "If it's a permanent card" is half the card, and the other half is that
            // the revealed card simply stays in the library. Reading the condition as always true gave
            // a card that puts an instant onto the battlefield.
            ctx.Log($"Chaos Warp: {def.Name} is not a permanent card, so it stays in the library.");
            return;
        }

        if (offerEntry?.Invoke(permanent, top) == true || ChosenTypeWarpEntry.Offer(ctx, top) || BlackViseWarpEntry.Offer(ctx, top)) return;
        if (AuraWarpEntry.Handle(ctx, top)) return;

        ctx.Runtime.MoveCard(revealed, ZoneId.Battlefield);
        ctx.Log($"Chaos Warp: {def.Name} is revealed and put onto the battlefield.");
    }

    /// <summary>
    /// Whether a card counts as a permanent card (CR 302.6).
    /// </summary>
    /// <remarks>
    /// A card, not a permanent: Artifact, Battle, Creature, Enchantment, Land and Planeswalker. The
    /// word "card" is in the printed text for a reason - a creature that is on the battlefield is
    /// still a creature card whether or not anything has changed it, and a card that is not a
    /// permanent is never a permanent card however it got onto the battlefield.
    /// </remarks>
    private static bool IsPermanentCard(CardDefinition def) =>
        def.HasType(MagicCardTypes.Artifact)
        || def.HasType(MagicCardTypes.Creature)
        || def.HasType(MagicCardTypes.Enchantment)
        || def.HasType(MagicCardTypes.Land)
        || def.HasType(MagicCardTypes.Planeswalker)
        || def.HasType("Battle");

    private static string Name(EffectContext ctx, CardInstance card) =>
        ctx.State.Cards.TryGetDefinition(card.DefinitionId, out var def) ? def.Name : card.DefinitionId;
}
