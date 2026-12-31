// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>
/// "You may play lands from your graveyard." (Crucible of Worlds) and "You may play lands from the top of your library." (Oracle
/// of Mul Daya, Courser of Kruphix), CR 305.1, 601.3: permissions of a face-up permanent its controller has to play a land card
/// from that zone as their land play. The land play is the ordinary one (land-play allowance, timing, PlayLandDirectly).
/// </summary>
internal static class OtherZoneLandPlays
{
    private const string Graveyard = "You may play lands from your graveyard.";
    private const string GraveyardCards = "You may play land cards from your graveyard.";
    private const string LibraryTop = "You may play lands from the top of your library.";
    private const string TopCardLand = "You may play the top card of your library if it's a land card.";

    internal static bool IsLine(string line) => line.Trim() is Graveyard or GraveyardCards or LibraryTop or TopCardLand
        or LibraryTopPermissions.PlayTopAny or LibraryTopPermissions.PlayLandsAndCastCreaturesTop;

    private static (bool Graveyard, bool LibraryTop) Permissions(MatchState state, PlayerId player)
    {
        bool graveyard = false, top = false;
        foreach (var card in state.Battlefields)
        {
            if (card.Controller != player || card.IsFaceDown) continue;
            var text = state.Cards.GetDefinition(card.Id).OracleText;
            if (!text.Contains("You may play", StringComparison.Ordinal)) continue;
            foreach (var line in text.Split('$').Select(field => field.Trim()))
            {
                if (line is Graveyard or GraveyardCards) graveyard = true;
                else if (line is LibraryTop or TopCardLand or LibraryTopPermissions.PlayTopAny
                    or LibraryTopPermissions.PlayLandsAndCastCreaturesTop) top = true;
            }
        }
        return (graveyard, top);
    }

    /// <summary>The land cards outside the hand this player may play now (their graveyard's lands, their library's top card).</summary>
    internal static IEnumerable<CardInstanceId> Playable(MatchState state, PlayerId player)
    {
        var (graveyard, top) = Permissions(state, player);
        if (graveyard)
            foreach (var id in state.Zone(ZoneId.Of(ZoneKind.Graveyard, player)).Order)
                if (state.Cards.GetDefinition(id).HasType(MagicCardTypes.Land)) yield return id;
        if (top && state.Zone(ZoneId.Of(ZoneKind.Library, player)) is { Order.Count: > 0 } library
            && state.Cards.GetDefinition(library.Top()).HasType(MagicCardTypes.Land))
            yield return library.Top();
    }

    internal static bool Allows(MatchState state, CardInstance card, PlayerId player) =>
        card.Zone.Kind is ZoneKind.Graveyard or ZoneKind.Library && card.Owner == player && Playable(state, player).Contains(card.Id);
}
