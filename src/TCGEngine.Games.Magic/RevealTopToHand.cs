// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using System.Text.RegularExpressions;
using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>
/// "reveal the top card of your library and put that card into your hand. You lose life equal to its mana value." (Dark Confidant,
/// Dark Tutelage): the whole trigger body. The revealed card is public (logged); the life loss uses the mana value it had in the
/// library (CR 202.3, a split or modal card's combined/front value as the definition records it).
/// </summary>
/// <remarks>
/// The same body with "Each opponent loses life equal to that card's mana value." (Yuriko, the Tiger's Shadow; its older
/// printings say "converted mana cost") is <see cref="RevealTopToHandOpponentsLoseLifeEffect"/>.
/// </remarks>
internal static partial class RevealTopToHand
{
    [GeneratedRegex(@"\Areveal the top card of your library and put that card into your hand\. You lose life equal to its (?:mana value|converted mana cost)\.?\z", RegexOptions.CultureInvariant)]
    private static partial Regex Body();

    [GeneratedRegex(@"\Areveal the top card of your library and put that card into your hand\. Each opponent loses life equal to that card's (?:mana value|converted mana cost)\.?\z", RegexOptions.CultureInvariant)]
    private static partial Regex OpponentsBody();

    internal static EffectComponent? Read(string text) =>
        Body().IsMatch(text) ? new RevealTopToHandLoseLifeEffect()
        : OpponentsBody().IsMatch(text) ? new RevealTopToHandOpponentsLoseLifeEffect()
        : null;
}

internal sealed class RevealTopToHandLoseLifeEffect : EffectComponent
{
    public override string Id => "reveal-top-to-hand:lose-mana-value";
    public override string Describe() => "reveal the top card of your library and put it into your hand; you lose life equal to its mana value";

    public override void Resolve(EffectContext ctx)
    {
        var player = ctx.Controller;
        if (ctx.State.Zone(ZoneId.Of(ZoneKind.Library, player)).Order.FirstOrDefault() is not { IsValid: true } top) return;
        var definition = ctx.State.Cards.GetDefinition(top);
        ctx.Runtime.Log($"{player} reveals {definition.Name} from the top of their library.");
        ctx.Runtime.MoveCard(top, ZoneId.Of(ZoneKind.Hand, player));
        // CR 202.3: the whole mana value (CardDefinition.ManaValue is only the generic part).
        if (checked((int)MagicPermanentManaValue.OfDefinition(definition)) is var value && value > 0) ctx.Runtime.LoseLife(player, value);
    }
}

/// <summary>
/// "reveal the top card of your library and put that card into your hand. Each opponent loses life equal to that card's mana
/// value." (Yuriko, the Tiger's Shadow).
/// </summary>
/// <remarks>
/// <para>
/// <b>The mana value</b> is the revealed card's as it was in the library (CR 608.2h: the card moved from the library to a
/// hidden zone, so its last known information): a split card's combined mana cost (CR 202.3d, 709.4b), a double-faced card's
/// front face (CR 712.8a), an adventurer card's own cost (CR 715.4), {X} as 0 (CR 107.3g, 202.3e; Yuriko's 2020-11-10
/// ruling), the larger half of a hybrid symbol and 1 per Phyrexian symbol (CR 202.3f-g) -
/// <see cref="MagicPermanentManaValue.OfDefinition"/> over the definition the card shows in the library.
/// </para>
/// <para>
/// <b>An empty library</b> reveals nothing and puts nothing into the hand; with no card there is no mana value and nobody
/// loses life (CR 609.3). Revealing is not drawing, so the controller does not lose the game for it (CR 704.5b).
/// </para>
/// <para>
/// <b>Each opponent</b> is every opponent still in the game (the rules module's opponents, so a team's own players are not),
/// each losing that much life on their own (CR 810.9 in Two-Headed Giant: the team's shared total pays each loss).
/// </para>
/// </remarks>
internal sealed class RevealTopToHandOpponentsLoseLifeEffect : EffectComponent
{
    public override string Id => "reveal-top-to-hand:opponents-lose-mana-value";
    public override string Describe() =>
        "reveal the top card of your library and put it into your hand; each opponent loses life equal to its mana value";

    public override void Resolve(EffectContext ctx)
    {
        var player = ctx.Controller;
        if (ctx.State.Zone(ZoneId.Of(ZoneKind.Library, player)).Order.FirstOrDefault() is not { IsValid: true } top) return;
        var definition = ctx.State.Cards.GetDefinition(top);
        ctx.Runtime.Log($"{player} reveals {definition.Name} from the top of their library.");
        var value = checked((int)MagicPermanentManaValue.OfDefinition(definition));
        ctx.Runtime.MoveCard(top, ZoneId.Of(ZoneKind.Hand, player));
        if (value <= 0) return;
        var opponents = ctx.Runtime.OpponentsOf(player).ToHashSet();
        foreach (var opponent in ctx.State.Players.Where(seat => !seat.HasLost && opponents.Contains(seat.Id)).Select(seat => seat.Id).ToArray())
            ctx.Runtime.LoseLife(opponent, value);
    }
}
