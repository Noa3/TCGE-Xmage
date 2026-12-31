// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using Godot;
using TCGEngine.Client.Localization;
using TCGEngine.Server;

namespace TCGEngine.Client.Presentation;

/// <summary>
/// The create-table form offers what the server reads (<see cref="WelcomeMessage.TableOptions"/>) and nothing else, and
/// the length of a match and each player's clock where the server names them.
/// </summary>
public partial class LobbyScreen
{
    private OptionButton _matchWins = null!, _playerClock = null!;
    private Control _matchWinsField = null!, _playerClockField = null!;

    private bool ServerReads(string option) => (_model?.TableOptions ?? TableOptionNames.BeforeTheList).Contains(option, StringComparer.Ordinal);

    private void BuildServerOptionFields(Container fields)
    {
        var row = FrontendStyle.Row(); fields.AddChild(row);
        _matchWins = FrontendStyle.Choice("CreateMatchWins");
        foreach (var wins in new[] { 1, 2, 3 }) { _matchWins.AddItem(""); _matchWins.SetItemMetadata(_matchWins.ItemCount - 1, wins); }
        _matchWinsField = FrontendStyle.Field("lobby.form.length_label", _matchWins); _matchWinsField.SizeFlagsHorizontal = SizeFlags.ExpandFill; row.AddChild(_matchWinsField);
        _playerClock = FrontendStyle.Choice("CreatePlayerClock");
        foreach (var minutes in new[] { 0, 10, 25, 50, 90 }) { _playerClock.AddItem(""); _playerClock.SetItemMetadata(_playerClock.ItemCount - 1, minutes); }
        _playerClock.Select(2); _playerClock.TooltipText = "lobby.form.player_clock_help";
        _playerClockField = FrontendStyle.Field("lobby.form.player_clock_label", _playerClock); _playerClockField.SizeFlagsHorizontal = SizeFlags.ExpandFill; row.AddChild(_playerClockField);
        RefreshServerOptionsLanguage();
    }

    private void RefreshServerOptions()
    {
        if (_matchWinsField is null || _clock is null) return;
        _matchWinsField.Visible = ServerReads(TableOptionNames.MatchWins);
        _playerClockField.Visible = ServerReads(TableOptionNames.PlayerClock);
        ((Control)_matchWinsField.GetParent()).Visible = _matchWinsField.Visible || _playerClockField.Visible;
        _matchWins.Disabled = _playerClock.Disabled = _pending is not null;
        ((Control)_clock.GetParent()).Visible = ServerReads(TableOptionNames.TurnLimit);
        _private.Visible = ServerReads(TableOptionNames.Private);
        for (var i = 0; i < _mulligan.ItemCount; i++)
            if (_mulligan.GetItemMetadata(i).AsString() == "none")
            {
                var offered = ServerReads(TableOptionNames.NoMulligan);
                _mulligan.SetItemDisabled(i, !offered);
                if (!offered && _mulligan.Selected == i) SelectId(_mulligan, "auto");
            }
    }

    private void RefreshServerOptionsLanguage()
    {
        if (_matchWins is null) return;
        for (var i = 0; i < _matchWins.ItemCount; i++) _matchWins.SetItemText(i, MatchTerms.Length(_matchWins.GetItemMetadata(i).AsInt32()));
        for (var i = 0; i < _playerClock.ItemCount; i++)
        {
            var minutes = _playerClock.GetItemMetadata(i).AsInt32();
            _playerClock.SetItemText(i, minutes == 0 ? UiLocalization.Text("lobby.form.clock_none") : UiLocalization.Text("lobby.form.clock_minutes", minutes));
        }
    }

    private int RequestedWins => ServerReads(TableOptionNames.MatchWins) ? _matchWins.GetItemMetadata(_matchWins.Selected).AsInt32() : 0;
    private int? RequestedPlayerClock => ServerReads(TableOptionNames.PlayerClock) ? _playerClock.GetItemMetadata(_playerClock.Selected).AsInt32() : null;
}

/// <summary>How the length of a match and a player's clock read, in the list, the room and the form.</summary>
internal static class MatchTerms
{
    public static string Length(int wins) => wins <= 1 ? UiLocalization.Text("room.match.single") : UiLocalization.Text("room.match.best_of", wins * 2 - 1);

    /// <summary>Both facts of a table on one line; empty when the server says neither.</summary>
    public static string Of(LobbyView table) => string.Join(" · ", new[]
    {
        table.WinsNeeded > 0 ? Length(table.WinsNeeded) : "",
        table.PlayerClockMinutes is not { } minutes ? "" : minutes == 0 ? UiLocalization.Text("lobby.form.clock_none") : UiLocalization.Text("room.match.clock", minutes)
    }.Where(part => part.Length > 0));
}
