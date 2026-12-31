// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using System.Globalization;
using System.Text.RegularExpressions;
using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>
/// Printed rules about the untap step read from face-up permanents (CR 502.3): Stasis' "Players skip their untap steps." and
/// Seedborn Muse's "Untap all permanents you control during each other player's untap step." (MagicRules.UntapAll).
/// </summary>
internal static class UntapStepRules
{
    internal const string SkipAll = "Players skip their untap steps.";
    internal const string OthersUntap = "Untap all permanents you control during each other player's untap step.";

    internal static bool IsLine(string line) => line.Trim() is SkipAll or OthersUntap;

    private static bool Prints(MatchState state, CardInstance card, string line) =>
        !card.IsFaceDown && state.Cards.GetDefinition(card.Id).OracleText is var text && text.Contains(line, StringComparison.Ordinal)
        && text.Split('$').Any(field => field.Trim() == line);

    internal static bool Skipped(MatchState state) => state.Battlefields.Any(card => Prints(state, card, SkipAll));

    /// <summary>The players other than the active one whose permanents untap during this untap step.</summary>
    internal static IReadOnlySet<PlayerId> AlsoUntapping(MatchState state, PlayerId active) =>
        state.Battlefields.Where(card => card.Controller != active && Prints(state, card, OthersUntap)).Select(card => card.Controller).ToHashSet();
}

/// <summary>
/// "Skip your draw step." (CR 504.2: the draw step still happens — beginning-of-draw-step triggers
/// fire — but its controller draws no card): a face-up permanent of the active player printing the
/// sentence. Yawgmoth's Bargain's line is the whole card.
/// </summary>
internal static class DrawStepRules
{
    internal const string SkipLine = "Skip your draw step.";

    internal static bool IsStaticLine(string line) => line.Trim() == SkipLine;

    internal static bool HasStaticLine(CardDefinition definition) =>
        MagicCardTypes.IsPermanent(definition.Types)
        && definition.OracleText.Split('$').Any(line => IsStaticLine(line));

    private static bool Prints(MatchState state, CardInstance card) =>
        !card.IsFaceDown && state.Cards.GetDefinition(card.Id).OracleText is var text
        && text.Split('$').Any(field => IsStaticLine(field));

    internal static bool SkippedFor(MatchState state, PlayerId player) =>
        state.Battlefields.Any(card => card.Controller == player && Prints(state, card));

    /// <summary>One-shot "skip your next draw step" (Ivory Gargoyle, Molten Firebird), counted on the player's resources.</summary>
    internal const string SkipNextDrawKey = "magic.skip-next-draw";

    internal static void SkipNextDraw(MatchState state, PlayerId player) =>
        state.Player(player).Resources.Add(SkipNextDrawKey, 1);

    /// <summary>Consumes one pending skipped draw for this player, if any.</summary>
    internal static bool ConsumeSkipNextDraw(MatchState state, PlayerId player)
    {
        var resources = state.Player(player).Resources;
        if (resources[SkipNextDrawKey] <= 0) return false;
        resources.Add(SkipNextDrawKey, -1);
        return true;
    }

    /// <summary>"If a player/an opponent would begin an extra turn, that player skips that turn instead."
    /// (Ugin's Nexus, Trouble in Pairs): read by MagicRules.TakeNextTurn from the printed line.</summary>
    internal static bool IsExtraTurnSkipLine(string line) =>
        line.Trim() is "If a player would begin an extra turn, that player skips that turn instead."
            or "If an opponent would begin an extra turn, that player skips that turn instead.";
}

/// <summary>
/// "You may choose not to untap ~ during your untap step." (CR 502.3, the storage lands): at its
/// controller's untap step the permanent untaps unless they answer the choice by leaving it tapped.
/// The choice is asked when the untap loop reaches the permanent; answering "untap" untaps it then.
/// </summary>
internal static partial class OptionalUntapChoice
{
    internal const string Prefix = "magic.choose-not-to-untap:";

    [GeneratedRegex(@"\AYou may choose not to untap (?<who>.+?) during your untap step\.\z", RegexOptions.CultureInvariant)]
    private static partial Regex Line();

    internal static bool IsLine(string line, string name) =>
        Line().Match(line.Trim()) is { Success: true } match
        && (match.Groups["who"].Value == name || match.Groups["who"].Value == "this land");

    internal static bool HasLine(CardDefinition definition) =>
        definition.OracleText.Split('$').Any(line => IsLine(line, definition.Name));

    internal static bool IsQuestion(DecisionRequest request) =>
        request.AbilityId?.StartsWith(Prefix, StringComparison.Ordinal) == true;

    private static string KeyFor(CardInstanceId card) => Prefix + card.Value.ToString(CultureInfo.InvariantCulture);

    private static DecisionOption[] Options(MatchState state, CardInstanceId card)
    {
        var name = state.Cards.GetDefinition(card).Name;
        return
        [
            new DecisionOption($"untap:{card.Value}", $"Untap {name}", card),
            new DecisionOption(DecisionOptions.Decline, $"Leave {name} tapped"),
        ];
    }

    internal static string Prompt(string name) => $"Untap {name} during your untap step?";

    /// <summary>Asks the choice for one tapped permanent that would otherwise untap now.</summary>
    internal static void Offer(MatchState state, IEffectRuntime runtime, CardInstance card)
    {
        runtime.CreateDecision(new DecisionRequest(runtime.NewDecisionId(), card.Controller, DecisionKind.ChooseOne,
            Prompt(state.Cards.GetDefinition(card.Id).Name), Options(state, card.Id),
            minSelections: 1, maxSelections: 1, abilityId: KeyFor(card.Id)));
    }

    private static CardInstance? CardFor(MatchState state, DecisionRequest request)
    {
        if (!IsQuestion(request) || request.Options is not [{ Card: { } id }, ..] || request.AbilityId != KeyFor(id)
            || state.Cards.TryGet(id) is not { IsFaceDown: false, Zone.Kind: ZoneKind.Battlefield } card
            || !card.IsTapped || card.Controller != request.Player
            || !HasLine(state.Cards.GetDefinition(id))) return null;
        return card;
    }

    internal static DecisionValidation Validate(MatchState state, DecisionRequest request, DecisionAnswer answer)
    {
        var valid = DecisionValidator.Validate(request, answer);
        if (!valid.Success) return valid;
        if (CardFor(state, request) is not { } card || request.Kind != DecisionKind.ChooseOne
            || request.MinSelections != 1 || request.MaxSelections != 1 || request.RequiresOrdering
            || request.MoveToZone is not null || request.TapOnArrival
            || request.Prompt != Prompt(state.Cards.GetDefinition(card.Id).Name)
            || !request.Options.SequenceEqual(Options(state, card.Id)))
            return DecisionValidation.Fail("That untap choice is no longer available.");
        return DecisionValidation.Ok;
    }

    internal static DecisionValidation Apply(MatchState state, DecisionRequest request, DecisionAnswer answer, IEffectRuntime runtime)
    {
        var valid = Validate(state, request, answer);
        if (!valid.Success) return valid;
        var card = CardFor(state, request)!;
        if (answer.SelectedOptionIds is [var chosen] && chosen != DecisionOptions.Decline)
            runtime.Untap(card.Id);
        else
            runtime.Log($"{state.Cards.GetDefinition(card.Id).Name} stays tapped (its controller chose not to untap it).");
        runtime.Emit(new DecisionMadeEvent(request.Id, request.Player, request.Kind.ToString()));
        return DecisionValidation.Ok;
    }
}
