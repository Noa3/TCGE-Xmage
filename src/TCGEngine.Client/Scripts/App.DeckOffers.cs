// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using Godot;
using TCGEngine.Client.Localization;
using TCGEngine.Client.Model;
using TCGEngine.Client.Ui;

namespace TCGEngine.Client;

public partial class App
{
    private long _deckOfferRefreshVersion;

    private async Task RefreshTimedOutImportOffersAsync()
    {
        var connection = _connection;
        var room = _model.Room;
        if (room.RequiresDeckAssignments)
        {
            await RequestPrivateDeckInventoryAsync(force: true);
            // Continue: the own server's private inventory carries ids, and the public detail endpoint
            // carries the cards the picture dialog needs. A bridged server has no private inventory
            // endpoint at all - its imported decks exist only in the details endpoint.
        }
        // The existing public endpoint serves the Magic pool only, not other games' inventories.
        if (connection is null || !connection.IsConnected || room.GameId != "magic" || room.LobbyId.Length == 0) return;
        var generation = _connectionGeneration;
        var refresh = ++_deckOfferRefreshVersion;
        var basis = AdresseZuHttp();
        bool IsCurrent() => IsInstanceValid(this) && IsInsideTree() && !_closing
            && generation == _connectionGeneration && ReferenceEquals(connection, _connection) && connection.IsConnected
            && refresh == _deckOfferRefreshVersion && _model.Room.LobbyId == room.LobbyId
            && _model.Room.GameId == room.GameId && _model.Room.GameFormat == room.GameFormat;
        try
        {
            using var handler = Net.OfficialServer.Handler();
            using var http = new System.Net.Http.HttpClient(handler) { Timeout = TimeSpan.FromSeconds(5) };
            var json = await http.GetStringAsync(basis + "/decks/details");
            var infos = System.Text.Json.JsonSerializer.Deserialize<List<DeckLegality>>(json,
                new System.Text.Json.JsonSerializerOptions { PropertyNameCaseInsensitive = true });
            if (infos is null || infos.Any(info => info is null || string.IsNullOrWhiteSpace(info.DeckId)
                || info.LegalIn is null || info.Cards is null)
                || infos.Select(info => info.DeckId).Distinct(StringComparer.Ordinal).Count() != infos.Count)
                throw new System.Text.Json.JsonException("Invalid deck offer response");
            if (!IsCurrent()) return;
            // This refresh updates inventory and legality, not the uncertain import outcome or draft.
            _model.SetDeckLegalities(infos);
            _model.ApplyAvailableDecks(infos.Select(info => info.DeckId).Distinct(StringComparer.Ordinal).ToArray());
            if (_roomScreen is not null && IsInstanceValid(_roomScreen) && _roomScreen.IsInsideTree()
                && !_roomScreen.IsQueuedForDeletion()) _roomScreen.Apply(_model);
        }
        catch (Exception error) when (error is System.Net.Http.HttpRequestException
            or TaskCanceledException or System.Text.Json.JsonException)
        {
            if (IsCurrent()) Zeile(UiLocalization.Text("deck_offers.refresh_failed"), ArenaTheme.Warning);
        }
    }
}
