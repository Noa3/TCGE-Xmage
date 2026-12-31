// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using System.Globalization;
using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>
/// "If you would draw a card except the first one you draw in each of your draw steps, draw
/// two cards instead." (Alhammarret's Archive, Teferi's Ageless Insight): each such source
/// its controller controls doubles every drawn card except the first drawn during that
/// player's draw step. The core asks <see cref="IGameRules.DrawCardMultiplier"/> per logical
/// draw; the draw-step first-card count rides a per-turn player resource so it survives
/// snapshots and resets with the turn number.
/// </summary>
internal static class DrawDoublingStatics
{
    internal const string Line = "If you would draw a card except the first one you draw in each of your draw steps, draw two cards instead.";

    internal static bool IsLine(string line) => line.Trim() == Line;

    internal static bool IsSource(CardDefinition definition) =>
        definition.OracleText.Split('$').Any(field => IsLine(field));

    private static string DrawStepKey(int turn) =>
        FormattableString.Invariant($"magic.draw-doubling.step:{turn}");

    internal static int MultiplierFor(MatchState state, PlayerId player)
    {
        var doublers = state.Battlefields.Count(card => card.Controller == player && !card.IsFaceDown
            && MagicRules.HasPrintedAbilities(card) && IsSource(state.Cards.GetDefinition(card.Id)));
        if (doublers == 0) return 1;
        var doubled = 1 << Math.Min(doublers, 10);
        // The first card drawn in the player's own draw step is drawn as normal.
        if (state.Phase == nameof(MagicPhase.Draw) && state.ActivePlayer == player)
        {
            var key = DrawStepKey(state.TurnNumber);
            var drawnThisStep = state.Player(player).Resources[key];
            state.Player(player).Resources.Set(key, drawnThisStep + 1);
            if (drawnThisStep == 0) return 1;
        }
        return doubled;
    }
}

public sealed partial class MagicRules
{
    public int DrawCardMultiplier(MatchState state, PlayerId player) =>
        DrawDoublingStatics.MultiplierFor(state, player);
}
