// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using System.Globalization;
using System.Text.RegularExpressions;
using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>
/// Dredge N (CR 702.52): instead of drawing a card, a player may mill N cards and return this card
/// from their graveyard to their hand. Offered at the turn draw (the Commander turn-draw pattern) and
/// intercepting a resolving DrawCardsEffect (suspended entry, resumes the remaining draws and program).
/// Other draw paths (target-player draws, event draws) are not intercepted.
/// </summary>
internal static partial class Dredge
{
    [GeneratedRegex(@"\bDredge (?<n>\d+)\b", RegexOptions.CultureInvariant)]
    private static partial Regex LineRegex();

    // "Land cards in your graveyard have dredge 2." (The Necrobloom): a static grant read from the controller's battlefield.
    [GeneratedRegex(@"\A(?<kind>[A-Z][a-z]+) cards in your graveyard have dredge (?<n>\d+)\.?\z", RegexOptions.CultureInvariant)]
    private static partial Regex GrantRegex();

    internal static bool IsLine(string line) => LineRegex().IsMatch(line.Trim()) || GrantRegex().IsMatch(line.Trim());

    /// <summary>The dredge number of a graveyard card: its own, else the best grant of a permanent its owner controls (CR 702.52a).</summary>
    internal static int Of(MatchState state, CardInstanceId id)
    {
        var own = Of(state.Cards.GetDefinition(id));
        if (own > 0 || state.Cards.TryGet(id) is not { } card) return own;
        var best = 0;
        foreach (var source in state.Battlefields)
        {
            if (source.Controller != card.Owner || source.IsFaceDown || !MagicRules.HasPrintedAbilities(source)) continue;
            foreach (var field in state.Cards.GetDefinition(source.Id).OracleText.Split('$'))
                if (GrantRegex().Match(field.Trim()) is { Success: true } grant
                    && state.Cards.GetDefinition(id).HasType(grant.Groups["kind"].Value)
                    && int.TryParse(grant.Groups["n"].Value, NumberStyles.None, CultureInfo.InvariantCulture, out var n))
                    best = Math.Max(best, n);
        }
        return best;
    }

    /// <summary>The mill count of this definition's dredge keyword, or zero.</summary>
    internal static int Of(CardDefinition definition) =>
        LineRegex().Match(definition.OracleText) is { Success: true } match
        && int.TryParse(match.Groups["n"].Value, NumberStyles.None, CultureInfo.InvariantCulture, out var count) ? count : 0;

    /// <summary>The player's dredge cards currently in their graveyard, in zone order.</summary>
    internal static CardInstanceId[] Candidates(MatchState state, PlayerId player) =>
        state.Zone(ZoneId.Of(ZoneKind.Graveyard, player)).Order
            .Where(id => state.Cards.TryGet(id) is { } card && card.Owner == player && Of(state, id) is > 0 and var count
                // CR 702.52a: only with at least that many cards in the library.
                && state.Zone(ZoneId.Of(ZoneKind.Library, player)).Count >= count)
            .ToArray();

    internal static DecisionOption[] Options(MatchState state, PlayerId player, CardInstanceId[] candidates) =>
        [.. candidates
            .Select(id => new DecisionOption($"dredge:{id.Value}",
                $"Dredge {state.Cards.GetDefinition(id).Name} instead of drawing ({Of(state, id)} cards)", id)),
        // Underrealm Lich's replacement is not optional (CR 616.1: with dredge too, the player picks one of them); each card
        // it looks at is one answer, the card that goes to the hand.
        .. UnderrealmLichDraw.Options(state, player),
        .. UnderrealmLichDraw.ActiveFor(state, player) ? Array.Empty<DecisionOption>() : [new DecisionOption(DecisionOptions.Decline, "Draw normally")]];

    /// <summary>A draw of this player is asked about: a dredge card could replace it, or Underrealm Lich replaces it.</summary>
    internal static bool Asks(MatchState state, PlayerId player) =>
        Candidates(state, player).Length > 0 || UnderrealmLichDraw.ActiveFor(state, player);

    /// <summary>Performs the chosen replacement, or the plain draw.</summary>
    internal static void Perform(MatchState state, IEffectRuntime runtime, PlayerId player, string? chosen)
    {
        if (chosen is not null && chosen.StartsWith("dredge:", StringComparison.Ordinal)
            && long.TryParse(chosen["dredge:".Length..], NumberStyles.None, CultureInfo.InvariantCulture, out var id))
            MillAndReturn(state, runtime, player, new CardInstanceId(id));
        else if (chosen is not null && UnderrealmLichDraw.TryRead(chosen, out var kept))
            UnderrealmLichDraw.Apply(state, runtime, player, kept);
        else
            runtime.DrawCard(player, 1);
    }

