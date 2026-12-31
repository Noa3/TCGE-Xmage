// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Bots;

public sealed partial class HeuristicMagicBot
{
    // The rules module's question for a modal trigger's mode and target (TargetedEntryPrograms.ModalMode).
    private const string ModalModePrompt = "Choose a mode (and its target) for this triggered ability.";
    private const string LoseTheGameMode = "You lose the game.";

    /// <summary>
    /// A modal trigger that offers "You lose the game." ("choose one that hasn't been chosen"): the bot takes that mode only
    /// when nothing else is left, and aims a targeted mode at an opponent's side, never at its own permanents or itself.
    /// </summary>
    private static DecisionAnswer? ModalModeAnswer(PlayerView view, DecisionId id)
    {
        if (view.PendingDecisions.FirstOrDefault(decision => decision.Id == id) is not
            { Kind: DecisionKind.ChooseTarget, Prompt: ModalModePrompt, MinSelections: 1, MaxSelections: 1 } question) return null;
        var enabled = question.Options.Where(option => option.Enabled).ToArray();
        if (!enabled.Any(option => option.Label == LoseTheGameMode)) return null;
        var self = view.Viewer;
        long Rank(DecisionOption option)
        {
            if (option.Label == LoseTheGameMode) return long.MinValue;
            var parts = option.Id.Split(':');
            if (parts is [_, _, "player", var player])
                return player == self.Value.ToString(System.Globalization.CultureInfo.InvariantCulture) ? -10 : 10;
            if (option.Card is { } card) return ControllerOf(view, card) == self ? -10 : 5;
            return 0;
        }
        var best = enabled.OrderByDescending(Rank).First();
        return new DecisionAnswer(id, [best.Id]);
    }
}
