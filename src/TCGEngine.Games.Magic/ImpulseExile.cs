// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using System.Globalization;
using System.Linq;
using System.Text.RegularExpressions;
using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>
/// "Exile the top card of your library. You may play that card this turn." / "Until the end of your next turn, you may play
/// those cards." (impulse draw): the cards are exiled face up and carry a permission to be played (lands too) or cast ("you
/// may cast") by the player who exiled them until the stated turn ends (CR 601.2, 305.1). The permission lives on the exiled
/// card (ImpulsePermission) and is offered and validated like a cast from the hand; it is spent when the card leaves exile.
/// </summary>
internal enum ImpulseDuration { ThisTurn, EndOfNextTurn, EndOfNextStep, UntilNextTurn, WhileExiled }

internal sealed partial class ImpulseExileEffect(int count, bool lands, ImpulseDuration duration, bool free = false) : EffectComponent
{
    internal int Count { get; } = count;
    internal bool Lands { get; } = lands;
    internal ImpulseDuration Duration { get; } = duration;
    /// <summary>"without paying its mana cost" (Mind's Desire): the permission casts free.</summary>
    internal bool Free { get; } = free;

    public override string Id => FormattableString.Invariant($"impulse:{Count}:{(Lands ? "play" : "cast")}:{Duration}") + (Free ? ":free" : "");
    public override string Describe() =>
        $"exile the top {(Count == 1 ? "card" : FormattableString.Invariant($"{Count} cards"))} of your library; you may "
        + $"{(Lands ? "play" : "cast")} {(Count == 1 ? "that card" : "those cards")} " + Duration switch
        {
            ImpulseDuration.ThisTurn => "this turn",
            ImpulseDuration.EndOfNextTurn => "until the end of your next turn",
            ImpulseDuration.EndOfNextStep => "until your next end step",
            ImpulseDuration.UntilNextTurn => "until your next turn",
            _ => "for as long as it remains exiled",
        };

    public override void Resolve(EffectContext context)
    {
        var player = context.Controller;
        var top = context.State.Zone(ZoneId.Of(ZoneKind.Library, player)).Order.Take(Count).ToArray();
        var expires = Duration switch
        {
            ImpulseDuration.ThisTurn => context.State.TurnNumber,
            ImpulseDuration.EndOfNextTurn => ImpulsePermission.EndOfNextTurn(context.State, player),
            ImpulseDuration.EndOfNextStep => ImpulsePermission.EndOfNextStep(context.State, player),
            // Up to (not into) the next turn of its controller.
            ImpulseDuration.UntilNextTurn => ImpulsePermission.EndOfNextTurn(context.State, player) - 1,
            _ => int.MaxValue,
        };
        foreach (var id in top)
        {
            var owner = context.State.Cards.Get(id).Owner;
            context.Runtime.MoveCard(id, ZoneId.Of(ZoneKind.Exile, owner));
            if (context.State.Cards.TryGet(id) is not { Zone.Kind: ZoneKind.Exile } exiled) continue;
            ImpulsePermission.Grant(exiled, player, Lands, expires, Free);
            context.Log($"{context.State.Cards.GetDefinition(id).Name} is exiled; {player} may {(Lands ? "play" : "cast")} it.");
        }
    }

    [GeneratedRegex(@"\Aexile the top (?<n>card|two cards|three cards|four cards|five cards) of your library\. "
        + @"(?:(?<until>until the end of your next turn|until your next end step|until end of turn|until your next turn|until the beginning of your next upkeep), you may (?<verb>play|cast) (?<what>that card|those cards|them|it|cards exiled this way|the exiled cards?)"
        + @"|you may (?<verb>play|cast) (?<what>that card|those cards|them|it|the exiled cards?) (?<until>this turn|until the end of your next turn|until your next end step|until end of turn|until your next turn|for as long as (?:it remains|they remain|that card remains|those cards remain) exiled))\.?\z",
        RegexOptions.CultureInvariant | RegexOptions.IgnoreCase)]
    private static partial Regex Sentence();