    /// <summary>Mills the dredge count from the player's library top, then returns the card to hand.</summary>
    internal static void MillAndReturn(MatchState state, IEffectRuntime runtime, PlayerId player, CardInstanceId card)
    {
        var count = Of(state, card);
        var mill = state.Zone(ZoneId.Of(ZoneKind.Library, player)).Order.Take(count).ToArray();
        if (mill.Length > 0) runtime.MillCardsTogether(player, mill);
        if (state.Cards.TryGet(card) is { Zone.Kind: ZoneKind.Graveyard } buried && buried.Owner == player)
        {
            runtime.MoveCard(card, ZoneId.Of(ZoneKind.Hand, player));
            runtime.Log($"{player} dredges {state.Cards.GetDefinition(card).Name} instead of drawing.");
        }
    }
}

public sealed partial class MagicRules
{
    private const string DredgeTurnPrefix = "magic.dredge-turn:";
    private const string DredgeDrawPrefix = "magic.dredge-draw:";
    internal const string DredgeTurnPrompt = "Dredge instead of drawing your card for the turn?";
    internal const string DredgeDrawPrompt = "Dredge instead of drawing a card?";

    private static bool IsDredgeTurnDraw(DecisionRequest request) =>
        request.AbilityId?.StartsWith(DredgeTurnPrefix, StringComparison.Ordinal) == true;

    private static bool IsDredgeDraw(DecisionRequest request) =>
        request.AbilityId?.StartsWith(DredgeDrawPrefix, StringComparison.Ordinal) == true;

    private static string DredgeTurnKey(PlayerId player, int turn) =>
        FormattableString.Invariant($"{DredgeTurnPrefix}{player.Value}:{turn}");

    private static string DredgeDrawKey(AbilityInstanceId resolution, int remaining) =>
        FormattableString.Invariant($"{DredgeDrawPrefix}{resolution.Value}:{remaining}");

    private bool OfferDredgeTurnDraw(MatchState state, IEffectRuntime runtime)
    {
        var player = state.ActivePlayer;
        if (state.Stack.Count != 0 || state.Phase != nameof(MagicPhase.Draw)
            || !state.TryGetPlayer(player, out var seat) || seat.HasLost) return false;
        var candidates = Dredge.Candidates(state, player);
        if (!Dredge.Asks(state, player)) return false;
        runtime.CreateDecision(new DecisionRequest(runtime.NewDecisionId(), player, DecisionKind.ChooseOne,
            DredgeTurnPrompt, Dredge.Options(state, player, candidates), 1, 1, DredgeTurnKey(player, state.TurnNumber)));
        return true;
    }

    private DecisionValidation ValidateDredgeTurnDraw(MatchState state, DecisionRequest request, DecisionAnswer answer)
    {
        var shape = DecisionValidator.Validate(request, answer);
        if (!shape.Success) return shape;
        var parts = request.AbilityId![DredgeTurnPrefix.Length..].Split(':');
        var ok = parts.Length == 2
            && int.TryParse(parts[0], NumberStyles.None, CultureInfo.InvariantCulture, out var seat)
            && int.TryParse(parts[1], NumberStyles.None, CultureInfo.InvariantCulture, out var turn)
            && request.AbilityId == DredgeTurnKey(new PlayerId(seat), turn)
            && request.Player == new PlayerId(seat) && state.ActivePlayer == request.Player && state.TurnNumber == turn
            && state.Phase == nameof(MagicPhase.Draw) && state.Stack.Count == 0
            && !state.Player(request.Player).HasLost
            && request.Kind == DecisionKind.ChooseOne && request.Prompt == DredgeTurnPrompt
            && request.MinSelections == 1 && request.MaxSelections == 1 && !request.RequiresOrdering
            && request.MoveToZone is null && !request.TapOnArrival
            && Dredge.Asks(state, request.Player)
            && request.Options.SequenceEqual(Dredge.Options(state, request.Player, Dredge.Candidates(state, request.Player)));
        return ok ? DecisionValidation.Ok : DecisionValidation.Fail("This dredge choice is no longer available.");
    }

