// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using System.Globalization;
using System.Text.Json;
using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>
/// An activation whose cost picks cards ("Tap five untapped Vampires you control: Gain control of target creature.") is
/// offered once per target, and the cost cards are asked for after it is announced (CR 602.2b: targets first, then the costs
/// are paid). Before, every target was offered with up to sixteen cost-card sets: 656 offers for Captivating Vampire on a
/// four-seat table, and still only sixteen of the 252 ways to tap five of ten Vampires.
/// </summary>
/// <remarks>
/// <para>The offer carries <see cref="AskCostCards.Mode"/> in its choices and no cost cards; it is judged by the rules as the
/// same activation with the first legal cost-card set, so it is offered only when it can be paid. Submitting it opens one
/// ChooseCard question (exactly the cost's number of cards, among every eligible card). The announced activation travels
/// in the question's ability id, so the open question is part of the match state: snapshots, saves, replays and the wire
/// carry it with nothing new. The answer is checked by the cost's own rule and then activates exactly as an action naming
/// those cards always did; an action that names its cost cards itself is judged and run as before.</para>
/// </remarks>
internal static class AskCostCards
{
    internal const string Mode = "magic.ask-cost-cards";
    internal const string QuestionPrefix = "magic.ask-cost-cards:";

    internal static bool IsDeferred(ActivateAbilityAction action) =>
        action.ChosenModes.Contains(Mode) && action.ChosenCostCards.Count == 0;

    internal static bool IsQuestion(DecisionRequest request) =>
        request.AbilityId?.StartsWith(QuestionPrefix, StringComparison.Ordinal) == true;

    /// <summary>The selected-cards cost (tap, discard, return, exile or sacrifice the chosen cards) an activation may ask for afterwards.</summary>
    internal static SelectedCardsCost? CostOf(ActivatedAbility ability) => ability.Costs.OfType<SelectedCardsCost>().FirstOrDefault();

    private sealed record Announced(long Player, long Card, string Ability, long[] Targets, long[] Stack, long[] Players, string[] Modes);

    internal static string Encode(ActivateAbilityAction action) => QuestionPrefix + JsonSerializer.Serialize(new Announced(
        action.Player.Value, action.Card.Value, action.AbilityId, action.Targets.Select(id => id.Value).ToArray(),
        action.StackTargets.Select(id => id.Value).ToArray(), action.PlayerTargets.Select(id => (long)id.Value).ToArray(),
        action.ChosenModes.Where(mode => mode != Mode).ToArray()));

    internal static ActivateAbilityAction? Decode(DecisionRequest request)
    {
        if (!IsQuestion(request)) return null;
        try
        {
            var announced = JsonSerializer.Deserialize<Announced>(request.AbilityId![QuestionPrefix.Length..]);
            if (announced is null) return null;
            return new ActivateAbilityAction
            {
                Player = new PlayerId((int)announced.Player), Card = new CardInstanceId(announced.Card), AbilityId = announced.Ability,
                Targets = announced.Targets.Select(id => new CardInstanceId(id)).ToArray(),
                StackTargets = announced.Stack.Select(id => new StackItemId(id)).ToArray(),
                PlayerTargets = announced.Players.Select(id => new PlayerId((int)id)).ToArray(),
                ChosenModes = announced.Modes,
            };
        }
        catch (JsonException)
        {
            return null;
        }
    }
}

public sealed partial class MagicRules
{
    /// <summary>The announced activation, judged with the first legal set of cost cards.</summary>
    private ActionResult ValidateCostCardsAskedAfterwards(MatchState state, ActivateAbilityAction action)
    {
        if (state.Cards.TryGet(action.Card) is not { } card
            || GetCurrentActivatedAbilities(state, card).FirstOrDefault(a => a.Id == action.AbilityId) is not { } ability
            || AskCostCards.CostOf(ability) is not { } cost)
            return ActionResult.Rejected("This ability does not ask for its cost cards afterwards.");
        if (cost.Choices(state, action.Player, action.Card).FirstOrDefault() is not { } first)
            return ActionResult.Rejected($"Choose exactly {cost.Count} eligible card(s) to pay this cost.");
        return Validate(state, action with { ChosenModes = action.ChosenModes.Where(mode => mode != AskCostCards.Mode).ToArray(), ChosenCostCards = first });
    }

    private void AskForCostCards(MatchState state, ActivateAbilityAction action, IEffectRuntime runtime)
    {
        var card = state.Cards.Get(action.Card);
        var ability = GetCurrentActivatedAbilities(state, card).First(a => a.Id == action.AbilityId);
        var cost = AskCostCards.CostOf(ability)!;
        var options = cost.Candidates(state, action.Player, action.Card)
            .Select(id => new DecisionOption(id.Value.ToString(CultureInfo.InvariantCulture), state.Cards.GetDefinition(id).Name, id))
            .ToArray();
        runtime.CreateDecision(new DecisionRequest(runtime.NewDecisionId(), action.Player, DecisionKind.ChooseCard,
            "Choose the cards that pay this ability's cost.", options, cost.Count, cost.Count, AskCostCards.Encode(action)));
    }

    private static IReadOnlyList<CardInstanceId> SelectedCostCards(DecisionRequest request, DecisionAnswer answer) =>
        answer.SelectedOptionIds.Select(id => request.Options.FirstOrDefault(option => option.Id == id)?.Card ?? CardInstanceId.None).ToArray();

    private string? CostCardAnswerError(MatchState state, DecisionRequest request, DecisionAnswer answer)
    {
        if (AskCostCards.Decode(request) is not { } action || state.Cards.TryGet(action.Card) is not { } card
            || GetCurrentActivatedAbilities(state, card).FirstOrDefault(a => a.Id == action.AbilityId) is not { } ability
            || AskCostCards.CostOf(ability) is not { } cost)
            return "This ability can no longer be activated.";
        var chosen = SelectedCostCards(request, answer);
        return chosen.Any(id => !id.IsValid) ? "Choose among the offered cards." : cost.Error(state, action.Player, action.Card, chosen);
    }

    private DecisionValidation ApplyCostCardAnswer(MatchState state, DecisionRequest request, DecisionAnswer answer, IEffectRuntime runtime)
    {
        var action = AskCostCards.Decode(request)!; // Bound and validated before execution.
        state.RemovePendingDecision(request.Id);
        runtime.Emit(new DecisionMadeEvent(request.Id, request.Player, request.Kind.ToString()));
        ActivateAbility(state, action with { ChosenCostCards = SelectedCostCards(request, answer) }, runtime);
        return DecisionValidation.Ok;
    }
}
