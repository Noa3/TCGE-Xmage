// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Client.Localization;
using TCGEngine.Server;

namespace TCGEngine.Client.Presentation;

public static class CommanderBracketPresentation
{
    public static bool AppliesTo(LobbyView room) => CommanderBrackets.IsCommander(room.GameId, room.GameFormat);

    public static string Caption(SeatView seat) => seat.Occupied && seat.DeckId.Length > 0
        && seat.CommanderBracket is >= CommanderBrackets.Minimum and <= CommanderBrackets.Maximum
            ? UiLocalization.Text("commander_bracket.declared", seat.CommanderBracket.Value)
            : UiLocalization.Text("commander_bracket.unknown");

    public static string Roster(LobbyView room) => !AppliesTo(room) ? string.Empty
        : string.Join("\n", room.Seats.Where(seat => seat.Occupied).OrderBy(seat => seat.Index)
            .Select(seat => UiLocalization.Text("commander_bracket.player", PlayerName(seat), Caption(seat))));

    private static string PlayerName(SeatView seat)
    {
        var name = seat.DisplayName.Replace('\r', ' ').Replace('\n', ' ');
        if (string.IsNullOrWhiteSpace(name)) return UiLocalization.Text("room.seat.fallback_name", seat.Index + 1);
        var offsets = System.Globalization.StringInfo.ParseCombiningCharacters(name);
        return offsets.Length <= 32 ? name : name[..offsets[32]] + "…";
    }
}