    private DecisionValidation ApplyDredgeTurnDraw(MatchState state, DecisionRequest request, DecisionAnswer answer, IEffectRuntime runtime)
    {
        var validation = ValidateDredgeTurnDraw(state, request, answer);
        if (!validation.Success) return validation;
        state.RemovePendingDecision(request.Id);
        Dredge.Perform(state, runtime, request.Player, answer.SelectedOptionIds is [var chosen] ? chosen : null);
        runtime.Emit(new DecisionMadeEvent(request.Id, request.Player, request.Kind.ToString()));
        return DecisionValidation.Ok;
    }

    /// <summary>Offers the dredge choice for the next card of a resolving draw; true when a question now waits.</summary>
    private bool OfferDredgeDraw(EffectContext context, StackEntry entry, int remaining)
    {
        if (remaining <= 0) return false;
        var candidates = Dredge.Candidates(context.State, context.Controller);
        if (!Dredge.Asks(context.State, context.Controller)) return false;
        var question = new DecisionRequest(context.Runtime.NewDecisionId(), context.Controller, DecisionKind.ChooseOne,
            DredgeDrawPrompt, Dredge.Options(context.State, context.Controller, candidates), 1, 1,
            DredgeDrawKey(context.Resolution.Id, remaining));
        context.Resolution.SuspendForDecision(question.Id);
        context.Runtime.CreateDecision(question);
        return true;
    }

    private static bool TryReadDredgeDrawKey(string? abilityId, out AbilityInstanceId resolution, out int remaining)
    {
        resolution = default;
        remaining = 0;
        if (abilityId is null || !abilityId.StartsWith(DredgeDrawPrefix, StringComparison.Ordinal)) return false;
        var parts = abilityId[DredgeDrawPrefix.Length..].Split(':');
        return parts.Length == 2
            && long.TryParse(parts[0], NumberStyles.None, CultureInfo.InvariantCulture, out var res) && res > 0
            && int.TryParse(parts[1], NumberStyles.None, CultureInfo.InvariantCulture, out remaining) && remaining > 0
            && (resolution = new AbilityInstanceId(res)).Value == res;
    }

    private DecisionValidation ValidateDredgeDraw(MatchState state, DecisionRequest request, DecisionAnswer answer)
    {
        var shape = DecisionValidator.Validate(request, answer);
        if (!shape.Success) return shape;
        var ok = TryReadDredgeDrawKey(request.AbilityId, out var resolution, out _)
            && state.Stack.LastOrDefault(entry => entry.Resolution.Id == resolution && entry.Resolution.SuspendedDecision == request.Id) is { } entry
            && entry.Controller == request.Player
            && request.Kind == DecisionKind.ChooseOne && request.Prompt == DredgeDrawPrompt
            && request.MinSelections == 1 && request.MaxSelections == 1 && !request.RequiresOrdering
            && request.MoveToZone is null && !request.TapOnArrival
            && Dredge.Asks(state, request.Player)
            && request.Options.SequenceEqual(Dredge.Options(state, request.Player, Dredge.Candidates(state, request.Player)));
        return ok ? DecisionValidation.Ok : DecisionValidation.Fail("This dredge choice is no longer available.");
    }

    private DecisionValidation ApplyDredgeDraw(MatchState state, DecisionRequest request, DecisionAnswer answer, IEffectRuntime runtime)
    {
        var validation = ValidateDredgeDraw(state, request, answer);
        if (!validation.Success) return validation;
        TryReadDredgeDrawKey(request.AbilityId, out var resolution, out var remaining);
        var entry = state.Stack.LastOrDefault(candidate => candidate.Resolution.Id == resolution)!;
        Dredge.Perform(state, runtime, request.Player, answer.SelectedOptionIds is [var chosen] ? chosen : null);
        runtime.Emit(new DecisionMadeEvent(request.Id, request.Player, request.Kind.ToString()));
        remaining--;
        if (remaining > 0 && Dredge.Asks(state, request.Player))
        {
            var context = new EffectContext(state, entry.Controller, entry.Resolution, runtime);
            OfferDredgeDraw(context, entry, remaining);
            return DecisionValidation.Ok;
        }
        if (remaining > 0 && !UnderrealmLichDraw.ActiveFor(state, request.Player)) runtime.DrawCard(request.Player, remaining);
        state.PopStack();
        var program = entry.Resolution.Ability.Effects;
        var drawIndex = program.TakeWhile(effect => effect is not DrawCardsEffect { Who: null }).Count();
        if (drawIndex < program.Count && program.Skip(drawIndex + 1).Any())
            ExecuteResolutionEffects(program.Skip(drawIndex + 1),
                new EffectContext(state, entry.Controller, entry.Resolution, runtime), entry);
        else
            CompleteResolution(state, entry, runtime);
        return DecisionValidation.Ok;
    }
}
