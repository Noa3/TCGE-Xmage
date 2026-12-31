// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Games.Magic;
using System.Text.Json;
using TCGEngine.Client.Localization;
using TCGEngine.Core;

namespace TCGEngine.Client.Presentation;

// Public, recipient-owned grants only. A source card in hand, play or the graveyard is not a grant.
internal static class PlayerMonuments
{
    private const string CityKey = "magic.designation.citys-blessing", Prefix = "magic.emblem.";
    internal sealed record Mark(string Id, string Motif, string Name, int Count);
    private static readonly Lazy<Dictionary<string,(string Name,string Motif)>> Catalogue = new(LoadCatalogue);

    private static Dictionary<string,(string Name,string Motif)> LoadCatalogue()
    {
        // Embedded by the game that grants emblems; an edition without that game has no catalogue and no emblem.
        using var stream = typeof(PlayerMonuments).Assembly.GetManifestResourceStream("TCGEngine.Client.EmblemCatalogue.json");
        if (stream is null) return new(StringComparer.Ordinal);
        using var document = JsonDocument.Parse(stream);
        return document.RootElement.EnumerateArray().ToDictionary(e => e.GetProperty("id").GetString()!,
            e => (e.GetProperty("name").GetString()!, e.GetProperty("motif").GetString()!), StringComparer.Ordinal);
    }

    internal const string Crown = "magic.designation.monarch", Lantern = "magic.designation.initiative", Room = "magic.dungeon.undercity.room";
    internal static Mark[] Read(PlayerViewEntry p, bool includeOffices = true)
    {
        if (p.HasLost || p.Resources is not { Count: > 0 }) return [];
        List<Mark>? list = null;
        foreach (var (key,n) in p.Resources) {
            if (n <= 0) continue;
            if (key is Crown or Lantern or Room) {
                if (includeOffices && (key==Room ? n<=9 : n==1))
                    (list ??= []).Add(new(key, key==Crown?"crown":key==Lantern?"lantern":"dungeon", "", n));
                continue;
            }
            if (key == DungeonRules.CurrentKey) {
                if (includeOffices && n is >= 1 and <= 4
                    && p.Resources.TryGetValue(DungeonRules.RoomKeyOf((DungeonRules.DungeonKind)n), out var room) && room >= 1)
                    (list ??= []).Add(new($"{key}:{n}", "dungeon", "", room));
                continue;
            }
            if (key == CityKey) { (list ??= []).Add(new(CityKey,"city","",1)); continue; }
            if (!key.StartsWith(Prefix,StringComparison.Ordinal)) continue;
            var id = key[Prefix.Length..];
            if (id.Length is 0 or > 100 || !id.All(c => char.IsAsciiLetterLower(c) || char.IsAsciiDigit(c) || c=='-')) continue;
            var found = Catalogue.Value.TryGetValue(id,out var entry);
            (list ??= []).Add(new(id, found ? entry.Motif : "seal", found ? entry.Name : "", n));
        }
        return list is null ? [] : list.OrderByDescending(m => m.Id==CityKey).ThenBy(m=>m.Id,StringComparer.Ordinal).ToArray();
    }

    internal static string Offices(IReadOnlyList<Mark> marks)
    {
        bool crown=false, lantern=false;
        foreach(var mark in marks) { crown |= mark.Id==Crown; lantern |= mark.Id==Lantern; }
        return (crown,lantern) switch {
            (true,true) => UiLocalization.Text("match.office.monarch")+" · "+UiLocalization.Text("match.office.initiative"),
            (true,false) => UiLocalization.Text("match.office.monarch"), (false,true) => UiLocalization.Text("match.office.initiative"), _ => "" };
    }
    internal static string Tooltip(IEnumerable<Mark> marks) =>
        string.Concat(marks.Select(m => "\n" + (m.Id switch {
        Crown => UiLocalization.Text("match.office.monarch"), Lantern => UiLocalization.Text("match.office.initiative"),
        Room => UiLocalization.Text("match.office.undercity", UiLocalization.Text($"match.office.room.{m.Count}")),
        CityKey => UiLocalization.Text("match.monument.city"),
        _ when m.Id.StartsWith(DungeonRules.CurrentKey + ":", StringComparison.Ordinal) => DungeonText(m),
        _ => (m.Name.Length>0 ? m.Name : UiLocalization.Text("match.monument.emblem")) + (m.Count>1 ? $" ×{m.Count}" : "")
    })));

    private static string DungeonText(Mark mark)
    {
        var kind = int.Parse(mark.Id[(DungeonRules.CurrentKey.Length + 1)..]);
        var prefix = kind switch { 2 => "madmage", 3 => "tomb", 4 => "lostmine", _ => "" };
        var room = prefix.Length == 0
            ? UiLocalization.Text($"match.office.room.{mark.Count}")
            : UiLocalization.Text($"match.dungeon.{prefix}.room.{mark.Count}");
        return UiLocalization.Text("match.office.dungeon", UiLocalization.Text($"match.office.dungeonname.{kind}"), room);
    }
}