    /// <summary>The whole body (case-insensitive first letter, with or without its final period), or null.</summary>
    internal static ImpulseExileEffect? Read(string body)
    {
        if (Sentence().Match(Regex.Replace(body.Trim(), @"\s+", " ")) is not { Success: true } match) return null;
        var count = match.Groups["n"].Value switch
        {
            "card" => 1, "two cards" => 2, "three cards" => 3, "four cards" => 4, _ => 5,
        };
        var what = match.Groups["what"].Value.ToLowerInvariant();
        var plural = what is "those cards" or "them" or "cards exiled this way" or "the exiled cards";
        if (plural != (count > 1) && what != "cards exiled this way") return null;
        var until = match.Groups["until"].Value.ToLowerInvariant();
        var duration = until switch
        {
            "this turn" or "until end of turn" => ImpulseDuration.ThisTurn,
            "until the end of your next turn" => ImpulseDuration.EndOfNextTurn,
            "until your next end step" => ImpulseDuration.EndOfNextStep,
            "until your next turn" or "until the beginning of your next upkeep" => ImpulseDuration.UntilNextTurn,
            _ => ImpulseDuration.WhileExiled,
        };
        return new ImpulseExileEffect(count, match.Groups["verb"].Value.Equals("play", StringComparison.OrdinalIgnoreCase), duration);
    }
}

internal static class ImpulsePermission
{
    internal const string Kind = "magic.impulse";
    /// <summary>The chosen mode for a free impulse cast ("without paying its mana cost").</summary>
    internal const string FreeChoice = "magic.impulse-free";

    internal static bool IsFreeChosen(IReadOnlyList<string>? choices) =>
        choices is not null && choices.Any(choice => string.Equals(choice, FreeChoice, StringComparison.Ordinal));

    internal static void Grant(CardInstance card, PlayerId player, bool lands, int expiresOnTurn, bool free = false, bool anyColor = false,
        bool anyColorOnly = false)
    {
        card.TurnBound.RemoveAll(effect => effect.Kind == Kind);
        card.TurnBound.Add(new TurnBoundEffect(Kind,
            FormattableString.Invariant($"{player.Value}:{(lands ? "play" : "cast")}") + (free ? ":free" : "") + (anyColor ? ":any" : "")
            + (anyColorOnly ? ":anycolor" : ""), expiresOnTurn));
    }

    /// <summary>Whether <paramref name="player"/> may spend mana as though it were mana of any color (not type) to cast this
    /// exiled card: its colored symbols take any mana, a {C} symbol still takes only colorless mana (CR 609.4b, 107.4c).</summary>
    internal static bool AllowsAnyColorOnly(MatchState state, CardInstance card, PlayerId player) =>
        card.Zone.Kind == ZoneKind.Exile && card.TurnBound.Any(effect => effect.Kind == Kind
            && effect.ExpiresOnTurn >= state.TurnNumber && effect.Keyword is { } grant
            && grant.StartsWith(FormattableString.Invariant($"{player.Value}:"), StringComparison.Ordinal)
            && grant.EndsWith(":anycolor", StringComparison.Ordinal));

    /// <summary>Whether <paramref name="player"/> may spend mana of any type to cast this exiled
    /// card (Gonti's grant): the grant is for them and carries the any-colour marker.</summary>
    internal static bool AllowsAnyColor(MatchState state, CardInstance card, PlayerId player) =>
        card.Zone.Kind == ZoneKind.Exile && card.TurnBound.Any(effect => effect.Kind == Kind
            && effect.ExpiresOnTurn >= state.TurnNumber && effect.Keyword is { } grant
            && grant.StartsWith(FormattableString.Invariant($"{player.Value}:"), StringComparison.Ordinal)
            && grant.EndsWith(":any", StringComparison.Ordinal));

    /// <summary>
    /// The last turn number before "until your next end step" ends: this turn when it is the player's own
    /// turn before the end step, otherwise the end of the player's next turn (an effect created during
    /// their own end step waits for the next turn's end step).
    /// </summary>
    internal static int EndOfNextStep(MatchState state, PlayerId player) =>
        state.ActivePlayer == player && state.Phase is not (nameof(MagicPhase.End) or nameof(MagicPhase.Cleanup))
            ? state.TurnNumber
            : EndOfNextTurn(state, player);

    /// <summary>The last turn number of <paramref name="player"/>'s next turn, by the turn order (extra turns aside).</summary>
    internal static int EndOfNextTurn(MatchState state, PlayerId player)
    {
        var order = state.TurnOrder;
        var me = order.ToList().IndexOf(player);
        var active = order.ToList().IndexOf(state.ActivePlayer);
        if (me < 0 || active < 0 || order.Count == 0) return state.TurnNumber + 1;
        var ahead = (me - active + order.Count) % order.Count;
        return state.TurnNumber + (ahead == 0 ? order.Count : ahead);
    }

