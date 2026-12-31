// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using System.Text.RegularExpressions;
using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>
/// "reveal the top card of your library. If it's a land card, put it onto the battlefield. Otherwise, put that card into your
/// hand." (Coiling Oracle) and "look at the top card of your library. If it's a land card, you may put it onto the battlefield
/// tapped. [If you don't put the card onto the battlefield, put it into your hand.]" (Explorer's Scope, Risen Reef): the top
/// card sorted by its kind. A revealed card is public (logged); a looked-at card stays private.
/// </summary>
internal static partial class TopCardSort
{
    internal enum Place { Stay, Battlefield, BattlefieldTapped, Hand, Graveyard, Bottom }

    [GeneratedRegex(@"\A(?<verb>reveal|look at) the top card of your library\. If it's an? (?<kind>[A-Za-z ,-]+?) card, (?<may>you may )?put (?:it|that card) (?<hit>onto the battlefield(?: tapped)?|into your hand|into your graveyard)(?:\. (?:Otherwise|If you don't put the card onto the battlefield), put (?:it|that card) (?<miss>into your hand|into your graveyard|on the bottom of your library))?\.?\z",
        RegexOptions.CultureInvariant)]
    private static partial Regex Text();

    // "look at the top card of your library. If that card is snow, you may reveal it and put it into
    // your hand." (Scrying Sheets): the optional take, with the card staying private when declined.
    [GeneratedRegex(@"\Alook at the top card of your library\. if that card is (?<kind>[a-z ]+?), you may reveal it and put it into your hand\.?\z",
        RegexOptions.CultureInvariant | RegexOptions.IgnoreCase)]
    private static partial Regex MayTakeText();

    /// <summary>The effect of a whole lower-case body, or null.</summary>
    internal static IEffect? Read(string body)
    {
        if (MayTakeText().Match(body.Trim()) is { Success: true } mayTake
            && TopCardsPickEffect.KindMatcher(mayTake.Groups["kind"].Value) is not null)
            return new TopCardMayPutEffect(mayTake.Groups["kind"].Value, Place.Hand, Place.Stay, reveal: true);
        if (Text().Match(body.Trim()) is not { Success: true } match) return null;
        var kind = match.Groups["kind"].Value;
        if (TopCardsPickEffect.KindMatcher(kind) is null) return null;
        var hit = PlaceOf(match.Groups["hit"].Value);
        // A permanent put onto the battlefield here is a land or a creature: no Aura attachment or other entry choice.
        if (hit is Place.Battlefield or Place.BattlefieldTapped && kind is not ("land" or "creature" or "land or creature" or "creature or land"))
            return null;
        var miss = match.Groups["miss"].Success ? PlaceOf(match.Groups["miss"].Value) : Place.Stay;
        var reveal = match.Groups["verb"].Value == "reveal";
        if (match.Groups["may"].Success)
            return hit is Place.Battlefield or Place.BattlefieldTapped ? new TopCardMayPutEffect(kind, hit, miss, reveal) : null;
        // Without a choice the instruction must say where a miss goes, unless a miss simply stays on top.
        return new TopCardSortEffect(kind, hit, miss, reveal);
    }

    private static Place PlaceOf(string words) => words switch
    {
        "onto the battlefield" => Place.Battlefield,
        "onto the battlefield tapped" => Place.BattlefieldTapped,
        "into your hand" => Place.Hand,
        "into your graveyard" => Place.Graveyard,
        _ => Place.Bottom,
    };

    internal static void Put(MatchState state, IEffectRuntime runtime, PlayerId player, CardInstanceId card, Place place)
    {
        switch (place)
        {
            case Place.Battlefield or Place.BattlefieldTapped:
                state.Cards.Get(card).Controller = player;
                runtime.MoveCard(card, ZoneId.Battlefield);
                if (place == Place.BattlefieldTapped && state.Cards.Get(card).Zone.Kind == ZoneKind.Battlefield) runtime.Tap(card);
                break;
            case Place.Hand: runtime.MoveCard(card, ZoneId.Of(ZoneKind.Hand, player)); break;
            case Place.Graveyard: runtime.MoveCard(card, ZoneId.Of(ZoneKind.Graveyard, player)); break;
            case Place.Bottom: runtime.PutLibraryCardOnBottom(card); break;
        }
    }

    internal static string Words(Place place) => place switch
    {
        Place.Battlefield => "onto the battlefield", Place.BattlefieldTapped => "onto the battlefield tapped", Place.Hand => "into your hand",
        Place.Graveyard => "into your graveyard", Place.Bottom => "on the bottom of your library", _ => "back",
    };
}

