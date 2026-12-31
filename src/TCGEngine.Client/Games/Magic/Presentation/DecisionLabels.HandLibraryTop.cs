// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Client.Presentation;

public static partial class DecisionLabels
{
    private static string? HandLibraryTopPromptKey(DecisionView decision)
    {
        if (decision.Options.Count == 0
            || decision.Options.Select(option => option.Card).Distinct().Count() != decision.Options.Count
            || !decision.Options.All(option => option.Enabled && option.Amount == 0 && option.Group is null
                && option.Card is { IsValid: true } card && !string.IsNullOrWhiteSpace(option.Label)
                && option.Id == "hand-top:" + card.Value.ToString(System.Globalization.CultureInfo.InvariantCulture))) return null;
        if (decision.Kind == DecisionKind.ChooseCard && !decision.RequiresOrdering
            && decision.MinSelections == decision.MaxSelections && decision.MinSelections is 1 or 2
            && decision.Options.Count >= decision.MinSelections
            && (decision.MinSelections == 2 || decision.Options.Count == 1)
            && decision.Prompt == FormattableString.Invariant($"Choose {decision.MinSelections} hand card(s) to put on top of your library."))
            return decision.MinSelections == 1 ? "match.decision.hand_library_top.select_one" : "match.decision.hand_library_top.select_two";
        if (decision.Kind == DecisionKind.OrderCards && decision.RequiresOrdering
            && decision.MinSelections == 2 && decision.MaxSelections == 2 && decision.Options.Count == 2
            && decision.Prompt == "Order the selected hand cards on top of your library (first card drawn next).")
            return "match.decision.hand_library_top.order";
        return null;
    }
}
