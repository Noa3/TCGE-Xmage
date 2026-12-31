// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Bots;
using TCGEngine.Core;

namespace TCGEngine.Client.Model;

/// <summary>
/// Authorized demo actions and answers, including combat, payments and mandatory card selections.
/// </summary>
/// <remarks>
/// <para>
/// <b>Separate so a headless test can drive it.</b> <c>App.DemoPlay</c> needs Godot, a socket
/// and a running server; this needs a list of options. That is the whole reason this is a type
/// of its own and not three lines inside the loop - a deadlock that only exists inside a Godot
/// loop cannot be tested without Godot, and so it is not tested at all.
/// </para>
/// <para>
/// <b>How it survived the payment loop.</b> <c>App.DemoPlay</c> read
/// <c>if (view.PendingDecisions.Count &gt; 0) continue;</c> - skip anything while a question is
/// open. That was correct while casting asked nothing. Since CR 601.2h the player who casts owns
/// the payment question, so the autopilot cast a spell, put it on the stack, and stood still for
/// the rest of its budget with nobody to pay for it.
/// </para>
/// <para>
/// <b>Why not "decline".</b> Declining reverses the cast: CR 601.2a puts the card back in its
/// owner's hand. An autopilot that answered every payment by declining would cast nothing at
/// all - a different deadlock with the same shape.
/// </para>
/// <para>
/// <b>Any payment, not a particular one.</b> CR 202.3b leaves the choice to the player, so this
/// takes the first legal combination and the tests do not pin the order.
/// </para>
/// </remarks>
public static class DemoAutopilot
{
    /// <summary>Chooses an exact current offer; decisions must be answered separately first.</summary>
    public static LegalAction? ChooseAction(PlayerView view, string? gameId = null)
    {
        ArgumentNullException.ThrowIfNull(view);
        if (view.Outcome is not null || !view.Viewer.IsValid || view.PriorityPlayer != view.Viewer
            || view.PendingDecisions.Count > 0 || view.Players.Count(player => player.Id == view.Viewer) != 1
            || view.Players.Any(player => player.Id == view.Viewer && player.HasLost))
            return null;
        var offers = view.LegalActions.Where(offer => offer.Action.Player == view.Viewer
            && offer.Action is not ConcedeAction).ToArray();
        if (gameId == "magic" && ObservedResourceFundingPolicy.Choose(view) is { } planned) return planned;
        return offers.FirstOrDefault(offer => offer.Action is PlayCardAction)
            ?? offers.Where(offer => offer.Action is DeclareAttackersAction)
                .OrderByDescending(offer => ((DeclareAttackersAction)offer.Action).Attackers.Count).FirstOrDefault()
            ?? offers.Where(offer => offer.Action is DeclareBlockersAction)
                .OrderByDescending(offer => ((DeclareBlockersAction)offer.Action).Assignments.Count).FirstOrDefault()
            ?? offers.FirstOrDefault(offer => offer.Action is AssignCombatDamageAction)
            ?? offers.FirstOrDefault(offer => offer.Action is PassPriorityAction);
    }

    /// <summary>Builds the complete answer sent by the demo loop.</summary>
    public static DecisionAnswer? ChooseAnswer(DecisionView? question, PlayerView view, string? gameId)
    {
        ArgumentNullException.ThrowIfNull(view);
        if (question is null || view.Outcome is not null || !view.Viewer.IsValid || !question.Id.IsValid
            || !view.PendingDecisions.Any(current => ReferenceEquals(current, question))
            || view.PendingDecisions.Count(current => current.Id == question.Id) != 1
            || question.MinSelections < 0 || question.MaxSelections < question.MinSelections) return null;
        DecisionAnswer? answer;
        if (HasActiveMagicOpening(view, gameId)) answer = MagicOpeningHandPolicy.Choose(view, question.Id);
        else if (question.Kind == DecisionKind.ChooseBlockerPiles) answer = ChoicePolicy.ChooseFirstObservedAnswer(view, question.Id);
        else if (question.MinSelections == 1 && question.MaxSelections >= 1 && !question.RequiresOrdering)
        {
            var option = PaymentOption(question, view, gameId);
            answer = option is null ? null : new DecisionAnswer(question.Id, [option]);
        }
        else
        {
            // Payment combinations are single offers, not independent color choices or a reason to cancel a cast.
            if (question.Kind == DecisionKind.PayMana) return null;
            answer = ChoicePolicy.ChooseFirstObservedAnswer(view, question.Id);
        }
        if (answer is null) return null;
        var request = new DecisionRequest(question.Id, view.Viewer, question.Kind, question.Prompt,
            question.Options, question.MinSelections, question.MaxSelections) { RequiresOrdering = question.RequiresOrdering };
        // The real server still validates semantic state; this preflight only avoids a structurally invalid retry.
        return DecisionValidator.Validate(request, answer).Success ? answer : null;
    }

    /// <param name="question">The open question, or null when none is.</param>
    /// <param name="view">The current authorized projection, when called by the live demo.</param>
    /// <param name="gameId">The authoritative room module; opening-hand heuristics are Magic-only.</param>
    /// <returns>
    /// The option id to answer with, or null when there is nothing to pay with. Null is not a
    /// default to guess at: it means the loop must wait rather than reverse the cast, because
    /// silence forever is the same deadlock by another name.
    /// </returns>
    public static string? PaymentOption(DecisionView? question, PlayerView? view = null, string? gameId = null)
    {
        if (question is null)
            return null;

        if (view is not null)
        {
            // Never combine an old question with a newer projection's private opening state.
            if (!view.PendingDecisions.Any(current => ReferenceEquals(current, question))) return null;
            if (HasActiveMagicOpening(view, gameId))
            {
                // Missing own-hand metadata means wait, not silently keep or bottom the first card.
                var answer = MagicOpeningHandPolicy.Choose(view, question.Id);
                return answer?.SelectedOptionIds.Count == 1 ? answer.SelectedOptionIds[0] : null;
            }
        }

        foreach (var option in question.Options)
        {
            if (option.Id != DecisionOptions.Decline && option.Enabled)
                return option.Id;
        }

        return null;
    }

    private static bool HasActiveMagicOpening(PlayerView view, string? gameId)
    {
        if (gameId != "magic") return false;
        var pools = view.Players.FirstOrDefault(player => player.Id == view.Viewer)?.PrivatePools;
        return pools is not null && pools.Any(pool => pool.Key == "mana:opening:mode" && pool.Amount > 0)
            && (pools.FirstOrDefault(pool => pool.Key == "mana:opening:kept").Amount != 1
                || pools.FirstOrDefault(pool => pool.Key == "mana:opening:bottom").Amount > 0
                || pools.FirstOrDefault(pool => pool.Key == "mana:opening:scry").Amount > 0);
    }
}
