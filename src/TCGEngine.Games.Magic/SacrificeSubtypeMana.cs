// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using System.Globalization;
using System.Text.RegularExpressions;
using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>
/// Sacrifice-a-subtype mana abilities (CR 605.1a): "{T}, Sacrifice a Forest: Add three mana in
/// any combination of {R} and/or {G}." (Goblin Clearcutter, Orcish Lumberjack). The color split
/// is announced with the activation (<c>split:N</c>, the amount of the first color), one offer
/// per split — the counter lands' announcement shape (CounterMana).
/// </summary>
internal static partial class SacrificeSubtypeMana
{
    [GeneratedRegex(@"\A(?<cost>.+?): Add (?<n>one|two|three|four|five|\d+) mana in any combination of \{(?<a>[WUBRG])\} and/or \{(?<b>[WUBRG])\}\.\z",
        RegexOptions.CultureInvariant)]
    private static partial Regex Line();

    internal static ActivatedAbility? Read(XmageCard card, string text, Func<string, IReadOnlyList<ICost>?> readCosts)
    {
        if (Line().Match(text.Trim()) is not { Success: true } match) return null;
        var amount = match.Groups["n"].Value switch
        {
            "one" => 1, "two" => 2, "three" => 3, "four" => 4, "five" => 5,
            var digits when int.TryParse(digits, NumberStyles.None, CultureInfo.InvariantCulture, out var parsed) => parsed,
            _ => 0,
        };
        if (amount <= 0 || readCosts(match.Groups["cost"].Value) is not { Count: > 0 } costs
            || !costs.Any(cost => cost is SacrificeSubtypeActivationCost)) return null;
        var effect = new SacrificeSplitManaEffect(
            [CounterMana.Colour(match.Groups["a"].Value), CounterMana.Colour(match.Groups["b"].Value)], amount);
        return new ActivatedAbility($"{card.Id}:sacrifice-mana", effect.Describe(),
            costs, [], [effect], text.Trim(), isManaAbility: true);
    }

    internal static bool SupportsSelected(CardDefinition card, ActivatedAbility ability) =>
        ability.Id == card.Id + ":sacrifice-mana"
        && ability is { IsManaAbility: true, Targets.Count: 0, Activation.Count: 0, Text: var text,
            Effects: [SacrificeSplitManaEffect effect] }
        && Line().Match(text) is { Success: true } match
        && effect.Amount == AmountOf(match.Groups["n"].Value)
        && effect.Colors.SequenceEqual([CounterMana.Colour(match.Groups["a"].Value), CounterMana.Colour(match.Groups["b"].Value)])
        && ability.Costs.Any(cost => cost is SacrificeSubtypeActivationCost);

    private static int AmountOf(string word) => word switch
    {
        "one" => 1, "two" => 2, "three" => 3, "four" => 4, "five" => 5,
        var digits when int.TryParse(digits, NumberStyles.None, CultureInfo.InvariantCulture, out var parsed) => parsed,
        _ => 0,
    };

    /// <summary>One offer per color split of the fixed amount.</summary>
    internal static IEnumerable<ActivateAbilityAction> Expand(MatchState state, ActivatedAbility ability, ActivateAbilityAction action)
    {
        if (ability.Effects is not [SacrificeSplitManaEffect effect])
        {
            yield return action;
            yield break;
        }
        for (var split = effect.Amount; split >= 0; split--)
            yield return action with
            {
                ChosenModes = [.. action.ChosenModes, CounterMana.SplitPrefix + split.ToString(CultureInfo.InvariantCulture)],
            };
    }

    internal static string? Error(CardInstance source, ActivatedAbility ability, IReadOnlyList<string>? modes)
    {
        if (ability.Effects is not [SacrificeSplitManaEffect effect]) return null;
        if (!CounterMana.TryReadSplit(modes, out var split) || split > effect.Amount)
            return "Choose how much of each color to add.";
        return null;
    }
}

/// <summary>"Add N mana in any combination of {A} and/or {B}": the announced split decides the colors.</summary>
internal sealed class SacrificeSplitManaEffect(IReadOnlyList<MagicColors> colors, int amount) : EffectComponent
{
    internal IReadOnlyList<MagicColors> Colors { get; } = colors;
    internal int Amount { get; } = amount;

    public override string Id => $"sacrifice-mana:{string.Join("/", Colors.Select(color => color.Letter()))}:{Amount}";
    public override string Describe() =>
        $"add {Amount} mana in any combination of {{{Colors[0].Letter()}}} and/or {{{Colors[1].Letter()}}}";

    public override void Resolve(EffectContext context)
    {
        var first = CounterMana.TryReadSplit(context.Resolution.ChosenModes, out var split)
            ? Math.Clamp(split, 0, Amount) : Amount;
        if (first > 0)
            MagicMana.AddProduced(context.State, context.Controller, context.Resolution.Source, Colors[0], first, context.Runtime);
        if (Amount - first > 0)
            MagicMana.AddProduced(context.State, context.Controller, context.Resolution.Source, Colors[1], Amount - first, context.Runtime);
        context.Log($"{context.Controller} adds {Amount} mana.");
    }
}
