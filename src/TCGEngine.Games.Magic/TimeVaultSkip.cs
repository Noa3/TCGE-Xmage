// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using System.Globalization;
using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>
/// "If you would begin your turn while Time Vault is tapped, you may skip that turn instead. If you
/// do, untap Time Vault." The choice is asked as the turn would begin, before the untap step: the
/// incoming player skips the turn (the skip-turns resource, consumed for extra turns too) and the
/// tapped Vault untaps; declining marks this beginning as asked so the turn simply begins.
/// </summary>
internal static class TimeVaultSkip
{
    internal const string Line = "If you would begin your turn while Time Vault is tapped, you may skip that turn instead. If you do, untap Time Vault.";
    internal const string AbilityId = "magic.time-vault-skip";
    internal const string PromptText = "Skip your turn instead and untap Time Vault?";

    internal static bool IsLine(string line) => line.Trim() == Line;

    internal static bool IsQuestion(DecisionRequest request) => request.AbilityId == AbilityId;

    private static string AskedKey(int turn) => FormattableString.Invariant($"magic.time-vault-asked:{turn}");

    internal static bool WasAsked(MatchState state, PlayerId player) =>
        state.Player(player).Resources[AskedKey(state.TurnNumber)] > 0;

    internal static void MarkAsked(MatchState state, PlayerId player) =>
        state.Player(player).Resources.Set(AskedKey(state.TurnNumber), 1);

    internal static void ClearAsked(MatchState state, PlayerId player) =>
        state.Player(player).Resources.Set(AskedKey(state.TurnNumber), 0);

    /// <summary>The tapped Time Vaults the incoming player may skip with, plus the decline to take the turn.</summary>
    internal static DecisionOption[] Options(MatchState state, PlayerId player) =>
        [.. state.Battlefields
            .Where(card => card.Controller == player && card.IsTapped && !card.IsFaceDown
                && state.Cards.GetDefinition(card.Id).OracleText.Split('$').Any(field => field.Trim() == Line))
            .OrderBy(card => card.Id.Value)
            .Select(card => new DecisionOption($"skip:{card.Id.Value}",
                $"Skip your turn and untap {state.Cards.GetDefinition(card.Id).Name}", card.Id)),
            new DecisionOption(DecisionOptions.Decline, "Take your turn")];

    internal static DecisionValidation Validate(MatchState state, DecisionRequest request, DecisionAnswer answer)
    {
        var shape = DecisionValidator.Validate(request, answer);
        if (!shape.Success) return shape;
        return request.Kind == DecisionKind.ChooseOne && request.Prompt == PromptText
            && request.MinSelections == 1 && request.MaxSelections == 1 && !request.RequiresOrdering
            && request.MoveToZone is null && !request.TapOnArrival
            && Options(state, request.Player).SequenceEqual(request.Options)
            ? DecisionValidation.Ok
            : DecisionValidation.Fail("That turn-skip choice is no longer available.");
    }

    internal static DecisionValidation Apply(MatchState state, DecisionRequest request, DecisionAnswer answer, IEffectRuntime runtime)
    {
        var validation = Validate(state, request, answer);
        if (!validation.Success) return validation;
        var player = request.Player;
        if (answer.SelectedOptionIds is [var chosen] && chosen.StartsWith("skip:", StringComparison.Ordinal)
            && long.TryParse(chosen.AsSpan("skip:".Length), NumberStyles.None, CultureInfo.InvariantCulture, out var value))
        {
            var vault = new CardInstanceId(value);
            if (state.Cards.TryGet(vault) is { Zone.Kind: ZoneKind.Battlefield, IsTapped: true } card && card.Controller == player)
            {
                runtime.Untap(vault);
                state.Player(player).Resources.Add(SkipTurnKey, 1);
                runtime.Log($"{player} skips their turn and untaps {state.Cards.GetDefinition(vault).Name}.");
                return DecisionValidation.Ok;
            }
        }
        MarkAsked(state, player);
        return DecisionValidation.Ok;
    }

    /// <summary>The skip chosen here consumes exactly this beginning (extra or regular), unlike Wormfang Manta's.</summary>
    internal const string SkipTurnKey = "magic.time-vault-skip-turn";
}

public sealed partial class MagicRules
{
    /// <summary>Whose turn would begin next, without popping the extra-turn queue or consuming skips.</summary>
    private PlayerId PeekNextTurn(MatchState state)
    {
        for (var i = _extraTurns.Count - 1; i >= 0; i--)
        {
            var player = _extraTurns[i];
            if (state.Player(player).HasLost) continue;
            if (ExtraTurnReplacementSkips(state, player)) continue;
            if (state.Player(player).Resources[TimeVaultSkip.SkipTurnKey] > 0) continue;
            return TurnSeatOf(state, player);
        }
        var next = NextTurnSeat(state, _extraTurnRotationAnchor ?? state.ActivePlayer);
        while (state.Player(next).Resources[SkipTurnsKey] > 0 || state.Player(next).Resources[TimeVaultSkip.SkipTurnKey] > 0)
        {
            var following = NextTurnSeat(state, next);
            if (following == next) break;
            next = following;
        }
        return next;
    }

    /// <summary>Asks the Time Vault skip choice if the incoming player's turn would begin with a tapped Vault.</summary>
    private bool OfferTimeVaultSkip(MatchState state, IEffectRuntime runtime)
    {
        if (state.PendingDecisions.Any(TimeVaultSkip.IsQuestion)) return true;
        var incoming = PeekNextTurn(state);
        if (TimeVaultSkip.WasAsked(state, incoming))
        {
            TimeVaultSkip.ClearAsked(state, incoming);
            return false;
        }
        var options = TimeVaultSkip.Options(state, incoming);
        if (options.Length < 2) return false;
        runtime.CreateDecision(new DecisionRequest(runtime.NewDecisionId(), incoming, DecisionKind.ChooseOne,
            TimeVaultSkip.PromptText, options, 1, 1, TimeVaultSkip.AbilityId));
        runtime.Log($"{incoming} may skip their turn instead with Time Vault.");
        return true;
    }
}
