// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using System.Text.RegularExpressions;
using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>
/// "When enchanted creature dies, return that card to the battlefield under your control." / "... return it to the battlefield
/// tapped under its owner's control." / "... return that card to its owner's hand.": the dead creature's card, now in its owner's
/// graveyard (the death watcher's event object), moved on. A card that has left the graveyard is a new object: nothing happens
/// (CR 400.7).
/// </summary>
internal static partial class DiedCardMove
{
    [GeneratedRegex(@"\Areturn (?:that card|it) to (?:(?<hand>its owner's hand)|the battlefield(?<tapped> tapped)? under (?<who>your|its owner's) control(?<counter> with a \+1/\+1 counter on it)?)\.\z",
        RegexOptions.CultureInvariant)]
    private static partial Regex Body();

    internal static DiedCardMoveEffect? Read(string body) =>
        Body().Match(body.Trim()) is { Success: true } match
            ? new DiedCardMoveEffect(match.Groups["hand"].Success, match.Groups["tapped"].Success, match.Groups["who"].Value == "your",
                match.Groups["counter"].Success)
            : null;
}

internal sealed class DiedCardMoveEffect(bool toHand, bool tapped, bool yours, bool plusOneCounter) : EffectComponent, IEventPlayerEffect
{
    internal bool ToHand { get; } = toHand;
    public override string Id => $"died-card-move:{(toHand ? "hand" : "battlefield")}:{tapped}:{yours}:{plusOneCounter}";
    public override string Describe() => toHand ? "return that card to its owner's hand"
        : $"return that card to the battlefield{(tapped ? " tapped" : "")} under {(yours ? "your" : "its owner's")} control"
          + (plusOneCounter ? " with a +1/+1 counter on it" : "");

    public override void Resolve(EffectContext ctx)
    {
        if (ctx.Resolution.EventController is not { Object: var id } || ctx.State.Cards.TryGet(id) is not { Zone.Kind: ZoneKind.Graveyard } card)
        {
            ctx.Log("That card is no longer in a graveyard.");
            return;
        }
        if (toHand)
        {
            ctx.Runtime.MoveCard(id, ZoneId.Of(ZoneKind.Hand, card.Owner));
            return;
        }
        card.Controller = yours ? ctx.Controller : card.Owner;
        if (plusOneCounter) ctx.Runtime.MoveCardToBattlefieldWithCounters(id, [(MagicCounters.PlusOnePlusOne, 1)]);
        else if (tapped) ctx.Runtime.MoveCardToBattlefieldTapped(id);
        else ctx.Runtime.MoveCard(id, ZoneId.Battlefield);
        if (plusOneCounter && tapped && card.Zone.Kind == ZoneKind.Battlefield) ctx.Runtime.Tap(id);
        if (card.Zone.Kind != ZoneKind.Battlefield) card.Controller = card.Owner;
    }
}

/// <summary>
/// "Return it to the battlefield under its owner's control with a flying counter on it"
/// (Luminous Broodmoth): the dying creature's card returns from its owner's graveyard with a
/// keyword counter of the named kind (HasBlockingKeyword reads keyword counters as the grant).
/// </summary>
internal sealed class ReturnDiedCreatureWithCounterEffect(string counterKind) : EffectComponent, IEventPlayerEffect
{
    internal string CounterKind { get; } = counterKind;
    public override string Id => $"return-died-with-counter:{CounterKind}";
    public override string Describe() => $"return it to the battlefield under its owner's control with a {CounterKind} counter on it";

    public override void Resolve(EffectContext ctx)
    {
        if (ctx.Resolution.EventController is not { Object: var id } || ctx.State.Cards.TryGet(id) is not { Zone.Kind: ZoneKind.Graveyard } card)
        {
            ctx.Log("That card is no longer in a graveyard.");
            return;
        }
        card.Controller = card.Owner;
        ctx.Runtime.MoveCardToBattlefieldWithCounters(id, [(CounterKind, 1)]);
        if (card.Zone.Kind != ZoneKind.Battlefield) card.Controller = card.Owner;
    }
}
