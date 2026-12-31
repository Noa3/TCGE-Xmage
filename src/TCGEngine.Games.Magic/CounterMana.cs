// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using System.Globalization;
using System.Text.RegularExpressions;
using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>
/// Storage and battery mana abilities (CR 605.1a, 602.2b): "{T}, Remove X storage counters from ~: Add X mana in any combination
/// of {R} and/or {W}.", "{T}, Remove any number of storage counters from ~: Add {W} for each storage counter removed this way.",
/// "{T}, Remove any number of charge counters from ~: Add {B}, then add an additional {B} for each charge counter removed this
/// way." The number of counters is announced with the activation (<c>x:N</c>, as XCostActivation), and for two colors the
/// split too (<c>split:N</c>, the amount of the first color); one offer per announcement.
/// </summary>
internal static partial class CounterMana
{
    internal const string SplitPrefix = "split:";

    [GeneratedRegex(@"\A(?<cost>.+?), Remove (?<n>X|any number of) (?<kind>storage|charge) counters from (?<who>.+?): Add (?<body>.+?)\.\z", RegexOptions.CultureInvariant)]
    private static partial Regex Line();

    [GeneratedRegex(@"\AX mana in any combination of \{(?<a>[WUBRG])\} and/or \{(?<b>[WUBRG])\}\z", RegexOptions.CultureInvariant)]
    private static partial Regex TwoColors();

    [GeneratedRegex(@"\A\{(?<c>[WUBRGC])\} for each (?:storage|charge) counter removed this way\z", RegexOptions.CultureInvariant)]
    private static partial Regex PerCounter();

    [GeneratedRegex(@"\A\{(?<c>[WUBRGC])\}, then add an additional \{(?<d>[WUBRGC])\} for each (?:storage|charge) counter removed this way\z", RegexOptions.CultureInvariant)]
    private static partial Regex OnePlusPerCounter();

    internal static ActivatedAbility? Read(XmageCard card, string text, Func<string, IReadOnlyList<ICost>?> readCosts)
    {
        if (Line().Match(text.Trim()) is not { Success: true } match) return null;
        var who = match.Groups["who"].Value;
        if (who != card.Name && who is not ("this land" or "this artifact")) return null;
        var any = match.Groups["n"].Value != "X";
        var body = match.Groups["body"].Value;
        CounterManaEffect? effect = null;
        if (!any && TwoColors().Match(body) is { Success: true } two)
            effect = new CounterManaEffect([Colour(two.Groups["a"].Value), Colour(two.Groups["b"].Value)], 0);
        else if (!any && body is "{X}" or "{x}")
            effect = new CounterManaEffect([MagicColors.Colorless], 0);
        else if (any && PerCounter().Match(body) is { Success: true } per)
            effect = new CounterManaEffect([Colour(per.Groups["c"].Value)], 0);
        else if (any && OnePlusPerCounter().Match(body) is { Success: true } plus && plus.Groups["c"].Value == plus.Groups["d"].Value)
            effect = new CounterManaEffect([Colour(plus.Groups["c"].Value)], 1);
        if (effect is null || readCosts(match.Groups["cost"].Value) is not { Count: > 0 } costs) return null;
        return new ActivatedAbility($"{card.Id}:counter_mana", effect.Describe(),
            [.. costs, new AnnouncedCountersCost(match.Groups["kind"].Value, effect.Base == 1)], [], [effect], text.Trim(), isManaAbility: true);
    }

    internal static MagicColors Colour(string letter) => letter switch
    {
        "W" => MagicColors.White, "U" => MagicColors.Blue, "B" => MagicColors.Black, "R" => MagicColors.Red, "G" => MagicColors.Green,
        _ => MagicColors.Colorless,
    };

    internal static bool TryReadSplit(IReadOnlyList<string>? modes, out int split)
    {
        split = 0;
        return modes?.FirstOrDefault(mode => mode.StartsWith(SplitPrefix, StringComparison.Ordinal)) is { } chosen
            && int.TryParse(chosen.AsSpan(SplitPrefix.Length), NumberStyles.None, CultureInfo.InvariantCulture, out split)
            && chosen == SplitPrefix + split.ToString(CultureInfo.InvariantCulture);
    }

