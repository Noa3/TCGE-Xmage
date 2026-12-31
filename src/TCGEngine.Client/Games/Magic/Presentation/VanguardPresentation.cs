// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;
using TCGEngine.Games.Magic;

namespace TCGEngine.Client.Presentation;

/// <summary>An avatar on the table: a face-up vanguard card in its owner's command zone (CR 902.3, 313.2).</summary>
/// <param name="Id">The card in the command zone.</param>
/// <param name="Owner">The player who plays it; "you" on the card is this player (CR 902.7).</param>
public sealed record FaceUpAvatar(CardInstanceId Id, PlayerId Owner, VanguardCard Card);

/// <summary>
/// The Vanguard room option (CR 902) as the client shows it: whether the create-room form offers the switch, the
/// host's choice of avatar per seat as it is sent (<c>CreateLobbyMessage.VanguardAvatars</c>), and the avatars a
/// received <see cref="PlayerView"/> shows. Filters and formats only; it never decides what the rules accept.
/// </summary>
/// <remarks>
/// <para>
/// <b>Offered where the server accepts it.</b> The switch is shown exactly where the rules' own room check
/// (<see cref="MagicVanguard.ValidateRoom"/>, the one the lobby asks) accepts Vanguard for the chosen format, Commander
/// switch and seat count - no list of format names is kept here. Momir Basic plays Vanguard by its format and needs no
/// switch, so the form leaves it out there (<see cref="MagicMomirBasic.Is"/>).
/// </para>
/// <para>
/// <b>One entry per seat.</b> The wire takes either nothing (every seat is dealt a random avatar) or exactly one name
/// per seat in seat order, <c>""</c> for a seat dealt at random. A draft where every seat is random is therefore sent
/// as nothing, which the rules read the same way.
/// </para>
/// <para>Godot-free on purpose: the managed tests link this file.</para>
/// </remarks>
public static class VanguardPresentation
{
    /// <summary>Whether the create-room form offers the Vanguard switch for this format, Commander switch and table.</summary>
    /// <param name="gameFormat">The chosen game format.</param>
    /// <param name="commander">Whether the arrangement asks for the Commander rules.</param>
    /// <param name="seats">The seats the room will have (the server's count, <c>LobbyRegistry.SeatsOf</c>).</param>
    public static bool OfferedFor(string? gameFormat, bool commander, int seats) =>
        MagicFormat.ByName(gameFormat) is { } format && !MagicMomirBasic.Is(format)
        && MagicVanguard.ValidateRoom(enabled: true, avatar: null, formatName: format.Name, commander: commander, players: seats) is null;

    /// <summary>The avatars a host may choose, with their printed text and modifiers, in the rules' order.</summary>
    public static IReadOnlyList<VanguardCard> Avatars => MagicVanguard.ImplementedCards;

    /// <summary>A printed modifier as the card prints it: <c>+6</c>, <c>-2</c>, <c>+0</c>.</summary>
    public static string Signed(int modifier) => modifier < 0 ? "-" + (-(long)modifier) : "+" + modifier;

    /// <summary>The starting life an avatar gives (CR 902.4).</summary>
    public static int StartingLife(VanguardCard avatar) => MagicVanguard.StartingLife(avatar);

    /// <summary>The starting hand size an avatar gives (CR 902.5).</summary>
    public static int StartingHand(VanguardCard avatar) => MagicVanguard.StartingHandSize(avatar);

    /// <summary>The implemented avatar of this name, or null for a random seat or a name the rules do not run.</summary>
    public static VanguardCard? Find(string? name) =>
        string.IsNullOrEmpty(name) || !MagicVanguard.Implemented.Contains(name, StringComparer.Ordinal) ? null : VanguardCatalogue.Find(name);

    /// <summary>
    /// A host's per-seat draft brought to this many seats: names the rules no longer run become random seats, a
    /// longer draft is cut, a shorter one gets random seats at the end.
    /// </summary>
    public static IReadOnlyList<string> Fit(IEnumerable<string?>? draft, int seats)
    {
        var result = new string[Math.Max(0, seats)];
        var index = 0;
        foreach (var name in draft ?? Array.Empty<string?>())
        {
            if (index >= result.Length) break;
            result[index++] = Find(name) is null ? string.Empty : name!;
        }
        for (; index < result.Length; index++) result[index] = string.Empty;
        return result;
    }

