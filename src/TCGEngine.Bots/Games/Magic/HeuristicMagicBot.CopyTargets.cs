// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Bots;

public sealed partial class HeuristicMagicBot
{
    // The prompts of the rules module's new-targets questions for a copy (MagicRules.CopyTargets.cs).
    private const string CopyBatchPrompt = "Keep the targets of the copies, or choose new targets?";
    private const string CopyTargetPrompt = "Choose a new target for the copy, or keep the current one.";
    private const string CopyPrefix = "Copy of ";

    /// <summary>
    /// "You may choose new targets for the copy": the bot keeps the targets, unless it copied an opponent's spell or ability
    /// whose target is on the bot's own side and an opposing legal target exists; then the copy is turned on the opponent.
    /// Copies of its own spells keep the targets it chose itself.
    /// </summary>
    private static DecisionAnswer? CopyTargetAnswer(PlayerView view, DecisionId id)
    {
        if (view.PendingDecisions.FirstOrDefault(decision => decision.Id == id) is not { Kind: DecisionKind.ChooseOne } question) return null;
        var self = view.Viewer;
        if (question.Prompt == CopyBatchPrompt)
        {
            var turn = view.Stack.Any(item => item.Controller == self && IsForeignCopy(view, item));
            var choice = question.Options.FirstOrDefault(option => option.Id == (turn ? "choose-new" : "keep-all"));
            return choice is null ? null : new DecisionAnswer(id, [choice.Id]);
        }
        if (question.Prompt != CopyTargetPrompt) return null;
        var keep = question.Options.FirstOrDefault(option => option.Id == DecisionOptions.Decline);
        if (keep is null) return null;
        var copyId = question.Options.Select(option => option.Id.Split(':')).FirstOrDefault(parts => parts is ["retarget", _, _, _])?[1];
        var copy = view.Stack.FirstOrDefault(item => item.Id.Value.ToString(System.Globalization.CultureInfo.InvariantCulture) == copyId);
        var ownSide = keep.Card is { } card ? ControllerOf(view, card) == self : keep.Amount == self.Value;
        if (copy is null || !ownSide || !IsForeignCopy(view, copy)) return new DecisionAnswer(id, [keep.Id]);
        var opposing = question.Options.FirstOrDefault(option => option.Id != keep.Id
            && (option.Card is { } other ? ControllerOf(view, other) is { } controller && controller != self
                : option.Id.Contains(":player:", StringComparison.Ordinal) && option.Amount != self.Value));
        return new DecisionAnswer(id, [(opposing ?? keep).Id]);
    }

    private static PlayerId? ControllerOf(PlayerView view, CardInstanceId card) =>
        view.AllKnownCards.FirstOrDefault(known => known.Id == card)?.Controller;

    // A copy whose original (the stack item it was copied from) is controlled by an opponent.
    private static bool IsForeignCopy(PlayerView view, StackView copy) =>
        copy.Description.StartsWith(CopyPrefix, StringComparison.Ordinal)
        && view.Stack.Any(item => item.Controller != copy.Controller && item.Description == copy.Description[CopyPrefix.Length..]);
}
