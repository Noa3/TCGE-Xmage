// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Games.Magic;
using TCGEngine.Core;

namespace TCGEngine.Client.Presentation;

/// <summary>A face-up plane or phenomenon as the plaque shows it: printed English text, never translated.</summary>
/// <param name="Id">The card in its owner's command zone.</param>
/// <param name="Owner">Whose planar deck the card belongs to (CR 901.4); not the planar controller.</param>
public sealed record FaceUpPlane(CardInstanceId Id, string Name, PlayerId Owner, bool IsPhenomenon,
    string TypeLine, string PlanarType, string Text);

/// <summary>One player's face-down planar deck: a public count, never its order or cards.</summary>
public sealed record PlanarDeckCount(PlayerId Player, string DisplayName, int Count);

/// <summary>
/// Reads the Planechase state out of a received <see cref="PlayerView"/>. Filters only; it never builds an
/// offer and never decides what is legal.
/// </summary>
/// <remarks>
/// <para>
/// A planar card is recognised by its English name in <see cref="PlanechaseCatalogue"/>: the rules keep the
/// face-up plane in its owner's <see cref="ZoneKind.CommandZone"/> next to a commander, and the catalogue is
/// what tells the two apart. Only a revealed reference counts, so a hidden card never draws a plaque.
/// </para>
/// <para>
/// Godot-free on purpose: the managed tests link this file.
/// </para>
/// </remarks>
public static class PlanechasePresentation
{
    /// <summary>Whether the create-room form offers the Planechase switch for this game format and table size.</summary>
    /// <remarks>
    /// <para>
    /// Planes are Magic's (CR 901.1). Not offered where the server refuses the variant (fix round S2/F4): a table with
    /// shared team turns, because CR 901.12c/d (each member of the active team rolls; "you" on a plane is the planar
    /// controller's team) is not implemented - Two-Headed Giant at every size (CR 810.2) and the Archenemy team setup
    /// once it has more than one hero (CR 904.2, played with shared team turns, 805) - and a Limited event format,
    /// which a plain room cannot be created in at all.
    /// </para>
    /// <para>
    /// Every answer is read from the module (its format record, <see cref="MagicLimitedFormats.IsEventFormat"/>,
    /// <see cref="MagicTwoHeadedGiant"/>, <see cref="MagicArchenemy"/>), no list of names is kept here. This is the one
    /// place the client asks; it stands in for the rules' own Planechase refusal (<c>MagicPlanechase.Refusal</c>, fix round
    /// S2), which is not in this tree yet. When it is, this body becomes <c>MagicPlanechase.Refusal(format, seats) is null</c>
    /// and PlanechaseRoomOfferTests keeps the cases.
    /// </para>
    /// </remarks>
    /// <param name="seats">The seat count the host asks for.</param>
    public static bool OfferedFor(string? gameFormat, int seats)
    {
        // The rules' own refusal decides, so the switch is offered exactly where the server accepts it.
        return MagicFormat.ByName(gameFormat) is { } format && MagicPlanechase.Refusal(format.Name, seats) is null;
    }

    /// <summary>
    /// The planes and phenomena a host may choose for this table, in the rules' order: every implemented card, or on a
    /// table whose teams share their turns (Two-Headed Giant, the Archenemy team setup) only those whose text applies to
    /// the whole team (<see cref="MagicPlanechase.ImplementedWithSharedTeamTurns"/>, CR 901.12c).
    /// </summary>
    public static IReadOnlyList<string> Offered(bool sharedTeamTurns) =>
        sharedTeamTurns ? MagicPlanechase.ImplementedWithSharedTeamTurns : MagicPlanechase.Implemented;

    /// <summary>Whether this English card name is a plane or phenomenon card.</summary>
    public static bool IsPlanarCard(string? name) =>
        !string.IsNullOrEmpty(name) && PlanechaseCatalogue.Find(name) is not null;

    /// <summary>Every revealed plane or phenomenon in a command zone, in the order the view lists them.</summary>
    public static IReadOnlyList<FaceUpPlane> FaceUpPlanes(PlayerView view)
    {
        var result = new List<FaceUpPlane>();
        foreach (var zone in view.Zones)
        {
            if (zone.Zone.Kind != ZoneKind.CommandZone || zone.Zone.Owner is not { } owner) continue;
            foreach (var reference in zone.Cards)
            {
                if (!reference.Revealed || reference.Name is not { Length: > 0 } name) continue;
                if (PlanechaseCatalogue.Find(name) is not { } printed) continue;
                if (result.Any(plane => plane.Id == reference.Id)) continue;
                result.Add(new FaceUpPlane(reference.Id, printed.Name, owner, printed.IsPhenomenon,
                    printed.TypeLine, printed.PlanarType, printed.OracleText));
            }
        }
        return result;
    }

    /// <summary>
    /// Each player's planar deck by its public count, in seat order. Empty when the view holds no planar deck,
    /// which is every game without Planechase.
    /// </summary>
    public static IReadOnlyList<PlanarDeckCount> PlanarDecks(PlayerView view)
    {
        var counts = new Dictionary<PlayerId, int>();
        foreach (var zone in view.Zones)
            if (zone.Zone.Kind == ZoneKind.PlanarDeck && zone.Zone.Owner is { } owner)
                counts[owner] = counts.GetValueOrDefault(owner) + Math.Max(0, zone.Count);
        return view.Players.Where(player => counts.ContainsKey(player.Id))
            .Select(player => new PlanarDeckCount(player.Id, player.DisplayName, counts[player.Id])).ToArray();
    }