/// <summary>The top card goes to one place if it is of the kind and to another (or stays) otherwise; no choice.</summary>
internal sealed class TopCardSortEffect(string kind, TopCardSort.Place hit, TopCardSort.Place miss, bool reveal) : EffectComponent
{
    internal string CardKind { get; } = kind;
    internal TopCardSort.Place Hit { get; } = hit;
    internal TopCardSort.Place Miss { get; } = miss;
    internal bool Reveal { get; } = reveal;
    public override string Id => $"top-card-sort:{CardKind}:{Hit}:{Miss}:{Reveal}";
    public override string Describe() => $"{(Reveal ? "reveal" : "look at")} the top card of your library; if it's a {CardKind} card, put it {TopCardSort.Words(Hit)}"
        + (Miss == TopCardSort.Place.Stay ? "" : $", otherwise put it {TopCardSort.Words(Miss)}");

    public override void Resolve(EffectContext context)
    {
        var player = context.Controller;
        if (context.State.Zone(ZoneId.Of(ZoneKind.Library, player)).Order.FirstOrDefault() is not { IsValid: true } top) return;
        var definition = context.State.Cards.GetDefinition(top);
        if (Reveal) context.Runtime.Log($"{player} reveals {definition.Name} from the top of their library.");
        TopCardSort.Put(context.State, context.Runtime, player, top, TopCardsPickEffect.KindMatcher(CardKind)!(definition) ? Hit : Miss);
    }
}

/// <summary>"If it's a land card, you may put it onto the battlefield (tapped)": a yes/no question only when the top card qualifies.</summary>
internal sealed class TopCardMayPutEffect(string kind, TopCardSort.Place hit, TopCardSort.Place miss, bool reveal) : ResolutionChoiceEffect
{
    internal string CardKind { get; } = kind;
    internal TopCardSort.Place Hit { get; } = hit;
    internal TopCardSort.Place Miss { get; } = miss;
    internal bool Reveal { get; } = reveal;
    public override string Id => $"top-card-may-put:{CardKind}:{Hit}:{Miss}:{Reveal}";
    public override string Describe() => $"{(Reveal ? "reveal" : "look at")} the top card of your library; if it's a {CardKind} card, you may put it {TopCardSort.Words(Hit)}"
        + (Miss == TopCardSort.Place.Stay ? "" : $"; if you don't, put it {TopCardSort.Words(Miss)}");
    internal override DecisionKind Kind => DecisionKind.ChooseOne;
    internal override bool LooksAtLibrary => true;

    private static CardInstanceId? Top(MatchState state, PlayerId controller) =>
        state.Zone(ZoneId.Of(ZoneKind.Library, controller)).Order.FirstOrDefault() is { IsValid: true } top ? top : null;

    internal override string Prompt(MatchState state, PlayerId controller) =>
        Top(state, controller) is { } top ? $"Put {state.Cards.GetDefinition(top).Name} {TopCardSort.Words(Hit)}?" : "";

    internal override DecisionOption[] Options(MatchState state, PlayerId controller, CardInstanceId source) =>
        Top(state, controller) is { } top && TopCardsPickEffect.KindMatcher(CardKind)!(state.Cards.GetDefinition(top))
            ? [new DecisionOption("put", $"Put {state.Cards.GetDefinition(top).Name} {TopCardSort.Words(Hit)}", top),
                new DecisionOption(DecisionOptions.Decline, Miss == TopCardSort.Place.Stay ? "Leave it on top" : $"Put it {TopCardSort.Words(Miss)}", top)]
            : [];

    internal override void Apply(MatchState state, IEffectRuntime runtime, PlayerId controller, IReadOnlyList<string> selected)
    {
        if (Top(state, controller) is not { } top) return;
        // A take into the hand reveals the card; leaving it there does not (it was only looked at).
        if (Reveal && (Hit != TopCardSort.Place.Hand || selected is ["put"]))
            runtime.Log($"{controller} reveals {state.Cards.GetDefinition(top).Name} from the top of their library.");
        TopCardSort.Put(state, runtime, controller, top, selected is ["put"] ? Hit : Miss);
    }

    // The top card does not qualify (or the library is empty): it goes where a declined card goes.
    internal override void NoOptions(EffectContext context)
    {
        if (Top(context.State, context.Controller) is { } top)
        {
            if (Reveal && Hit != TopCardSort.Place.Hand) context.Runtime.Log($"{context.Controller} reveals {context.State.Cards.GetDefinition(top).Name} from the top of their library.");
            TopCardSort.Put(context.State, context.Runtime, context.Controller, top, Miss);
        }
    }
}
