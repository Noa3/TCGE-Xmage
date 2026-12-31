// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>
/// Day and night (CR 726) and daybound/nightbound (CR 702.145). The designation is kept in every player's resources
/// (0 neither, 1 day, 2 night), so snapshots carry it. It becomes day when a daybound permanent is on the battlefield
/// while it is neither; as each untap step begins it changes by the previous active player's spell count; and every
/// change turns the daybound and nightbound permanents to the matching face.
/// </summary>
internal static class DayNight
{
    private const string Key = "magic.day-night";
    internal const int Day = 1;
    internal const int Night = 2;

    internal static int Of(MatchState state) => state.Players.Count == 0 ? 0 : state.Players.Max(player => player.Resources[Key]);

    /// <summary>A daybound permanent arrived: it becomes day if it was neither; by night it shows its nightbound face.</summary>
    internal static void OnEnter(MatchState state, CardInstanceId id, IEffectRuntime runtime)
    {
        if (state.Cards.TryGet(id) is not { Zone.Kind: ZoneKind.Battlefield } card
            || !state.Cards.GetDefinition(id).HasKeyword(MagicKeywords.Daybound)) return;
        var now = Of(state);
        if (now == 0) Become(state, Day, runtime);
        else if (now == Night) TurnTo(state, card, night: true);
    }

    /// <summary>CR 726.3a: as the untap step begins, the previous active player's spells decide day or night.</summary>
    internal static void AtUntap(MatchState state, PlayerId previous, IEffectRuntime runtime)
    {
        var now = Of(state);
        if (now == 0) return;
        var cast = Transforming.CastLastTurn(state, previous);
        if (now == Day && cast == 0) Become(state, Night, runtime);
        else if (now == Night && cast >= 2) Become(state, Day, runtime);
    }

    private static void Become(MatchState state, int value, IEffectRuntime runtime)
    {
        foreach (var player in state.Players) player.Resources.Set(Key, value);
        runtime.Log(value == Day ? "It becomes day." : "It becomes night.");
        foreach (var card in state.Battlefields.ToArray()) TurnTo(state, card, value == Night);
    }

    private static void TurnTo(MatchState state, CardInstance card, bool night)
    {
        var definition = state.Cards.GetDefinition(card.Id);
        if (!(night ? definition.HasKeyword(MagicKeywords.Daybound) : definition.HasKeyword(MagicKeywords.Nightbound))) return;
        if (Transforming.OtherFaceId(definition) is { } other && state.Cards.TryGetDefinition(other, out _)) card.ShowFace(other);
    }
}
