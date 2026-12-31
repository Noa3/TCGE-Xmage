// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using System.Collections.Concurrent;

namespace TCGEngine.Bots;

/// <summary>
/// Every lesson the client can offer, whoever wrote it.
/// </summary>
/// <remarks>
/// <para>
/// <b>This is the answer to "later extendable for archetypes".</b> Nothing here knows what Magic
/// is, what a tutorial is or what an archetype is. A lesson registers itself under a game id with
/// a display name, and the client lists whatever is registered. Adding a lesson is one call from
/// the game module; adding a game is one call from its module.
/// </para>
/// <para>
/// <b>Why a registry and not a list in the client.</b> A list in the client would have to be edited
/// for every new lesson and would name game-specific types, which is the one thing the generic
/// client is not allowed to do. The registry keeps the knowledge on the side that has it.
/// </para>
/// <para>
/// <b>Registration is last-writer-wins by id.</b> Two modules registering the same lesson id is a
/// mistake worth seeing in a log rather than a duplicate entry in a menu, and the later
/// registration wins, because a game module loading after a content module knows better what its
/// own lessons are.
/// </para>
/// </remarks>
public static class TutorialCatalogue
{
    private static readonly ConcurrentDictionary<string, Func<IReadOnlyList<Tutorial>>> Registriert
        = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>
    /// Registers a lesson provider for one game.
    /// </summary>
    /// <param name="gameId">
    /// The game's registry id, so the client can ask for a game's lessons without naming that
    /// game.
    /// </param>
    /// <param name="provider">
    /// Builds the lessons. A provider rather than a list because a lesson may want the card
    /// catalogue to be loaded first - an archetype exercise is built from cards, not from
    /// nothing.
    /// </param>
    public static void Register(string gameId, Func<IReadOnlyList<Tutorial>> provider)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(gameId);
        ArgumentNullException.ThrowIfNull(provider);

        Registriert[gameId] = provider;
    }

    /// <summary>
    /// The lessons a game offers, or an empty list.
    /// </summary>
    /// <remarks>
    /// <b>Empty rather than throwing for an unknown game.</b> A client that asks a game module for
    /// lessons and gets an exception has no way to offer the player anything; one that gets an
    /// empty list shows no lessons and everything else still works. A game without lessons is a
    /// normal state, not an error.
    /// </remarks>
    public static IReadOnlyList<Tutorial> For(string gameId) =>
        Registriert.TryGetValue(gameId, out var provider) ? provider() : [];

    /// <summary>Every registered game id.</summary>
    public static IReadOnlyCollection<string> GameIds => Registriert.Keys.ToList();

    /// <summary>
    /// A game id to ask, so a client that has not been told which game it is can still show
    /// something.
    /// </summary>
    /// <remarks>
    /// <b>A client holds one game module at a time in practice.</b> Picking the first registered
    /// id is honest about that: it does not pretend to know the player's game, it picks what is
    /// there. A client that does know asks <see cref="For"/> with the right id instead.
    /// </remarks>
    public static string? DefaultGameId =>
        Registriert.Keys.OrderBy(k => k, StringComparer.OrdinalIgnoreCase).FirstOrDefault();
}
