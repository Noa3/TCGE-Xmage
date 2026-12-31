// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using System.Globalization;
using System.Numerics;
using System.Text.RegularExpressions;
using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>
/// Phyrexian mana (CR 107.4f): a "{B/P}" (catalogue "{BP}") symbol may be paid with one mana of
/// its colour or 2 life. The choice is announced per symbol as a mask in the cast's modes
/// (magic.phyrexian-life:&lt;mask&gt;, bit i set = the i-th phyrexian symbol is paid with life);
/// SpellCostFor drops life-paid symbols from the mana cost and CompleteSpellCast pays the life.
/// </summary>
internal static partial class PhyrexianMana
{
    internal const string ChoicePrefix = "magic.phyrexian-life:";

    [GeneratedRegex(@"\{(?<color>[WUBRG])(?:P|/P)\}")]
    private static partial Regex Symbol();

    /// <summary>The phyrexian colours in printed order, or null when the cost has none.</summary>
    internal static IReadOnlyList<MagicColors>? ColorsOf(string? printedCost)
    {
        if (string.IsNullOrEmpty(printedCost)) return null;
        var colors = Symbol().Matches(printedCost)
            .Select(match => match.Groups["color"].Value[0] switch
            {
                'W' => MagicColors.White, 'U' => MagicColors.Blue, 'B' => MagicColors.Black,
                'R' => MagicColors.Red, _ => MagicColors.Green,
            }).ToArray();
        return colors.Length > 0 ? colors : null;
    }

    internal static string ChoiceFor(int mask) =>
        ChoicePrefix + mask.ToString(CultureInfo.InvariantCulture);

    /// <summary>The announced life mask (0 when unannounced), or null when the announcement does not fit.</summary>
    internal static int? MaskOf(IReadOnlyList<string>? choices, int symbolCount)
    {
        var chosen = choices?.FirstOrDefault(choice => choice.StartsWith(ChoicePrefix, StringComparison.Ordinal));
        if (chosen is null) return 0;
        if (!int.TryParse(chosen.AsSpan(ChoicePrefix.Length), NumberStyles.None, CultureInfo.InvariantCulture, out var mask)
            || mask < 0 || mask >= (1 << symbolCount) || chosen != ChoicePrefix + mask.ToString(CultureInfo.InvariantCulture))
            return null;
        return mask;
    }

    internal static int LifeCount(int mask) => BitOperations.PopCount((uint)mask);

    /// <summary>The mana colours of a printed cost with the masked phyrexian symbols removed
    /// (digit, X and snow symbols are not colours here; snow stays in the cost's Snow count).</summary>
    internal static IReadOnlyList<MagicColors> ColorsWithMask(string printedCost, int mask)
    {
        var colors = new List<MagicColors>();
        var phyrexianIndex = 0;
        foreach (Match symbol in Regex.Matches(printedCost, @"\{(?<sym>[^{}]+)\}"))
        {
            var text = symbol.Groups["sym"].Value;
            if (Symbol().Match("{" + text + "}") is { Success: true } phyrexian)
            {
                if ((mask & (1 << phyrexianIndex)) == 0)
                    colors.Add(phyrexian.Groups["color"].Value[0] switch
                    {
                        'W' => MagicColors.White, 'U' => MagicColors.Blue, 'B' => MagicColors.Black,
                        'R' => MagicColors.Red, _ => MagicColors.Green,
                    });
                phyrexianIndex++;
            }
            else if (text.Length == 1 && text[0] is 'W' or 'U' or 'B' or 'R' or 'G' or 'C')
                colors.Add(text[0] switch
                {
                    'W' => MagicColors.White, 'U' => MagicColors.Blue, 'B' => MagicColors.Black,
                    'R' => MagicColors.Red, 'G' => MagicColors.Green, _ => MagicColors.Colorless,
                });
        }
        return colors;
    }
}

public sealed partial class MagicRules
{
    // Phyrexian-life variants for one cast offer base: one per non-empty life mask. Generated in
    // the offer loops (GetLegalActions) beside the plain cast, so a player who can pay only with
    // life still gets the cast offered.
    private IEnumerable<LegalAction> PhyrexianLifeOffers(MatchState state, PlayCardAction play, int symbolCount)
    {
        for (var mask = 1; mask < (1 << symbolCount); mask++)
        {
            var paid = play with { ChosenModes = [.. play.ChosenModes, PhyrexianMana.ChoiceFor(mask)] };
            if (Validate(state, paid).Accepted)
                yield return new LegalAction(paid, $"Cast {state.Cards.GetDefinition(play.Card).Name} (phyrexian life)",
                    state.Cards.GetDefinition(play.Card).Name);
        }
    }
}