    /// <summary>
    /// What the form sends as <c>VanguardAvatars</c> for this draft at a table of this many seats: nothing when every seat
    /// is random, otherwise exactly one entry per seat.
    /// </summary>
    public static IReadOnlyList<string> Request(IEnumerable<string?>? draft, int seats)
    {
        var fitted = Fit(draft, seats);
        return fitted.All(string.IsNullOrEmpty) ? Array.Empty<string>() : fitted;
    }

    /// <summary>How many seats of the draft name an avatar, at a table of this many seats.</summary>
    public static int Chosen(IEnumerable<string?>? draft, int seats) => Fit(draft, seats).Count(name => name.Length > 0);

    /// <summary>Whether this English card name is a vanguard card.</summary>
    public static bool IsVanguardCard(string? name) => !string.IsNullOrEmpty(name) && VanguardCatalogue.Find(name) is not null;

    /// <summary>Every revealed vanguard card in a command zone, in seat order of their owners.</summary>
    public static IReadOnlyList<FaceUpAvatar> FaceUpAvatars(PlayerView view)
    {
        var result = new List<FaceUpAvatar>();
        foreach (var zone in view.Zones)
        {
            if (zone.Zone.Kind != ZoneKind.CommandZone || zone.Zone.Owner is not { } owner) continue;
            foreach (var reference in zone.Cards)
            {
                if (!reference.Revealed || reference.Name is not { Length: > 0 } name || VanguardCatalogue.Find(name) is not { } card) continue;
                if (result.Any(avatar => avatar.Id == reference.Id)) continue;
                result.Add(new FaceUpAvatar(reference.Id, owner, card));
            }
        }
        return result.OrderBy(avatar => avatar.Owner.Value).ToArray();
    }

    /// <summary>
    /// The received offers whose source is one of the avatars (an activation from the command zone). Only the viewer is
    /// offered anything, and only its own avatar's abilities (CR 902.6), so no owner filter is needed here.
    /// </summary>
    public static IReadOnlyList<LegalAction> AvatarOffers(PlayerView view)
    {
        var avatars = FaceUpAvatars(view).Select(avatar => avatar.Id).ToHashSet();
        return avatars.Count == 0 ? Array.Empty<LegalAction>()
            : view.LegalActions.Where(offer => offer.Action is ActivateAbilityAction activate && avatars.Contains(activate.Card)).ToArray();
    }
}

/// <summary>
/// The host's draft in the avatar picker: one entry per seat, <c>""</c> for a seat dealt at random, and the seat the
/// picker is choosing for. Only names the rules run are taken (<see cref="VanguardPresentation.Find"/>).
/// </summary>
public sealed class VanguardSeatDraft
{
    private readonly string[] _seats;

    public VanguardSeatDraft(IEnumerable<string?>? initial, int seats)
    {
        _seats = VanguardPresentation.Fit(initial, Math.Max(1, seats)).ToArray();
    }

    public int Seats => _seats.Length;

    /// <summary>The seat (from 0) a click on an avatar assigns to.</summary>
    public int Active { get; private set; }

    /// <summary>The avatar of a seat, or <c>""</c> when it is dealt at random.</summary>
    public string this[int seat] => _seats[seat];

    /// <summary>Every seat's entry in seat order: what Confirm hands back.</summary>
    public IReadOnlyList<string> Selected => _seats.ToArray();

    /// <summary>Makes another seat the one a click assigns to; false for a seat the table does not have.</summary>
    public bool Choose(int seat)
    {
        if (seat < 0 || seat >= _seats.Length) return false;
        Active = seat;
        return true;
    }

    /// <summary>Gives the active seat this avatar, or a random one for null/empty; a name the rules do not run is ignored.</summary>
    public bool Assign(string? name)
    {
        if (string.IsNullOrEmpty(name)) { _seats[Active] = string.Empty; return true; }
        if (VanguardPresentation.Find(name) is null) return false;
        _seats[Active] = name;
        return true;
    }

    /// <summary>Every seat random again.</summary>
    public void Clear() => Array.Fill(_seats, string.Empty);
}
