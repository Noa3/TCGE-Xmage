// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using System.Globalization;
using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>
/// "If you would draw a card, instead look at the top three cards of your library, then put one into your hand and the rest
/// into your graveyard." (Underrealm Lich; CR 614.1a, 614.11): a mandatory replacement of each single draw of its controller.
/// It is asked on the dredge question (the turn draw and a resolving draw of the controller, MagicRules.OfferDredgeTurnDraw /
/// OfferDredgeDraw): each card looked at is one answer, the card put into the hand; with a dredge card the player chooses one
/// of the replacements (CR 616.1), and "draw normally" is not offered. With an empty library the one answer looks at no cards
/// (the draw is replaced, so nobody draws from an empty library). Several Liches give the same answers. Other draw paths
/// (a target player's draw, an each-player draw) are not intercepted, as for dredge.
/// </summary>
internal static class UnderrealmLichDraw
{
    internal const string Line = "If you would draw a card, instead look at the top three cards of your library, then put one into your hand and the rest into your graveyard.";
    private const string Prefix = "lich:";
    private const string None = "lich:none";

    internal static bool IsLine(string line) => line.Trim() == Line;

    internal static bool ActiveFor(MatchState state, PlayerId player) =>
        state.Battlefields.Any(card => card.Controller == player && !card.IsFaceDown && MagicRules.HasPrintedAbilities(card)
            && state.Cards.GetDefinition(card.Id).OracleText.Split('$').Any(IsLine));

    internal static DecisionOption[] Options(MatchState state, PlayerId player)
    {
        if (!ActiveFor(state, player)) return [];
        var top = state.Zone(ZoneId.Of(ZoneKind.Library, player)).Order.Take(3).ToArray();
        if (top.Length == 0) return [new DecisionOption(None, "Underrealm Lich: look at no cards (empty library)")];
        return [.. top.Select(id => new DecisionOption(Prefix + id.Value.ToString(CultureInfo.InvariantCulture),
            $"Underrealm Lich: put {state.Cards.GetDefinition(id).Name} into your hand, the rest into your graveyard", id))];
    }

    internal static bool TryRead(string chosen, out CardInstanceId? kept)
    {
        kept = null;
        if (chosen == None) return true;
        if (!chosen.StartsWith(Prefix, StringComparison.Ordinal)
            || !long.TryParse(chosen.AsSpan(Prefix.Length), NumberStyles.None, CultureInfo.InvariantCulture, out var id)) return false;
        kept = new CardInstanceId(id);
        return true;
    }

    internal static void Apply(MatchState state, IEffectRuntime runtime, PlayerId player, CardInstanceId? kept)
    {
        var top = state.Zone(ZoneId.Of(ZoneKind.Library, player)).Order.Take(3).ToArray();
        if (kept is { } card && top.Contains(card))
        {
            runtime.MoveCard(card, ZoneId.Of(ZoneKind.Hand, player));
            runtime.Log($"{player} puts a card into their hand instead of drawing (Underrealm Lich).");
        }
        var rest = top.Where(id => id != kept).ToArray();
        if (rest.Length > 0) runtime.MillCardsTogether(player, rest);
    }
}
