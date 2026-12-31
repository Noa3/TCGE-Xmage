// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Games.Magic;
using Godot;
using TCGEngine.Server;

namespace TCGEngine.Client.Presentation;

/// <summary>
/// The lobby's way to Limited events, and the room list kept current while the lobby is open.
/// </summary>
/// <remarks>
/// <para>
/// <b>Auto-refresh.</b> The server answers the room list when asked (<see cref="ListLobbiesMessage"/>) and does not
/// push it, so a player who waited in the lobby while a friend opened a room saw "0 rooms" until they pressed
/// Refresh. The lobby now asks again every <see cref="AutoRefreshSeconds"/> seconds while it is visible and no
/// request of its own is waiting; the answer goes through the same <see cref="Apply"/> as a pressed Refresh, and the
/// button stays for an immediate look.
/// </para>
/// </remarks>
public partial class LobbyScreen
{
    /// <summary>Raised when the player opens the Limited events (Sealed and Draft).</summary>
    public event Action? LimitedEventsRequested;

    /// <summary>Seconds between two automatic room-list requests while the lobby is open.</summary>
    public const double AutoRefreshSeconds = 5;

    private Button _limitedEvents = null!;
    private Godot.Timer? _autoRefresh;

    /// <summary>How many automatic list requests this lobby sent; for checks.</summary>
    public int AutoRefreshCount { get; private set; }

    private void BuildLimitedEntry(HBoxContainer navigation)
    {
        _limitedEvents = FrontendStyle.Action("lobby.limited.open");
        _limitedEvents.Name = "OpenLimitedEvents";
        _limitedEvents.TooltipText = "lobby.limited.help";
        UiActionGlyphs.Apply(_limitedEvents, UiActionGlyph.Play);
        navigation.AddChild(_limitedEvents);
        _limitedEvents.Pressed += () => { if (CanUseLobbyButton(_limitedEvents)) LimitedEventsRequested?.Invoke(); };

        _autoRefresh = new Godot.Timer { Name = "LobbyAutoRefresh", WaitTime = AutoRefreshSeconds, OneShot = false, Autostart = true };
        AddChild(_autoRefresh);
        _autoRefresh.Timeout += AutoRefresh;
    }

    /// <summary>Limited events need a server that plays Magic; a server whose formats are known and hold none hides it.</summary>
    private void RefreshLimitedEntry()
    {
        if (_limitedEvents is null) return;
        var formats = _model?.AvailableGameFormats ?? Array.Empty<string>();
        _limitedEvents.Visible = ServerReads(TableOptionNames.LimitedEvents) || formats.Count == 0 || formats.Any(format => MagicFormat.ByName(format) is not null);
    }

    private void AutoRefresh()
    {
        if (_pending is not null || !IsInsideTree() || IsQueuedForDeletion() || !IsVisibleInTree() || _model is null) return;
        AutoRefreshCount++;
        CommandRequested?.Invoke(new ListLobbiesMessage { RequestId = NewId() });
    }
}