    /// <summary>Whether <paramref name="player"/> may play (a land) or cast (a spell) this exiled card now.</summary>
    internal static bool Allows(MatchState state, CardInstance card, PlayerId player, bool land) =>
        card.Zone.Kind == ZoneKind.Exile && card.TurnBound.Any(effect => effect.Kind == Kind
            && effect.ExpiresOnTurn >= state.TurnNumber && effect.Keyword is { } grant
            && grant.StartsWith(FormattableString.Invariant($"{player.Value}:"), StringComparison.Ordinal)
            && (!land || grant.Contains(":play", StringComparison.Ordinal)));

    /// <summary>Whether <paramref name="player"/> may play this exiled card now without paying its mana cost.</summary>
    internal static bool AllowsFree(MatchState state, CardInstance card, PlayerId player, bool land) =>
        card.Zone.Kind == ZoneKind.Exile && card.TurnBound.Any(effect => effect.Kind == Kind
            && effect.ExpiresOnTurn >= state.TurnNumber && effect.Keyword is { } grant
            && grant.StartsWith(FormattableString.Invariant($"{player.Value}:"), StringComparison.Ordinal)
            && grant.EndsWith(":free", StringComparison.Ordinal)
            && (!land || grant.Contains(":play", StringComparison.Ordinal)));

    /// <summary>The exiled cards <paramref name="player"/> may play free now.</summary>
    internal static IEnumerable<CardInstanceId> FreePlayable(MatchState state, PlayerId player) =>
        state.Players.SelectMany(seat => state.Cards.InZone(ZoneId.Of(ZoneKind.Exile, seat.Id)))
            .Where(card => card.TurnBound.Any(effect => effect.Kind == Kind) && AllowsFree(state, card, player, land: false)
                || AllowsFree(state, card, player, land: true))
            .OrderBy(card => card.Id.Value).Select(card => card.Id).ToArray();

    /// <summary>The exiled cards <paramref name="player"/> may play now.</summary>
    internal static IEnumerable<CardInstanceId> Playable(MatchState state, PlayerId player) =>
        state.Players.SelectMany(seat => state.Cards.InZone(ZoneId.Of(ZoneKind.Exile, seat.Id)))
            .Where(card => card.TurnBound.Any(effect => effect.Kind == Kind) && Allows(state, card, player, land: false)
                || Allows(state, card, player, land: true))
            .OrderBy(card => card.Id.Value).Select(card => card.Id).ToArray();

    /// <summary>The permission is spent as the card leaves exile.</summary>
    internal static void Forget(CardInstance card) => card.TurnBound.RemoveAll(effect => effect.Kind == Kind);
}

public sealed partial class MagicRules
{
    // Casts of free impulse cards (Mind's Desire): one offer per target combination,
    // without paying the mana cost, chosen with magic.impulse-free.
    private IEnumerable<LegalAction> GetImpulseFreeActions(MatchState state, PlayerId player)
    {
        foreach (var id in ImpulsePermission.FreePlayable(state, player).ToArray())
        {
            var card = state.Cards.Get(id);
            var def = state.Cards.GetDefinition(id);
            if (RequiresX(def)) continue;
            if (IsLand(def))
            {
                var play = new PlayCardAction { Player = player, Card = id, ChosenModes = [ImpulsePermission.FreeChoice] };
                if (Validate(state, play).Accepted) yield return new LegalAction(play, $"Play {def.Name} without paying its mana cost", def.Name);
                continue;
            }
            foreach (var target in EnumerateTargetCombinations(state, _pool.GetTargetSpecs(def), Teams, id))
            {
                var cast = new PlayCardAction { Player = player, Card = id, Targets = target.Cards, StackTargets = target.Stack,
                    PlayerTargets = target.Players, ChosenModes = [ImpulsePermission.FreeChoice] };
                if (Validate(state, cast).Accepted) yield return new LegalAction(cast, $"Cast {def.Name} without paying its mana cost", def.Name);
            }
            _ = card;
        }
    }
}

