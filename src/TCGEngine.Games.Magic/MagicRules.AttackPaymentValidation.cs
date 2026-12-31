// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

public sealed partial class MagicRules
{
    private static readonly HashSet<string> AttackPaymentKeys = Enum.GetValues<MagicColors>()
        .Select(color => color.ResourceKey()).ToHashSet(StringComparer.Ordinal);

    private static ActionResult ValidateChosenAttackPayment(MatchState state, DeclareAttackersAction action, int genericCost)
    {
        if (action.ChosenPayment is null)
            return ActionResult.Rejected("The chosen attack payment is missing.");
        if (action.ChosenPayment.Count == 0)
        {
            // Default payment must be executable too; an accepted no-op pollutes the replay
            // and tells the caller that attackers were declared when combat never advanced.
            var cost = new MagicMana.ManaCost(genericCost, Array.Empty<MagicColors>());
            return MagicMana.CanPay(state, action.Player, cost) is { } problem
                ? ActionResult.Rejected("The attack cost cannot be paid from the current mana pool: " + problem)
                : ActionResult.AcceptedResult;
        }
        if (action.ChosenPayment.Count > AttackPaymentKeys.Count)
            return ActionResult.Rejected("The chosen attack payment has too many mana entries.");

        var used = new HashSet<string>(StringComparer.Ordinal);
        long total = 0;
        foreach (var (key, amount) in action.ChosenPayment)
        {
            // Accept exact production keys, not enum names/numbers or case-normalized aliases.
            if (key is null || !AttackPaymentKeys.Contains(key) || !used.Add(key) || amount <= 0)
                return ActionResult.Rejected("The chosen attack payment contains an invalid mana entry.");
            if (state.Player(action.Player).Resources[key] < amount)
                return ActionResult.Rejected("The chosen attack payment spends unavailable mana.");
            total += amount;
        }
        return total == genericCost ? ActionResult.AcceptedResult
            : ActionResult.Rejected("The chosen attack payment must cover the exact total attack cost.");
    }
}
