// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>
/// "If one or more tokens would be created under your control, twice that many of those
/// tokens are created instead." (Adrix and Nev, Exalted Sunborn): each such source its
/// controller controls doubles every token creation for that player (CR 111.1 replacement).
/// The core engine asks <see cref="IGameRules.TokenCreationMultiplier"/> before any token
/// group is created, so every creation path doubles the same way.
/// </summary>
internal static class TokenDoublingStatics
{
    internal const string Line = "If one or more tokens would be created under your control, twice that many of those tokens are created instead.";
    internal const string AltLine = "If an effect would create one or more tokens under your control, it creates twice that many of those tokens instead.";
    internal const string SeasonLine = "If an effect would put one or more tokens onto the battlefield under your control, it puts twice that many of those tokens onto the battlefield instead.";

    internal static bool IsLine(string line) => line.Trim() is Line or AltLine or SeasonLine;

    internal static bool IsSource(CardDefinition definition) =>
        definition.OracleText.Split('$').Any(field => IsLine(field));

    internal static int MultiplierFor(MatchState state, PlayerId player)
    {
        var doublers = state.Battlefields.Count(card => card.Controller == player && !card.IsFaceDown
            && MagicRules.HasPrintedAbilities(card) && IsSource(state.Cards.GetDefinition(card.Id)));
        // 2 per source; the cap only guards a pathological board of doublers.
        return doublers == 0 ? 1 : 1 << Math.Min(doublers, 10);
    }
}

public sealed partial class MagicRules
{
    public int TokenCreationMultiplier(MatchState state, PlayerId controller)
    {
        var local = TokenDoublingStatics.MultiplierFor(state, controller);
        var global = CounterReplacementStatics.GlobalTokenMultiplier(state);
        var total = (long)local * global;
        return total > int.MaxValue / 2 ? 1 << 20 : (int)total;
    }
}
