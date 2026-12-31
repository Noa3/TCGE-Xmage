// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using System.Globalization;
using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

public sealed partial class MagicRules
{
    private const string CommanderTurnDrawPrefix = "magic.commander.turn-draw:";

    private static bool IsCommanderTurnDrawReplacement(DecisionRequest request) =>
        request.AbilityId?.StartsWith(CommanderTurnDrawPrefix, StringComparison.Ordinal) == true;

    private static string CommanderTurnDrawKey(PlayerId owner, int turn, CardInstanceId card, long version) =>
        FormattableString.Invariant($"{CommanderTurnDrawPrefix}{owner.Value}:{turn}:{card.Value}:{version}");

    private bool OfferCommanderTurnDrawReplacement(MatchState state, IEffectRuntime runtime)
    {
        var owner = state.ActivePlayer;
        if (Commander is null || state.Stack.Count != 0 || state.Phase != nameof(MagicPhase.Draw)
            || !state.TryGetPlayer(owner, out var player) || player.HasLost) return false;
        var top = state.Zone(ZoneId.Of(ZoneKind.Library, owner)).Order.FirstOrDefault();
        if (state.Cards.TryGet(top) is not { } card || card.Owner != owner
            || card.Zone != ZoneId.Of(ZoneKind.Library, owner) || !Commander.IsDesignatedCommander(top)) return false;
        runtime.CreateDecision(CommanderTurnDrawQuestion(runtime.NewDecisionId(), owner, top,
            CommanderTurnDrawKey(owner, state.TurnNumber, top, _commanderReturnMoves.GetValueOrDefault(top))));
        return true;
    }

    /// <summary>
    /// The turn draw's question: CR 903.9b's words in a Commander game, the Oathbreaker's own (rules page 906.10) in an
    /// Oathbreaker match - the sentences its other command zone questions use (MagicRules.CommanderMoveQuestions.cs).
    /// </summary>
    private DecisionRequest CommanderTurnDrawQuestion(DecisionId id, PlayerId owner, CardInstanceId top, string key) =>
        IsOathbreakerMatch
            ? new DecisionRequest(id, owner, DecisionKind.YesNo,
                "Put your Oathbreaker into the command zone instead of your hand?",
                new[] { new DecisionOption(CommanderHandReplacementOption, "Put into the command zone instead", top),
                    new DecisionOption(DecisionOptions.Decline, "Put into your hand", top) },
                abilityId: key)
            : new DecisionRequest(id, owner, DecisionKind.YesNo,
                CommanderHandReplacementPrompt,
                new[] { new DecisionOption(CommanderHandReplacementOption, "Put into command zone instead", top),
                    new DecisionOption(DecisionOptions.Decline, "Put into owner's hand", top) },
                abilityId: key);

    private bool TryReadCommanderTurnDraw(MatchState state, DecisionRequest request, out CardInstanceId card)
    {
        card = default;
        if (Commander is null || !IsCommanderTurnDrawReplacement(request)) return false;
        var parts = request.AbilityId![CommanderTurnDrawPrefix.Length..].Split(':');
        if (parts.Length != 4
            || !int.TryParse(parts[0], NumberStyles.None, CultureInfo.InvariantCulture, out var owner) || owner < 0
            || !int.TryParse(parts[1], NumberStyles.None, CultureInfo.InvariantCulture, out var turn) || turn <= 0
            || !long.TryParse(parts[2], NumberStyles.None, CultureInfo.InvariantCulture, out var id) || id <= 0
            || !long.TryParse(parts[3], NumberStyles.None, CultureInfo.InvariantCulture, out var version) || version < 0)
            return false;
        card = new CardInstanceId(id);
        var player = new PlayerId(owner);
        return request.AbilityId == CommanderTurnDrawKey(player, turn, card, version)
            && request.Player == player && state.ActivePlayer == player && state.TurnNumber == turn
            && (!state.SkipFirstDraw || state.TurnNumber > 1)
            && state.Phase == nameof(MagicPhase.Draw) && state.Stack.Count == 0
            && state.TryGetPlayer(player, out var current) && !current.HasLost
            && state.Cards.TryGet(card) is { } physical && physical.Owner == player
            && physical.Zone == ZoneId.Of(ZoneKind.Library, player)
            && state.Zone(physical.Zone).Order.FirstOrDefault() == card
            && Commander.IsDesignatedCommander(card) && _commanderReturnMoves.GetValueOrDefault(card) == version;
    }

    private DecisionValidation ValidateCommanderTurnDraw(MatchState state, DecisionRequest request, DecisionAnswer answer)
    {
        var shape = DecisionValidator.Validate(request, answer);
        if (!shape.Success) return shape;
        if (!TryReadCommanderTurnDraw(state, request, out var card)
            || request.Kind != DecisionKind.YesNo || request.RequiresOrdering
            || request.MinSelections != 1 || request.MaxSelections != 1
            || CommanderTurnDrawQuestion(request.Id, request.Player, card, request.AbilityId!) is not { } expected
            || request.Prompt != expected.Prompt || request.MoveToZone is not null || request.TapOnArrival
            || request.Options.Count != 2
            || !request.Options.Select(option => option.Id).SequenceEqual(new[] { CommanderHandReplacementOption, DecisionOptions.Decline })
            || request.Options[0].Label != expected.Options[0].Label || request.Options[1].Label != expected.Options[1].Label
            || request.Options.Any(option => !option.Enabled || option.Card != card || option.Amount != 0 || option.Group is not null))
            return DecisionValidation.Fail("This Commander turn draw is no longer bound to its active turn and library object.");
        return DecisionValidation.Ok;
    }

    private DecisionValidation ApplyCommanderTurnDraw(MatchState state, DecisionRequest request, DecisionAnswer answer,
        IEffectRuntime runtime)
    {
        var validation = ValidateCommanderTurnDraw(state, request, answer);
        if (!validation.Success) return validation;
        TryReadCommanderTurnDraw(state, request, out var card);
        state.RemovePendingDecision(request.Id);
        // CR 504.1: this is the turn-based action, not a resolving spell or a second draw.
        if (answer.SelectedOptionIds[0] == CommanderHandReplacementOption)
            runtime.MoveCard(card, ZoneId.Of(ZoneKind.CommandZone, request.Player));
        else runtime.DrawCard(request.Player, 1);
        runtime.Emit(new DecisionMadeEvent(request.Id, request.Player, request.Kind.ToString()));
        return DecisionValidation.Ok;
    }

    private static void RetireDepartedCommanderTurnDraws(MatchState state)
    {
        foreach (var request in state.PendingDecisions.Where(IsCommanderTurnDrawReplacement).ToArray())
            if (state.TryGetPlayer(request.Player, out var player) && player.HasLost)
                state.RemovePendingDecision(request.Id);
    }
}
