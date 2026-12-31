// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Bots;

/// <summary>Answers to questions as Magic's rules word them. The shared policy knows no game's sentences.</summary>
public sealed partial class ChoicePolicy
{
    /// <summary>Default decision strategy using only the chooser's authorized projection.</summary>
    /// <remarks>Legacy custom full-state scores are intentionally not invoked by this entry point.</remarks>
    public static DecisionAnswer? ChooseObservedAnswer(PlayerView view, DecisionId id)
    {
        ArgumentNullException.ThrowIfNull(view);
        if (!view.Viewer.IsValid || !id.IsValid || view.Outcome is not null) return null;
        var matches = view.PendingDecisions.Where(question => question.Id == id).Take(2).ToArray();
        if (matches.Length != 1) return null;
        var question = matches[0];
        if (question.Kind == DecisionKind.ChooseBlockerPiles) return ChooseObservedBlockerPiles(view, question);
        var libraryRanks = LibraryPickRanks(view, question);
        var cards = view.AllKnownCards.GroupBy(card => card.Id).Where(group => group.Count() == 1)
            .ToDictionary(group => group.Key, group => group.Single());
        long Rank(DecisionOption option)
        {
            if (question.Kind == DecisionKind.PayMana)
                return option.Id == DecisionOptions.Decline ? long.MaxValue : 0;
            if (libraryRanks is not null && option.Card is { } lookedCard && libraryRanks.TryGetValue(lookedCard, out var libraryRank))
                return libraryRank;
            if (question.Kind == DecisionKind.ChooseCard && option.Card is { } cardId && cards.TryGetValue(cardId, out var card))
                return (long)card.Power + card.Toughness;
            // No printed-identity or private-inspection fallback for unknown/opaque candidates.
            return 0;
        }
        var minimum = question.MinSelections;
        // These received land-search programs benefit from taking the offered number of lands. Do not force
        // maximum selection for unrelated optional sacrifices, discards, or other card choices.
        var landSearchLimit = question.Prompt switch
        {
            "Choose up to ten land cards from your library to put onto the battlefield tapped for this spell." => 10,
            "Choose up to two basic land cards from your library to put onto the battlefield tapped for this spell."
                or "Choose up to two Forest cards from your library to put onto the battlefield for this spell."
                or "Choose up to two Forest cards from your library to put onto the battlefield tapped for this spell."
                or "Choose up to two basic land cards or Gate cards from your library to put onto the battlefield tapped for this spell."
                or "Choose up to two basic land cards from your library to reveal, put one onto the battlefield tapped and the other into your hand for this spell."
                or "Choose up to two basic land cards from your library to put onto the battlefield tapped for this activated ability."
                or "Choose up to two basic land cards from your library for this activated ability." => 2,
            _ => 0,
        };
        if (landSearchLimit > 0 && question.Kind == DecisionKind.ChooseCard && minimum == 0 && !question.RequiresOrdering
            && question.MaxSelections == Math.Min(landSearchLimit, question.Options.Count(option => option.Enabled)))
            minimum = question.MaxSelections;
        // A search the bot cast to fill its own graveyard, or a return of its own creatures:
        // taking as many as offered is what the spell is for.
        if (TakeAllPrompt().IsMatch(question.Prompt) && question.Kind == DecisionKind.ChooseCard && minimum == 0 && !question.RequiresOrdering)
            minimum = question.MaxSelections;
        return SelectAnswer(question.Id, question.Options, minimum, question.MaxSelections,
            question.RequiresOrdering, skipDisabled: true, Rank);
    }

    [System.Text.RegularExpressions.GeneratedRegex(@"\AChoose up to (?:two|three|four|five) [a-z ]+ cards from your library to put into your graveyard\.\z|\AChoose up to two creature cards of the chosen type in your graveyard to return to the battlefield\.\z")]
    private static partial System.Text.RegularExpressions.Regex TakeAllPrompt();
}
