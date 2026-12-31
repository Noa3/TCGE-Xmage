// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>Produces one mana of each of two different chosen colors.</summary>
internal sealed class AddDistinctManaPairEffect : EffectComponent
{
    private static readonly IReadOnlyDictionary<string, (MagicColors First, MagicColors Second)> Pairs =
        (from first in AddAnyManaEffect.AllColours.Select((color, index) => (Color: color, Index: index))
         from second in AddAnyManaEffect.AllColours.Skip(first.Index + 1)
         select (Key: $"{{{first.Color.Letter()}}}{{{second.Letter()}}}", First: first.Color, Second: second))
        .ToDictionary(pair => pair.Key, pair => (pair.First, pair.Second), StringComparer.Ordinal);

    public override string Id => "magic.add-distinct-mana-pair";
    public override string Describe() => "Add two mana of different colors";

    // The unordered pair is one atomic choice. Use the same key for the offered command and its symbol display.
    internal static IEnumerable<string> Choices => Pairs.Keys;
    internal static bool TryPair(IReadOnlyList<string>? modes, out (MagicColors First, MagicColors Second) pair)
    {
        pair = default;
        return modes is [string key] && Pairs.TryGetValue(key, out pair);
    }

    public override void Resolve(EffectContext context)
    {
        if (!TryPair(context.Resolution.ChosenModes, out var pair))
            throw new InvalidOperationException("A distinct-color mana ability requires its announced pair.");
        MagicMana.AddProduced(context.State, context.Controller, context.Resolution.Source, pair.First, 1, context.Runtime);
        MagicMana.AddProduced(context.State, context.Controller, context.Resolution.Source, pair.Second, 1, context.Runtime);
    }
}
