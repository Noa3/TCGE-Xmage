// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using System.Globalization;
using System.Text.RegularExpressions;
using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>
/// Hybrid mana symbols in a printed mana cost (CR 107.4e): two-color {W/U} (also printed {WU}) is paid with either color,
/// monocolored {2/W} (also {2W}) with its color or two generic mana. The choice is part of announcing the spell
/// (CR 601.2f): a cast offer carries <c>magic.hybrid:&lt;one letter per symbol&gt;</c> in its choices, and the spell's cost is
/// the fixed symbols plus the chosen halves, so payment, replay and restore use the ordinary colored cost.
/// </summary>
internal static partial class HybridMana
{
    internal const string Prefix = "magic.hybrid:";
    private const int MaximumSplits = 16;

    [GeneratedRegex(@"\{(?:(?<a>[WUBRG])/?(?<b>[WUBRG])|2/?(?<m>[WUBRG]))\}", RegexOptions.CultureInvariant)]
    private static partial Regex Symbol();

    [GeneratedRegex(@"\{(?<s>[^}]+)\}", RegexOptions.CultureInvariant)]
    private static partial Regex AnySymbol();

    [GeneratedRegex(@"\{(?:(?<a>[WUBRG])/?(?<b>[WUBRG])|2/?(?<m>[WUBRG])|(?<p>[WUBRG])/P)\}", RegexOptions.CultureInvariant)]
    private static partial Regex ColoredSymbol();

    /// <summary>
    /// The colors the hybrid and Phyrexian symbols of a printed cost give the card (CR 202.2, 107.4e-f): both halves of a two-color
    /// hybrid, the color of a monocolored hybrid and of a Phyrexian symbol. ManaColors leaves these symbols out of the color
    /// requirements, so a card's color adds them here.
    /// </summary>
    internal static IReadOnlyList<string> Colors(string? printed)
    {
        if (printed is null || !printed.Contains('{')) return [];
        var colors = new List<string>();
        foreach (Match symbol in ColoredSymbol().Matches(printed))
            foreach (var group in new[] { "a", "b", "m", "p" })
                if (symbol.Groups[group].Success && ColorName(symbol.Groups[group].Value[0]) is { } name && !colors.Contains(name))
                    colors.Add(name);
        return colors;
    }

    private static string? ColorName(char letter) => letter switch
    {
        'W' => "White", 'U' => "Blue", 'B' => "Black", 'R' => "Red", 'G' => "Green", _ => null,
    };

    /// <summary>The printed colors of a definition: its colored symbols plus its hybrid and Phyrexian ones.</summary>
    internal static IReadOnlyList<string> WithHybridColors(IReadOnlyList<string> manaColors, string? printed) =>
        Colors(printed) is { Count: > 0 } hybrid ? [.. manaColors, .. hybrid.Where(color => !manaColors.Contains(color, StringComparer.OrdinalIgnoreCase))]
            : manaColors;

    internal static bool Has(string? printed) => printed is not null && printed.Contains('{') && Symbol().IsMatch(printed);

    /// <summary>Whether a symbol body (between braces) is a hybrid symbol this reads.</summary>
    internal static bool IsSymbol(ReadOnlySpan<char> body) => Symbol().IsMatch("{" + body.ToString() + "}");

    // The two halves of each hybrid symbol in printed order: a color letter, or '2' for two generic mana.
    private static (char First, char Second)[] Halves(string printed) =>
        Symbol().Matches(printed).Select(match => match.Groups["m"].Success
            ? (match.Groups["m"].Value[0], '2') : (match.Groups["a"].Value[0], match.Groups["b"].Value[0])).ToArray();

    internal static string? ChoiceOf(IReadOnlyList<string>? choices) =>
        choices?.FirstOrDefault(choice => choice.StartsWith(Prefix, StringComparison.Ordinal))?[Prefix.Length..];

    internal static bool IsChoice(string choice) => choice.StartsWith(Prefix, StringComparison.Ordinal);

    /// <summary>The cost for one choice (null choice: the first half of every symbol), or null when the choice does not fit.</summary>
    internal static MagicMana.ManaCost? Cost(string printed, string? choice)
    {
        var halves = Halves(printed);
        choice ??= new string(halves.Select(half => half.First).ToArray());
        if (choice.Length != halves.Length) return null;
        long generic = 0;
        var colors = new List<MagicColors>();
        foreach (Match symbol in AnySymbol().Matches(printed))
        {
            var body = symbol.Groups["s"].Value;
            if (Symbol().IsMatch(symbol.Value)) continue;
            // An announced {X} contributes no fixed symbol here; the cast adds it as generic mana.
            if (body == "X") continue;
            if (body.Length == 1 && ColorOf(body[0]) is { } color) colors.Add(color);
            else if (int.TryParse(body, NumberStyles.None, CultureInfo.InvariantCulture, out var amount)) generic += amount;
            else return null;
        }
        for (var index = 0; index < halves.Length; index++)
        {
            var picked = choice[index];
            if (picked != halves[index].First && picked != halves[index].Second) return null;
            if (picked == '2') generic += 2;
            else colors.Add(ColorOf(picked)!.Value);
        }
        return generic > int.MaxValue / 2 ? null : new MagicMana.ManaCost((int)generic, colors);
    }

    /// <summary>Every distinct way to pay the hybrid symbols, as choice strings (capped).</summary>
    internal static IReadOnlyList<string> Choices(string printed)
    {
        var halves = Halves(printed);
        var seen = new HashSet<string>(StringComparer.Ordinal);
        var result = new List<string>();
        void Walk(int index, string prefix)
        {
            if (result.Count >= MaximumSplits) return;
            if (index == halves.Length)
            {
                var key = new string(prefix.Order().ToArray());
                if (seen.Add(key)) result.Add(prefix);
                return;
            }
            Walk(index + 1, prefix + halves[index].First);
            Walk(index + 1, prefix + halves[index].Second);
        }
        Walk(0, string.Empty);
        return result;
    }

    internal static string Describe(string printed, string choice) => Cost(printed, choice)?.Describe() ?? choice;

    private static MagicColors? ColorOf(char letter) => letter switch
    {
        'W' => MagicColors.White, 'U' => MagicColors.Blue, 'B' => MagicColors.Black, 'R' => MagicColors.Red, 'G' => MagicColors.Green,
        'C' => MagicColors.Colorless, _ => null,
    };
}

public sealed partial class MagicRules
{
    // CR 601.2f: a hybrid cost is announced with how each hybrid symbol is paid; one cast offer per distinct split.
    private IEnumerable<LegalAction> WithHybridOffers(MatchState state, IEnumerable<LegalAction> offers)
    {
        foreach (var offer in offers)
        {
            if (offer.Action is not PlayCardAction play || state.Cards.TryGet(play.Card) is null
                || HybridMana.ChoiceOf(play.ChosenModes) is not null
                || state.Cards.GetDefinition(play.Card).PrintedManaCost is not { } printed || !HybridMana.Has(printed)
                || Morph.IsChosen(play.ChosenModes))
            {
                yield return offer;
                continue;
            }
            foreach (var choice in HybridMana.Choices(printed))
            {
                var split = play with { ChosenModes = [.. play.ChosenModes, HybridMana.Prefix + choice] };
                if (Validate(state, split).Accepted)
                    yield return offer with { Action = split, Label = offer.Label + $" (pay {HybridMana.Describe(printed, choice)})" };
            }
        }
    }
}