    /// <summary>Whether the view shows a Planechase game at all: a face-up planar card or a planar deck.</summary>
    public static bool IsPlanechase(PlayerView view) =>
        view.Zones.Any(zone => zone.Zone.Kind == ZoneKind.PlanarDeck) || FaceUpPlanes(view).Count > 0;

    /// <summary>
    /// The viewer's one received planar-die offer (CR 901.9), the exact instance from the view, or null when
    /// there is none or more than one (two offers would be a choice the plaque cannot speak for).
    /// </summary>
    public static LegalAction? RollOffer(PlayerView view)
    {
        if (view.Outcome is not null) return null;
        LegalAction? found = null;
        foreach (var offer in view.LegalActions)
        {
            if (!IsRoll(offer) || offer.Action.Player != view.Viewer) continue;
            if (found is not null) return null;
            found = offer;
        }
        return found;
    }

    /// <summary>Whether an offer is the planar-die special action.</summary>
    public static bool IsRoll(LegalAction offer) =>
        offer.Action is TakeSpecialAction { PermissionId: MagicPlanechase.RollPermission };

    /// <summary>
    /// A saved host selection as it may still be sent: names the rules no longer run are dropped, and a
    /// selection that is then no valid planar deck becomes the automatic one (empty).
    /// </summary>
    public static IReadOnlyList<string> UsableSelection(IEnumerable<string>? saved)
    {
        if (saved is null) return Array.Empty<string>();
        var implemented = MagicPlanechase.Implemented;
        var names = saved.Where(name => implemented.Contains(name, StringComparer.Ordinal))
            .Distinct(StringComparer.Ordinal).ToArray();
        return MagicPlanechase.ValidateSelection(names) is null ? Canonical(names) : Array.Empty<string>();
    }

    /// <summary>The names in the order of <see cref="MagicPlanechase.Implemented"/>; unknown names last, as given.</summary>
    public static IReadOnlyList<string> Canonical(IEnumerable<string> names)
    {
        var implemented = MagicPlanechase.Implemented;
        return names.Distinct(StringComparer.Ordinal)
            .OrderBy(name => implemented.Contains(name, StringComparer.Ordinal) ? IndexOf(implemented, name) : int.MaxValue)
            .ToArray();
    }

    private static int IndexOf(IReadOnlyList<string> names, string name)
    {
        for (var i = 0; i < names.Count; i++)
            if (string.Equals(names[i], name, StringComparison.Ordinal)) return i;
        return -1;
    }
}

/// <summary>
/// The host's draft in the plane picker: which implemented cards are checked. Empty means the automatic
/// planar decks. Validity is the rules' own <see cref="MagicPlanechase.ValidateSelection"/>, never a copy.
/// </summary>
public sealed class PlanechaseSelectionDraft
{
    private readonly HashSet<string> _selected = new(StringComparer.Ordinal);
    private readonly IReadOnlyList<string> _offered;

    /// <param name="initial">The selection to start from; names this table cannot play are left out.</param>
    /// <param name="sharedTeamTurns">Whether the table shares team turns (only the team planes are offered there).</param>
    public PlanechaseSelectionDraft(IEnumerable<string>? initial = null, bool sharedTeamTurns = false)
    {
        SharedTeamTurns = sharedTeamTurns;
        _offered = PlanechasePresentation.Offered(sharedTeamTurns);
        foreach (var name in initial ?? Array.Empty<string>())
            if (_offered.Contains(name, StringComparer.Ordinal)) _selected.Add(name);
    }

    /// <summary>Whether the draft is for a table whose teams share their turns.</summary>
    public bool SharedTeamTurns { get; }

    /// <summary>The names this draft can hold (<see cref="PlanechasePresentation.Offered"/>).</summary>
    public IReadOnlyList<string> Offered => _offered;

    /// <summary>The checked names in catalogue order: what Confirm hands back and the form sends.</summary>
    public IReadOnlyList<string> Selected => PlanechasePresentation.Canonical(_selected);

    public int Count => _selected.Count;

    public bool Automatic => _selected.Count == 0;

    public int Phenomena => _selected.Count(name => PlanechaseCatalogue.Find(name)?.IsPhenomenon == true);

    public bool Contains(string name) => _selected.Contains(name);

    /// <summary>Checks or unchecks one card; a name the rules cannot run at this table is ignored.</summary>
    public void Set(string name, bool selected)
    {
        if (!selected) { _selected.Remove(name); return; }
        if (_offered.Contains(name, StringComparer.Ordinal)) _selected.Add(name);
    }

    /// <summary>Back to the automatic planar decks.</summary>
    public void Clear() => _selected.Clear();

    /// <summary>
    /// The rules' English sentence why this is no planar deck, or null (automatic is always valid). The draft holds only
    /// names its table can play (<see cref="Offered"/>), so the team rule of CR 901.12c never has anything to refuse here;
    /// the form names a stale selection's team problem itself.
    /// </summary>
    public string? Problem => MagicPlanechase.ValidateSelection(Selected);

    public bool CanConfirm => Problem is null;
}
