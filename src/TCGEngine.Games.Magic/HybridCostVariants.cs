// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;
using System.Text.RegularExpressions;

namespace TCGEngine.Games.Magic;

/// <summary>
/// An activation whose cost prints two-color hybrid symbols ("{R/W}{R/W}{R/W}{R/W}, {T}, Sacrifice ~: Draw two cards."): each
/// hybrid symbol is paid with either of its colors (CR 107.4e, 601.2f). The ability is read once per color split, each variant
/// an ordinary colored cost with the printed text, so payment, offers, replay and restore use the existing mana path.
/// </summary>
internal static partial class HybridCostVariants
{
    private const int MaximumVariants = 9;

    // Printed {R/W}, and {RW} in the older catalogue rows.
    [GeneratedRegex(@"\{(?<a>[WUBRG])/?(?<b>[WUBRG])\}", RegexOptions.CultureInvariant)]
    private static partial Regex HybridSymbol();

    internal static IReadOnlyList<ICardAbility>? Read(XmageCard card, string line, Func<XmageCard, string, ICardAbility?> reader)
    {
        var colon = line.IndexOf(':');
        if (colon <= 0) return null;
        var cost = line[..colon];
        var body = line[colon..];
        // "({W/P} can be paid with either {W} or 2 life.)" is reminder text.
        body = Regex.Replace(body, @"\s*\([^()]*can be paid with[^()]*\)\s*\z", string.Empty);
        if (PhyrexianSymbol().IsMatch(cost) && !HybridSymbol().IsMatch(cost) && !PhyrexianSymbol().IsMatch(body))
            return ReadPhyrexian(card, line, cost, body, reader);
        if (HybridSymbol().IsMatch(body)) return null;
        var symbols = HybridSymbol().Matches(cost);
        if (symbols.Count == 0) return null;
        if (symbols.Any(symbol => symbol.Groups["a"].Value == symbol.Groups["b"].Value)) return null;
        var pairs = symbols.GroupBy(symbol => symbol.Groups["a"].Value + symbol.Groups["b"].Value)
            .Select(group => (Symbol: group.Key, Count: group.Count())).ToArray();
        var variants = 1;
        foreach (var pair in pairs) variants *= pair.Count + 1;
        if (variants > MaximumVariants) return null;
        var at = symbols[0].Index;
        var plain = HybridSymbol().Replace(cost, string.Empty);
        var before = HybridSymbol().Replace(cost[..at], string.Empty);
        var after = plain[before.Length..];
        var read = new List<ICardAbility>();
        foreach (var split in Splits(pairs, 0))
        {
            var concrete = before + split + after;
            if (reader(card, concrete + body) is not ActivatedAbility { IsManaAbility: false } ability) return null;
            read.Add(new ActivatedAbility(ability.Id, ability.Name, ability.Costs, ability.Targets, ability.Effects, line.Trim(),
                ability.CanActivateOnSelf, ability.Activation, ability.IsManaAbility));
        }
        return read;
    }

    // Phyrexian mana {W/P} (also printed {WP}) in an activation cost: each symbol is paid with its color or with 2 life
    // (CR 107.4f). One variant per number of symbols paid with life, the life added to the cost as "Pay N life".
    [GeneratedRegex(@"\{(?<c>[WUBRG])/?P\}", RegexOptions.CultureInvariant)]
    private static partial Regex PhyrexianSymbol();

    private static IReadOnlyList<ICardAbility>? ReadPhyrexian(XmageCard card, string line, string cost, string body,
        Func<XmageCard, string, ICardAbility?> reader)
    {
        var symbols = PhyrexianSymbol().Matches(cost);
        var pairs = symbols.GroupBy(symbol => symbol.Groups["c"].Value).Select(group => (Color: group.Key, Count: group.Count())).ToArray();
        var variants = 1;
        foreach (var pair in pairs) variants *= pair.Count + 1;
        if (variants > MaximumVariants || cost.Contains("Pay ", StringComparison.OrdinalIgnoreCase)) return null;
        var at = symbols[0].Index;
        var plain = PhyrexianSymbol().Replace(cost, string.Empty);
        var before = PhyrexianSymbol().Replace(cost[..at], string.Empty);
        var after = plain[before.Length..].TrimStart(',', ' ');
        var read = new List<ICardAbility>();
        foreach (var (mana, life) in PhyrexianSplits(pairs, 0))
        {
            var parts = new List<string>();
            if (before.TrimEnd(',', ' ') + mana is { Length: > 0 } head) parts.Add(head);
            if (after.Length > 0) parts.Add(after);
            if (life > 0) parts.Add($"Pay {life} life");
            if (parts.Count == 0) return null;
            if (reader(card, string.Join(", ", parts) + body) is not ActivatedAbility { IsManaAbility: false } ability) return null;
            read.Add(new ActivatedAbility(ability.Id, ability.Name, ability.Costs, ability.Targets, ability.Effects, line.Trim(),
                ability.CanActivateOnSelf, ability.Activation, ability.IsManaAbility));
        }
        return read;
    }

    private static IEnumerable<(string Mana, int Life)> PhyrexianSplits((string Color, int Count)[] pairs, int index)
    {
        if (index == pairs.Length)
        {
            yield return (string.Empty, 0);
            yield break;
        }
        var (color, count) = pairs[index];
        foreach (var (mana, life) in PhyrexianSplits(pairs, index + 1))
            for (var paid = count; paid >= 0; paid--)
                yield return (string.Concat(Enumerable.Repeat("{" + color + "}", paid)) + mana, life + 2 * (count - paid));
    }

    // Every way to pay the hybrid symbols: for each symbol kind, how many are paid with its first color.
    private static IEnumerable<string> Splits((string Symbol, int Count)[] pairs, int index)
    {
        if (index == pairs.Length)
        {
            yield return string.Empty;
            yield break;
        }
        var (symbol, count) = pairs[index];
        var first = "{" + symbol[0] + "}";
        var second = "{" + symbol[1] + "}";
        foreach (var rest in Splits(pairs, index + 1))
            for (var firsts = count; firsts >= 0; firsts--)
                yield return string.Concat(Enumerable.Repeat(first, firsts)) + string.Concat(Enumerable.Repeat(second, count - firsts)) + rest;
    }
}
