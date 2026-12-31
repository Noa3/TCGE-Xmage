// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

namespace TCGEngine.Server;

// The Magic parts of the shared messages: table variants, the leader card and its bracket. An edition without
// Magic leaves them out; a reader ignores a field it does not know and gives a missing one its default
// (ProtocolToleranceTests), so an application and the full server still understand each other.

public sealed partial record WelcomeMessage
{
    public bool SupportsCommander { get; init; }
}

public sealed partial record CreateLobbyMessage
{
    public bool Commander { get; init; }

    /// <summary>
    /// Plays the Planechase casual variant (CR 901). Magic only; off by default, so a client that has
    /// not heard of the field creates the game it always created.
    /// </summary>
    public bool Planechase { get; init; }

    /// <summary>
    /// The host's planes and phenomena by English name, or empty for the automatic planar decks.
    /// </summary>
    /// <remarks>
    /// A selection is every player's planar deck (each player gets their own copy, as CR 901.3 asks
    /// for one deck per player). The server refuses one that breaks CR 901.3 or names a card the rules
    /// cannot run, and refuses any selection while <see cref="Planechase"/> is off.
    /// </remarks>
    public IReadOnlyList<string> PlanechasePlanes { get; init; } = Array.Empty<string>();

    /// <summary>
    /// The host's schemes by English name, or empty for automatic scheme decks (CR 904.3 / 904.13d).
    /// </summary>
    /// <remarks>
    /// A selection is every archenemy's scheme deck (each gets their own copy). The server refuses one
    /// that breaks the variant's scheme-deck rule or names a scheme the rules cannot run, and refuses any
    /// selection in a room whose format is not an Archenemy format.
    /// </remarks>
    public IReadOnlyList<string> ArchenemySchemes { get; init; } = Array.Empty<string>();

    /// <summary>
    /// Plays the Vanguard casual variant (CR 902). Magic only; off by default, so a client that has not heard of the
    /// field creates the game it always created. Momir Basic plays Vanguard by its format and needs no switch.
    /// </summary>
    public bool Vanguard { get; init; }

    /// <summary>
    /// The host's vanguard card for each seat in seat order, by English name, or empty for every seat dealt at random.
    /// </summary>
    /// <remarks>
    /// Either empty or exactly one entry per seat; an empty entry deals that seat an avatar at random (with the match
    /// seed, as the match starts) from the implemented ones (<c>MagicVanguard.ImplementedCards</c> lists them with
    /// their text and modifiers). A null entry names no card either and is read and broadcast as an empty one. The
    /// server refuses an unknown or unimplemented name, a list of another length, and any list while
    /// <see cref="Vanguard"/> is off.
    /// </remarks>
    public IReadOnlyList<string> VanguardAvatars { get; init; } = Array.Empty<string>();
}

public sealed partial record ChooseDeckMessage
{
    /// <summary>Optional self-reported Commander deck bracket, 1–5. Null means not specified.</summary>
    public int? CommanderBracket { get; init; }
}

public sealed partial record LobbyView
{
    public bool Commander { get; init; }

    /// <summary>Whether this room plays Planechase (CR 901). Public: it is announced at the table.</summary>
    public bool Planechase { get; init; }

    /// <summary>
    /// The host's planar-deck selection by name, or empty for automatic planar decks. Public like the
    /// flag: which cards may come up is known to every player before they sit down; the order of each
    /// shuffled planar deck is not part of the room.
    /// </summary>
    public IReadOnlyList<string> PlanechasePlanes { get; init; } = Array.Empty<string>();

    /// <summary>
    /// The host's scheme selection by name, or empty for automatic scheme decks. Public like the format:
    /// which schemes may come up is known before anyone sits down; the order of a shuffled scheme deck is not.
    /// </summary>
    public IReadOnlyList<string> ArchenemySchemes { get; init; } = Array.Empty<string>();

    /// <summary>Whether this room plays the Vanguard variant (CR 902) by its switch. Public: it is announced at the table.</summary>
    public bool Vanguard { get; init; }

    /// <summary>
    /// The host's vanguard card per seat in seat order (an empty entry is a seat dealt at random when the match starts), or
    /// empty for every seat dealt at random. Public like the flag: each avatar is face up from the start (CR 902.3).
    /// </summary>
    public IReadOnlyList<string> VanguardAvatars { get; init; } = Array.Empty<string>();
}

public sealed partial record SeatView
{
    /// <summary>Public self-reported bracket of this assigned Commander deck, not a certified rating.</summary>
    public int? CommanderBracket { get; init; }
}
