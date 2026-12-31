// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using System.Text.RegularExpressions;
using TCGEngine.Core;

namespace TCGEngine.Client.Presentation;

public static partial class DecisionLabels
{
    private static bool TryEntryScry(DecisionView decision, out int printed, out string data, bool activated = false)
    {
        printed = 0; data = string.Empty;
        if (!IsChooseOneSingleSelection(decision)) return false;
        foreach (var count in activated ? new[] { 1 } : new[] { 1, 2, 3 })
        {
            var prefix = activated ? "Scry 1 for this activated ability: " : $"Scry {count} for this triggered ability: ";
            if (!decision.Prompt.StartsWith(prefix, StringComparison.Ordinal) || decision.Prompt.Length <= prefix.Length) continue;
            printed = count; data = decision.Prompt[prefix.Length..]; break;
        }
        var actual = decision.Options.Count switch { 2 => 1, 6 => 2, 24 => 3, _ => 0 };
        if (printed == 0 || actual == 0 || actual > printed || !HasEntryScryCardList(data, actual)) return false;
        // Recognize only the complete received signature; never infer hidden library data or rules.
        var cards = new Dictionary<int, CardInstanceId>(); var index = 0;
        foreach (var order in LibraryPositionPermutations(Enumerable.Range(1, actual).ToArray()))
            for (var topCount = actual; topCount >= 0; topCount--)
            {
                var top = string.Join(',', order.Take(topCount)); var bottom = string.Join(',', order.Skip(topCount));
                var option = decision.Options[index++];
                if (!option.Enabled || option.Amount != 0 || option.Group is not null || option.Card is not { IsValid: true } card
                    || option.Id != $"top:{top}|bottom:{bottom}"
                    || option.Label != $"Top: {(top.Length == 0 ? "none" : top)}; bottom: {(bottom.Length == 0 ? "none" : bottom)}.") return false;
                if (cards.TryGetValue(order[0], out var previous) && previous != card) return false;
                cards[order[0]] = card;
            }
        return cards.Values.Distinct().Count() == actual;
    }
    private static bool HasEntryScryCardList(string data, int count)
    {
        if (!data.StartsWith("1 — ", StringComparison.Ordinal)) return false;
        // Rank-looking delimiters must be unique and complete. Other semicolons, dashes and
        // format braces belong to literal names and are forwarded without modification.
        var delimiters = Regex.Matches(data, @"; ([0-9]+) — ", RegexOptions.CultureInvariant);
        if (delimiters.Count != count - 1) return false;
        var start = "1 — ".Length;
        for (var index = 0; index < delimiters.Count; index++)
        {
            var delimiter = delimiters[index];
            if (delimiter.Groups[1].Value != (index + 2).ToString(System.Globalization.CultureInfo.InvariantCulture)
                || string.IsNullOrWhiteSpace(data[start..delimiter.Index])) return false;
            start = delimiter.Index + delimiter.Length;
        }
        return !string.IsNullOrWhiteSpace(data[start..]);
    }

    private static string EntryScryOption(DecisionOption option, Func<string, object[], string> text)
    {
        var fields = option.Id.Split('|'); var top = fields[0][4..].Replace(",", ", ", StringComparison.Ordinal);
        var bottom = fields[1][7..].Replace(",", ", ", StringComparison.Ordinal);
        return bottom.Length == 0 ? text("match.decision.entry_scry.keep", [top])
            : top.Length == 0 ? text("match.decision.entry_scry.bottom", [bottom])
            : text("match.decision.entry_scry.split", [top, bottom]);
    }
}