/// <summary>How an exile-and-cast grant lets its player pay (CR 609.4b): as printed, "as though it were mana of any color"
/// (colored symbols may be paid with any mana; {C} still asks for colorless mana, CR 107.4c) or "of any type" (every symbol).</summary>
internal enum ImpulseSpend { Printed, AnyColor, AnyType }

/// <summary>
/// "exile the top card of that player's library. You may cast that card for as long as it remains exiled." (Ramirez DePietro),
/// "... Until end of turn, you may cast that card." (Ragavan), "... You may play that card for as long as it remains exiled, and
/// you may spend mana as though it were mana of any color to cast it." (Cunning Rhetoric): the event player's top card is exiled
/// face up into its owner's exile and carries an impulse grant for this ability's controller (ImpulsePermission). The event
/// player is the damaged or attacking player the trigger recorded (EventController, IEventPlayerEffect).
/// </summary>
internal sealed partial class EventPlayerImpulseEffect(bool lands, ImpulseDuration duration, ImpulseSpend spend) : EffectComponent, IEventPlayerEffect
{
    internal bool Lands { get; } = lands;
    internal ImpulseDuration Duration { get; } = duration;
    internal ImpulseSpend Spend { get; } = spend;

    public override string Id => FormattableString.Invariant($"event-player-impulse:{(Lands ? "play" : "cast")}:{Duration}:{Spend}");
    public override string Describe() =>
        $"exile the top card of that player's library; you may {(Lands ? "play" : "cast")} it "
        + (Duration == ImpulseDuration.ThisTurn ? "this turn" : "for as long as it remains exiled")
        + Spend switch { ImpulseSpend.AnyColor => ", spending mana as though it were mana of any color", ImpulseSpend.AnyType => ", spending mana as though it were mana of any type", _ => "" };

    public override void Resolve(EffectContext context)
    {
        if (context.Resolution.EventController?.Player is not { } player || !player.IsValid) return;
        var top = context.State.Zone(ZoneId.Of(ZoneKind.Library, player)).Order.FirstOrDefault();
        if (!top.IsValid) return;
        context.Runtime.MoveCard(top, ZoneId.Of(ZoneKind.Exile, context.State.Cards.Get(top).Owner));
        if (context.State.Cards.TryGet(top) is not { Zone.Kind: ZoneKind.Exile } exiled) return;
        ImpulsePermission.Grant(exiled, context.Controller, Lands, Duration == ImpulseDuration.ThisTurn ? context.State.TurnNumber : int.MaxValue,
            anyColor: Spend == ImpulseSpend.AnyType, anyColorOnly: Spend == ImpulseSpend.AnyColor);
        var owner = context.State.Player(player).DisplayName;
        var exiler = context.State.Player(context.Controller).DisplayName;
        context.Log(Lands
            ? $"{context.State.Cards.GetDefinition(top).Name} is exiled from {owner}'s library; {exiler} may play it."
            : $"{context.State.Cards.GetDefinition(top).Name} is exiled from {owner}'s library; {exiler} may cast it.");
    }

    [GeneratedRegex(@"\Aexile the top card of that player's library\. (?:Until end of turn, you may (?<verb>cast|play) that card|You may (?<verb>cast|play) (?:that card|it) (?<until>this turn|for as long as it remains exiled))"
        + @"(?:, and (?:you may spend mana as though it were mana of any (?<spend>color|type) to cast (?:it|that spell)|mana of any (?<spend>type) can be spent to cast (?:it|that spell)))?\.?\z",
        RegexOptions.CultureInvariant)]
    private static partial Regex Sentence();

    /// <summary>The whole two-sentence body (first letter lower case, with or without its final period), or null.</summary>
    internal static EventPlayerImpulseEffect? Read(string body)
    {
        if (Sentence().Match(Regex.Replace(body.Trim(), @"\s+", " ")) is not { Success: true } match) return null;
        var lands = match.Groups["verb"].Value == "play";
        var spend = match.Groups["spend"].Value switch { "color" => ImpulseSpend.AnyColor, "type" => ImpulseSpend.AnyType, _ => ImpulseSpend.Printed };
        // "you may spend mana ... to cast it" is about spells; a play grant without a spend rider or a cast grant with it are both read.
        var duration = match.Groups["until"].Value == "for as long as it remains exiled" ? ImpulseDuration.WhileExiled : ImpulseDuration.ThisTurn;
        return new EventPlayerImpulseEffect(lands, duration, spend);
    }
}
