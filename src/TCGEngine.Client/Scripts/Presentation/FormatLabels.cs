// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Games.Magic;

namespace TCGEngine.Client.Presentation;

/// <summary>
/// The one place that maps a format id to the localization key naming it on a shelf.
/// </summary>
/// <remarks>
/// <para>
/// <b>The mapping is derived from the modules' published sets, not from a list of names here.</b>
/// A list of names here once fell behind the formats registered later, which then printed their raw id in the
/// lobby. A name is looked up where names are authoritative: each game module's own format list. A format a
/// module publishes therefore has a label key by construction, and the only thing that can still be missing is
/// the key inside the locale catalogues, which the catalogue tests check in all five languages.
/// </para>
/// <para>
/// The key shape is the established one: the id with its dashes replaced by underscores, under
/// <c>lobby.format.</c>. Each game builds its keys from its own literal start, so an edition's catalogue keeps
/// only the names of the formats it carries.
/// </para>
/// </remarks>
public static class FormatLabels
{
    /// <summary>
    /// The localization key naming this format, or null when no game module publishes a format of
    /// that name — an id the client has never seen, which the lobby keeps printing literally.
    /// </summary>
    public static string? LabelKey(string? formatId)
    {
        var id = formatId?.ToLowerInvariant();
        if (string.IsNullOrEmpty(id))
            return null;

        var key = id.Replace('-', '_');
        if (MagicFormat.ByName(id) is not null) return "lobby.format." + key;
        return null;
    }

    /// <summary>
    /// The order a player reads the formats in: each game's formats as a group, in the order the games registered,
    /// with a game's most-asked formats first. Within a group the server's own order stays.
    /// </summary>
    public static string[] Shelved(IEnumerable<string> formats) => formats.Distinct().OrderBy(Shelf).ToArray();

    private static int Shelf(string id)
    {
        if (id == MagicFormat.Constructed.Name) return 0;
        if (id == MagicFormat.Commander.Name) return 1;
        if (MagicFormat.ByName(id) is not null) return 2;
        return 5;
    }

    /// <summary>
    /// The localization key naming a Magic format in the deck workshop's format selector and on the deck folder's
    /// rows, or null for an id the Magic module does not publish.
    /// </summary>
    /// <remarks>
    /// The workshop names the game in a selector of its own, so its format names leave the game out (the lobby's
    /// labels read "Magic · Commander"). The shape follows the workshops' own format keys:
    /// <c>deck_magic.format.</c> and the id with its dashes replaced by underscores. Like <see cref="LabelKey"/> it is
    /// derived from <see cref="MagicFormat.All"/>, so a format the module adds has a key by construction and only the
    /// catalogue entry can be missing, which MagicFormatLabelCatalogueTests checks in all five languages.
    /// </remarks>
    public static string? WorkshopKey(string? formatId)
    {
        var id = formatId?.ToLowerInvariant();
        return string.IsNullOrEmpty(id) || MagicFormat.ByName(id) is null ? null : "deck_magic.format." + id.Replace('-', '_');
    }

    /// <summary>The Magic formats the deck workshop's format selector offers, Constructed first.</summary>
    /// <remarks>
    /// Every published format except the Limited event formats (<see cref="MagicLimitedFormats.IsEventFormat"/>): their
    /// decks are built from the pool the event deals (CR 100.2b), a plain room refuses those formats, and the client has
    /// no event screen, so a free deck saved under one could be played nowhere. The older <c>limited</c> and
    /// <c>draft</c> formats are free-deck formats and stay. The selector names each by <see cref="WorkshopKey"/>.
    /// </remarks>
    public static IReadOnlyList<MagicFormat> MagicWorkshopFormats() =>
        MagicFormat.All.Where(f => !MagicLimitedFormats.IsEventFormat(f.Name)).OrderBy(f => f.Name != "constructed").ToArray();
}
