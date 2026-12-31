// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>
/// Ascend (CR 702.131): a player who controls a permanent with ascend and ten or more permanents gets the city's
/// blessing for the rest of the game. One designation for every card, the one the client shows beside the player
/// (AscendRecipe sets it too); the live board also answers before the check runs, so conditions never lag behind.
/// Ten permanents alone give nothing: a player without ascend never has the blessing.
/// </summary>
internal static class CityBlessing
{
    internal const string Key = "magic.designation.citys-blessing";

    // Matches saved before the two designations became one.
    private const string EarlierKey = "magic.city-blessing";

    internal static bool Has(MatchState state, PlayerId player) =>
        state.Player(player).Resources[Key] != 0 || state.Player(player).Resources[EarlierKey] != 0 || Earns(state, player);

    /// <summary>Whether a card prints ascend, the keyword line alone or with its reminder text.</summary>
    internal static bool HasAscend(CardDefinition definition) =>
        definition.OracleText.Contains("Ascend", StringComparison.Ordinal)
        && definition.OracleText.Split('$').Any(line => line.Trim() is "Ascend" || line.TrimStart().StartsWith("Ascend (", StringComparison.Ordinal));

    private static bool Earns(MatchState state, PlayerId player) =>
        state.Battlefields.Count(card => card.Controller == player) >= 10
        && state.Battlefields.Any(card => card.Controller == player && !card.IsFaceDown && HasAscend(state.Cards.GetDefinition(card.Id)));

    internal static void Check(MatchState state, IEffectRuntime runtime)
    {
        foreach (var player in state.Players)
        {
            if (player.HasLost || player.Resources[Key] != 0) continue;
            if (!Earns(state, player.Id)) continue;
            player.Resources.Set(Key, 1);
            runtime.Emit(new ResourceChangedEvent(player.Id, Key, 0, 1));
            runtime.Log($"{player.DisplayName} has the city's blessing.");
        }
    }
}
