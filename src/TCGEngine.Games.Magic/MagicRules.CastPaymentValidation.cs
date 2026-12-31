// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

public sealed partial class MagicRules
{
    private static ActionResult ValidateChosenCastPayment(MatchState state, PlayCardAction action, MagicMana.ManaCost cost)
    {
        if (action.ChosenPayment is null) return ActionResult.Rejected("The chosen cast payment is missing.");
        if (action.ChosenPayment.Count == 0) return ActionResult.AcceptedResult;
        if (action.ChosenPayment.Count > 6) return ActionResult.Rejected("The chosen cast payment has too many mana entries.");
        var used = new HashSet<string>(StringComparer.Ordinal);
        long total = 0;
        foreach (var (key, amount) in action.ChosenPayment)
        {
            var color = key is null ? null : MagicColorExtensions.FromResourceKey(key);
            if (color is null || color.Value.ResourceKey() != key || !used.Add(key!) || amount < 0)
                return ActionResult.Rejected("The chosen cast payment contains an invalid mana entry.");
            // Colored requirements reserve the same pool before generic allocation (CR 601.2h).
            var reserved = cost.Colors.Count(required => required == color.Value);
            if ((long)state.Player(action.Player).Resources[key!] - reserved < amount)
                return ActionResult.Rejected("The chosen cast payment spends unavailable mana.");
            total += amount;
        }
        return total == cost.Value ? ActionResult.AcceptedResult
            : ActionResult.Rejected("The chosen cast payment must cover the exact generic spell cost.");
    }
}