    /// <summary>One offer per number of counters the source has (and per split for two colors).</summary>
    internal static IEnumerable<ActivateAbilityAction> Expand(MatchState state, ActivatedAbility ability, ActivateAbilityAction action)
    {
        if (ability.Costs.OfType<AnnouncedCountersCost>().FirstOrDefault() is not { } cost
            || ability.Effects is not [CounterManaEffect effect])
        {
            yield return action;
            yield break;
        }
        if (state.Cards.TryGet(action.Card) is not { } source) yield break;
        var most = Math.Min(source.CounterTotal(cost.Kind), 20);
        for (var x = cost.AllowsZero ? 0 : 1; x <= most; x++)
        {
            var announced = action with { ChosenModes = [.. action.ChosenModes, XCostActivation.Prefix + x.ToString(CultureInfo.InvariantCulture)] };
            if (effect.Colors.Count == 1) { yield return announced; continue; }
            for (var first = x; first >= 0; first--)
                yield return announced with { ChosenModes = [.. announced.ChosenModes, SplitPrefix + first.ToString(CultureInfo.InvariantCulture)] };
        }
    }

    /// <summary>Null when the announcement fits the source's counters, otherwise why not.</summary>
    internal static string? Error(CardInstance source, ActivatedAbility ability, IReadOnlyList<string>? modes)
    {
        if (ability.Costs.OfType<AnnouncedCountersCost>().FirstOrDefault() is not { } cost) return null;
        if (!XCostActivation.TryRead(modes, out var x) || x < (cost.AllowsZero ? 0 : 1)) return "Announce how many counters to remove.";
        if (source.CounterTotal(cost.Kind) < x) return "This activation needs more counters on it to remove.";
        if (ability.Effects is [CounterManaEffect { Colors.Count: 2 }] && (!TryReadSplit(modes, out var split) || split > x))
            return "Choose how much of each color to add.";
        return null;
    }
}

/// <summary>"Remove X / any number of &lt;kind&gt; counters from ~": the announced number (<c>x:N</c>) of counters, paid from the source.</summary>
internal sealed record AnnouncedCountersCost(string Kind, bool AllowsZero) : ICost
{
    public string ResourceType => string.Empty;
    public int Amount => 0;
    public string Describe() => $"remove X {Kind} counters";

    internal void Pay(CardInstance source, IReadOnlyList<string>? modes)
    {
        if (!XCostActivation.TryRead(modes, out var x) || x < 0) throw new InvalidOperationException("The number of counters must be announced.");
        if (x > 0) new RemoveCountersCost(Kind, x).Pay(source);
    }
}

/// <summary>The mana of a storage or battery ability: Base plus the announced number, of one color or split between two.</summary>
internal sealed class CounterManaEffect(IReadOnlyList<MagicColors> colors, int @base) : EffectComponent
{
    internal IReadOnlyList<MagicColors> Colors { get; } = colors;
    internal int Base { get; } = @base;
    public override string Id => $"counter-mana:{string.Join("/", Colors.Select(color => color.Letter()))}:{Base}";
    public override string Describe() => Colors.Count == 2
        ? $"add X mana in any combination of {{{Colors[0].Letter()}}} and/or {{{Colors[1].Letter()}}}"
        : Base == 1 ? $"add {{{Colors[0].Letter()}}} plus {{{Colors[0].Letter()}}} for each counter removed" : $"add {{{Colors[0].Letter()}}} for each counter removed";

    public override void Resolve(EffectContext ctx)
    {
        if (!XCostActivation.TryRead(ctx.Resolution.ChosenModes, out var x) || x < 0) return;
        var total = Base + x;
        if (Colors.Count == 2)
        {
            var first = CounterMana.TryReadSplit(ctx.Resolution.ChosenModes, out var split) ? Math.Clamp(split, 0, total) : total;
            if (first > 0) MagicMana.AddProduced(ctx.State, ctx.Controller, ctx.Resolution.Source, Colors[0], first, ctx.Runtime);
            if (total - first > 0) MagicMana.AddProduced(ctx.State, ctx.Controller, ctx.Resolution.Source, Colors[1], total - first, ctx.Runtime);
        }
        else if (total > 0) MagicMana.AddProduced(ctx.State, ctx.Controller, ctx.Resolution.Source, Colors[0], total, ctx.Runtime);
        ctx.Log($"{ctx.Controller} adds {total} mana.");
    }
}
