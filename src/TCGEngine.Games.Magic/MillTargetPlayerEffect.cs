// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>Bounded player mill, with a separately registered Trenchpost ability program.</summary>
public sealed class MillTargetPlayerEffect : EffectComponent
{
    public MillTargetPlayerEffect(int? count)
    {
        if (count is not (null or 5 or 7 or 10)) throw new ArgumentOutOfRangeException(nameof(count));
        Count = count;
    }

    internal MillTargetPlayerEffect() => CountsControlledLoci = true;

    public int? Count { get; }
    internal bool CountsControlledLoci { get; }
    public override string Id => "mill-target-player:" + (CountsControlledLoci ? "controlled-loci"
        : Count?.ToString(System.Globalization.CultureInfo.InvariantCulture) ?? "half");
    public override string Describe() => CountsControlledLoci ? "Target player mills a card for each Locus you control."
        : Count is { } count ? $"Target player mills {count} cards." : "Target player mills half their library, rounded down.";

    internal static CardInstanceId[] LibraryCards(MatchState state, PlayerId player) =>
        state.Zone(ZoneId.Of(ZoneKind.Library, player)).Order.Where(id => !state.Cards.Get(id).IsToken).ToArray();

    public override void Resolve(EffectContext ctx)
    {
        if (ctx.PlayerTargetOrNull(0) is not { } player) return;
        var library = LibraryCards(ctx.State, player.Id);
        var amount = CountsControlledLoci ? CountBattlefieldLoci.Count(ctx.State, ctx.Resolution.Controller) : Count ?? library.Length / 2;
        var cards = library.Take(amount).ToArray();
        // An ability's source may be gone by now (CR 113.7a); its controller stands in for the owner of a spell card.
        var sourceOwner = CountsControlledLoci || cards.Length < 2 ? PlayerId.None
            : ctx.State.Cards.TryGet(ctx.Resolution.Source)?.Owner ?? ctx.Resolution.Controller;
        // Place the captured group before publishing any member's zone change (CR 404.3, 701.17).
        ctx.Runtime.MillCardsTogether(player.Id, cards);
        ctx.Log($"{player.Id} mills {cards.Length} cards.");
        if (cards.Length < 2) return;
        var idForOrder = ctx.Runtime.NewDecisionId();
        if (CountsControlledLoci) ctx.Resolution.SuspendForDecision(idForOrder);
        var key = CountsControlledLoci ? TargetPlayerMillRequest.LocusKey(ctx.Resolution.Id, cards.Length)
            : TargetPlayerMillRequest.KeyFor(ctx.Resolution, sourceOwner);
        var options = cards.Select(id => TargetPlayerMillRequest.Option(id, ctx.State.Cards.GetDefinition(id).Name)).ToArray();
        ctx.Runtime.CreateDecision(new DecisionRequest(idForOrder, player.Id, DecisionKind.OrderCards,
            TargetPlayerMillRequest.Prompt(cards.Length), options, cards.Length, cards.Length, key) { RequiresOrdering = true });
    }
}
