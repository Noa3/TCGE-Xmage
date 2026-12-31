// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Games.Magic;

namespace TCGEngine.Bots;

/// <summary>Bounded fixed-mana planning over supplied resource amounts and source modes, never match state.</summary>
/// <remarks>
/// This is a strategic estimate, not activation, casting or payment permission. Callers supply
/// known fixed production only and group all modes of one physical source together. The already
/// selected source must not appear again among additional sources. Unknown/dynamic production
/// remains the caller's separate conservative policy. The existing source/node budgets are kept.
/// </remarks>
public static class FixedManaFunding
{
    public sealed record Source(IReadOnlyList<IReadOnlyList<AddManaEffect>> Choices);
    private static readonly MagicColors[] ManaTypes = Enum.GetValues<MagicColors>();

    public static long Shortfall(IReadOnlyDictionary<string, int> resources, MagicMana.ManaCost cost,
        IReadOnlyList<AddManaEffect>? production = null)
    {
        ArgumentNullException.ThrowIfNull(resources);
        long missingSpecific = 0, remaining = 0;
        foreach (var type in ManaTypes)
        {
            long available = Math.Max(0, resources.GetValueOrDefault(type.ResourceKey()));
            if (production is not null)
                foreach (var effect in production)
                    if (effect.Color == type) available += effect.Amount;
            var required = cost.Colors.Count(color => color == type);
            missingSpecific += Math.Max(0, required - available);
            remaining += Math.Max(0, available - required);
        }
        return missingSpecific + Math.Max(0, (long)cost.Value - remaining);
    }

    public static bool CanComplete(IReadOnlyDictionary<string, int> resources, MagicMana.ManaCost cost,
        IReadOnlyList<AddManaEffect> selectedProduction, IReadOnlyList<Source> additionalSources)
    {
        ArgumentNullException.ThrowIfNull(resources);
        ArgumentNullException.ThrowIfNull(selectedProduction);
        ArgumentNullException.ThrowIfNull(additionalSources);
        if (additionalSources.Count > 64) return false;
        var groups = additionalSources.ToList();
        groups.Sort((left, right) => left.Choices.Count.CompareTo(right.Choices.Count));
        var produced = selectedProduction.ToList();
        var visited = new HashSet<string>(StringComparer.Ordinal);
        var nodes = 0;
        bool Search(int index)
        {
            var missing = Shortfall(resources, cost, produced);
            if (missing == 0) return true;
            if (++nodes > 4096 || index >= groups.Count) return false;
            var key = index + ":" + string.Join(",", ManaTypes.Select(color =>
                produced.Where(effect => effect.Color == color).Sum(effect => (long)effect.Amount)));
            if (!visited.Add(key)) return false;
            foreach (var choice in groups[index].Choices)
            {
                var previousCount = produced.Count;
                produced.AddRange(choice);
                var complete = Shortfall(resources, cost, produced) < missing && Search(index + 1);
                produced.RemoveRange(previousCount, produced.Count - previousCount);
                if (complete) return true;
            }
            return Search(index + 1);
        }
        return Search(0);
    }
}
