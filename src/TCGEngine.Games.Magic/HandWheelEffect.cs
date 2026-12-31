// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using System.Globalization;
using System.Text.RegularExpressions;
using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

internal enum HandWheelDraw
{
    /// <summary>Each player draws seven cards.</summary>
    Seven,
    /// <summary>Each player draws as many cards as the largest hand any player discarded.</summary>
    GreatestDiscarded,
    /// <summary>Each player draws one card fewer than the number they discarded.</summary>
    OneFewerThanOwn,
    /// <summary>Each affected player draws as many cards as they discarded.</summary>
    SameAsOwn,
    /// <summary>Each affected player draws a fixed number of cards.</summary>
    Fixed,
}

/// <summary>
/// "Each player discards their hand, then draws ..." (Wheel of Fortune, Windfall, Dark Deal). Every hand is discarded as
/// one simultaneous group (so the owners can order their graveyards afterwards, CR 404.3), then players draw in turn
/// order starting with the active player (CR 101.4).
/// </summary>
/// <remarks>A commander in hand is discarded like any other card; the optional command-zone replacement is not offered.</remarks>
internal sealed class HandWheelEffect(HandWheelDraw draw, bool controllerOnly = false, int fixedDraw = 0) : EffectComponent
{
    internal HandWheelDraw Draw => draw;
    internal bool ControllerOnly => controllerOnly;
    internal int FixedDraw => fixedDraw;

    public override string Id => (controllerOnly ? "you_discard_hand_then_draw:" : "each_player_discards_hand_then_draws:") + draw
        + (draw == HandWheelDraw.Fixed ? ":" + fixedDraw.ToString(CultureInfo.InvariantCulture) : "");

    public override string Describe() => (controllerOnly ? "discard your hand, then draw " : "each player discards their hand, then draws ") + draw switch
    {
        HandWheelDraw.Seven => "seven cards",
        HandWheelDraw.GreatestDiscarded => "cards equal to the greatest number of cards a player discarded this way",
        HandWheelDraw.SameAsOwn => "that many cards",
        HandWheelDraw.Fixed => fixedDraw == 1 ? "1 card" : $"{fixedDraw} cards",
        _ => "that many cards minus one",
    };

    public override void Resolve(EffectContext ctx)
    {
        var order = ctx.State.TurnOrder.ToList();
        var start = order.IndexOf(ctx.State.ActivePlayer);
        if (start > 0) order = [.. order.Skip(start), .. order.Take(start)];
        if (controllerOnly) order = [ctx.Controller];
        var discarded = order.ToDictionary(player => player,
            player => ctx.State.Cards.InZone(ZoneId.Of(ZoneKind.Hand, player)).Where(card => !card.IsToken).Select(card => card.Id).ToArray());
        var all = order.SelectMany(player => discarded[player]).ToArray();
        if (all.Length > 0) ctx.Runtime.DiscardCardsTogether(all);
        var greatest = discarded.Values.Select(cards => cards.Length).DefaultIfEmpty(0).Max();
        foreach (var player in order)
        {
            var count = draw switch
            {
                HandWheelDraw.Seven => 7,
                HandWheelDraw.GreatestDiscarded => greatest,
                HandWheelDraw.SameAsOwn => discarded[player].Length,
                HandWheelDraw.Fixed => fixedDraw,
                _ => Math.Max(0, discarded[player].Length - 1),
            };
            if (count > 0) ctx.Runtime.DrawCard(player, count);
        }
        ctx.Log($"{all.Length} card(s) discarded.");
    }
}

/// <summary>Readers for the hand-wheel wordings the generic spell and ability readers share.</summary>
internal static partial class HandWheelText
{
    [GeneratedRegex(@"\Adiscard your hand, then draw (?<n>a|an|one|two|three|four|five|six|seven|eight|nine|ten|\d+) cards?\z", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex SelfFixed();

    [GeneratedRegex(@"\Adiscard all the cards in your hand, then draw that many cards\z", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex SelfSameAsOwn();

    [GeneratedRegex(@"\Aeach player discards their hand, then draws cards equal to the (?:greatest|greater) number of cards a player discarded this way\z", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex EachPlayerGreatest();

    private static int? Number(string word) => word.ToLowerInvariant() switch
    {
        "a" or "an" or "one" => 1, "two" => 2, "three" => 3, "four" => 4, "five" => 5,
        "six" => 6, "seven" => 7, "eight" => 8, "nine" => 9, "ten" => 10,
        _ => int.TryParse(word, NumberStyles.None, CultureInfo.InvariantCulture, out var count) && count is > 0 and < 100 ? count : null,
    };

    /// <summary>"Discard your hand, then draw N cards." / "Discard all the cards in your hand, then draw that many cards."</summary>
    internal static HandWheelEffect? ReadSelf(string text)
    {
        var trimmed = text.Trim().TrimEnd('.');
        if (SelfSameAsOwn().IsMatch(trimmed))
            return new HandWheelEffect(HandWheelDraw.SameAsOwn, controllerOnly: true);
        if (SelfFixed().Match(trimmed) is { Success: true } match && Number(match.Groups["n"].Value) is { } count)
            return new HandWheelEffect(HandWheelDraw.Fixed, controllerOnly: true, fixedDraw: count);
        return null;
    }

    /// <summary>"Each player discards their hand, then draws cards equal to the greatest number of cards a player discarded this way."</summary>
    internal static HandWheelEffect? ReadEachPlayerGreatest(string text) =>
        EachPlayerGreatest().IsMatch(text.Trim().TrimEnd('.')) ? new HandWheelEffect(HandWheelDraw.GreatestDiscarded) : null;
}
