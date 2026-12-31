// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Client.Presentation;

// Magic's parts of the HUD: commander damage on the seat buttons, and the captions of its public counters.
public static partial class PlayerHudPresentation
{
    static partial void GameSeatNotes(PlayerView view, PlayerViewEntry player, string score, string? gameId,
        Func<string, object[], string> text, ref (string Score, string Tooltip, string Badge) notes)
    {
        if (gameId == "magic") notes = CommanderDamage(view, player, score, gameId, text);
    }

    static partial void GameCounterKeys(ref IReadOnlyDictionary<string, string>? keys) => keys = MagicCounterKeys;

    public static (string Score, string Tooltip, string Badge) CommanderDamage(PlayerView view, PlayerViewEntry player,
        string score, string? gameId, Func<string, object[], string> text)
    {
        if (gameId != "magic" || player.PublicCounters is null || player.PublicCounters.Any(counter => counter is null))
            return (score, string.Empty, string.Empty);
        var counters = player.PublicCounters.Where(counter => counter.Kind == "magic.commander.damage")
            .OrderByDescending(counter => counter.Amount).ThenBy(counter => counter.Source.Value).ToArray();
        if (counters.Length == 0 || counters.Any(counter => !counter.Source.IsValid || counter.Amount <= 0 || counter.Limit <= 0)
            || counters.Select(counter => counter.Source).Distinct().Count() != counters.Length
            || counters.Any(counter => counter.Limit != counters[0].Limit)) return (score, string.Empty, string.Empty);

        var lines = counters.Select(counter =>
        {
            var references = view.Zones.SelectMany(zone => zone.Cards.Where(card => card.Id == counter.Source)
                .Select(card => (zone.Zone.Kind, Card: card))).ToArray();
            var known = view.AllKnownCards.Where(card => card.Id == counter.Source).ToArray();
            var disclosed = references.Length > 0 && references.All(reference => reference.Card.Revealed
                && reference.Kind is ZoneKind.Battlefield or ZoneKind.CommandZone or ZoneKind.Exile or ZoneKind.Graveyard or ZoneKind.Stack)
                && known.Length == 1 && !string.IsNullOrWhiteSpace(known[0].Name)
                && references.All(reference => string.Equals(reference.Card.Name, known[0].Name, StringComparison.Ordinal));
            var source = disclosed
                ? text("match.commander_damage.named_source", [known[0].Name, counter.Source.Value])
                : text("match.commander_damage.unknown_source", [counter.Source.Value]);
            return text("match.commander_damage.row", [source, counter.Amount, counter.Limit]);
        });
        // Only summarize; never combine sources or apply the loss rule on the client. The module supplies each limit.
        return (text("match.commander_damage.summary", [score, counters[0].Amount, counters[0].Limit]),
            text("match.commander_damage.heading", []) + "\n" + string.Join("\n", lines),
            text("match.commander_damage.badge", [counters[0].Amount, counters[0].Limit]));
    }

    /// <summary>The counters and ranks a Magic player holds, with the catalogue key of their caption.</summary>
    private static IReadOnlyDictionary<string, string> MagicCounterKeys { get; } = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
    {
        ["poison"] = "match.hud.magic.poison", ["energy"] = "match.hud.magic.energy", ["experience"] = "match.hud.magic.experience",
        ["rad"] = "match.hud.magic.rad", ["magic.speed"] = "match.hud.magic.speed",
    };

}
