// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Client.Presentation;

/// <summary>Only currently disclosed battlefield details can authorize a decorative creature.</summary>
public static class SpiritFigurePolicy
{
    internal const string SolarPrint = "sol-ring-lea-269";
    private const string SolRingName = "Sol Ring";
    private const string ShivanName = "Shivan Dragon";

    // A commissioned printing has its own identity; it is never inferred from an artifact subtype.
    // Object miniatures follow one illustration and so are bound to the printings that carry it.
    internal static string? ModelKey(CardView? card) => card is { Name: SolRingName, CollectorNumber: "269" }
        && (string.Equals(card.SetCode, "lea", StringComparison.OrdinalIgnoreCase)
            || string.Equals(card.SetCode, "Limited Edition Alpha", StringComparison.OrdinalIgnoreCase))
        ? SolarPrint : CardMiniatureCatalog.KeyFor(card) ?? Archetype(card);

    /// <summary>A model of one printing's illustration, placed on its artwork rather than carried as a topper.</summary>
    internal static bool IsPrintingBound(string key) => key == SolarPrint || CardMiniatureCatalog.Contains(key);

    // The public zone reference must name the same card the printing-bound model depicts.
    private static bool NamedAsModel(string kind, string? name) => kind == SolarPrint ? name == SolRingName
        : CardMiniatureCatalog.CardName(kind) is not { } card || name == card;

    public static string? Archetype(CardView? card)
    {
        if (card?.Types is not { } types || !HasType(types, "Creature")) return null;
        // Keep the retired art study off all printings, including after subtype grants.
        if (card.Name == ShivanName) return null;
        // Generic archetypes retain their existing relative precedence.
        if (HasType(types, "Spirit")) return "spirit";
        if (HasType(types, "Golem")) return "golem";
        return HasType(types, "Thopter") ? "thopter" : null;
    }

    private static bool HasType(IReadOnlyList<string> types, string expected)
    {
        // This lookup also revalidates every live miniature each camera frame.
        for (var i = 0; i < types.Count; i++)
            if (string.Equals(types[i], expected, StringComparison.OrdinalIgnoreCase)) return true;
        return false;
    }

    public static IReadOnlyList<CardInstanceId> Select(PlayerView view, string? gameId, bool enabled, int quality)
    {
        var budget = quality switch { 1 => 3, 2 => 6, _ => 0 };
        if (!enabled || gameId != "magic" || budget == 0 || view.Outcome is not null) return Array.Empty<CardInstanceId>();
        var metadata = view.AllKnownCards.GroupBy(c => c.Id).Where(g => g.Count() == 1)
            .Select(g => g.First()).Where(c => c.Id.Value > 0)
            .ToDictionary(c => c.Id, ModelKey);
        // A second zone reference is ambiguous even if it repeats the same public identity.

        return view.Zones.SelectMany(z => z.Cards.Select(c => (Kind: z.Zone.Kind, Card: c)))
            .GroupBy(row => row.Card.Id).Where(g => g.Count() == 1)
            .Select(g => g.First()).Where(row => row.Kind == ZoneKind.Battlefield && row.Card.Revealed
                && metadata.TryGetValue(row.Card.Id, out var kind) && kind is not null && row.Card.Name != ShivanName
                && NamedAsModel(kind, row.Card.Name))
            .Select(row => row.Card.Id).OrderBy(id => id.Value).Take(budget).ToArray();
    }
}
