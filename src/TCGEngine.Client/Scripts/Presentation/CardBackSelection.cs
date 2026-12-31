// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

namespace TCGEngine.Client.Presentation;

/// <summary>
/// Which card back a table shows where a card's face is hidden: per game, and for a game that asks for it per seat. Pure, so
/// the choice is tested without Godot; <c>CardFace.SetBackPresentation</c> and a game's own piles and hand use it.
/// </summary>
/// <remarks>
/// <para>
/// <b>Per game.</b> A game may bring its own imported back (under its symbol) or one drawn by code (no asset); every
/// other table shows the client's generic example back.
/// </para>
/// <para>
/// <b>The player's own back still wins.</b> Where the client lets a player publish a back for a room (the deck pile
/// and the opponent's hand, <c>CardBackStore</c>), that back is shown first and the game's back only when there
/// is none or the player turned published backs off.
/// </para>
/// </remarks>
public static class CardBackSelection
{
    public const string MagicArtwork = "res://Assets/Cards/card-back-confluence-grove.svg";
    public const string ExampleArtwork = "res://Assets/Cards/card-back-example.svg";

    /// <summary>The back a face shows before any table chose one: the default table's back, else the example back.</summary>
    public const string DefaultArtwork =
        MagicArtwork;


    /// <summary>The back artwork of a table (a <see cref="MatchPresentationProfile"/> id).</summary>
    public static string ArtworkPath(string profileId) => profileId switch
    {
        "magic" => MagicArtwork,
        _ => ExampleArtwork,
    };


    /// <summary>The published back first, then the table's own; null keeps the face's back.</summary>
    public static T? Choose<T>(T? published, bool showPublished, T? tableBack) where T : class =>
        showPublished && published is not null ? published : tableBack;
}
