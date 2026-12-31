// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using System.Globalization;
using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>
/// "If you would draw a card during your draw step, instead you may skip that draw. If you
/// do, until your next turn, you can't be attacked except by creatures with flying and/or
/// islandwalk." (Island Sanctuary): a draw-step replacement offered where the turn draw
/// would happen (the Dredge pattern in MagicRules' phase advance), and a protection stamp
/// on the skipping player consulted by ValidateAttack until their next turn.
/// </summary>
internal static class IslandSanctuaryStatics
{
    internal const string Line = "If you would draw a card during your draw step, instead you may skip that draw. If you do, until your next turn, you can't be attacked except by creatures with flying and/or islandwalk.";
    internal const string Prefix = "magic.island-sanctuary-skip:";
    internal const string ProtectionKey = "magic.island-sanctuary-until";
    internal const string Prompt = "Skip your draw step?";
    internal const string SkipId = "skip";

    internal static bool IsLine(string line) => line.Trim() == Line;

    internal static bool IsSource(CardDefinition definition) =>
        definition.OracleText.Split('$').Any(IsLine);

    private static bool Matches(CardDefinition card) =>
        card.OracleText.Split('$').Where(field => field.Trim().Length > 0).ToArray() is var fields && fields.Length == 1
        && IsLine(fields[0])
        && card.Keywords.Count == 0 && card.Stats.Extra.Count == 0;

    internal static ICardAbility? ReadSpell(CardDefinition card, MagicMana.ManaCost? cost) =>
        Matches(card)
            ? new ActivatedAbility(card.Id + ":spell", "Cast " + card.Name,
                [new MagicManaCost(cost ?? new MagicMana.ManaCost(card.ManaValue, Array.Empty<MagicColors>()))], [], [], card.OracleText)
            : null;

    internal static bool Accept(MagicCardPool pool, CardDefinition definition) => Matches(definition)
        && pool.SpellEntryOf(definition.Id) is ActivatedAbility
            { IsManaAbility: false, CanActivateOnSelf: true, Activation.Count: 0, Targets.Count: 0, Effects.Count: 0 } spell
        && spell.Text == definition.OracleText
        && pool.GetAbilities(definition).Count == 0;

    internal static bool Prints(MatchState state, CardInstance card) =>
        !card.IsFaceDown && state.Cards.GetDefinition(card.Id).OracleText is var text
        && text.Split('$').Any(field => IsLine(field));

    internal static bool ActiveFor(MatchState state, PlayerId player) =>
        state.Battlefields.Any(card => card.Controller == player && Prints(state, card));

    internal static bool IsSkipChoice(DecisionRequest request) =>
        request.AbilityId?.StartsWith(Prefix, StringComparison.Ordinal) == true;

    private static string KeyFor(PlayerId player, int turn) =>
        FormattableString.Invariant($"{Prefix}{player.Value}:{turn}");

    /// <summary>Whether the protection stamp runs on this turn (it ends when the next turn begins).</summary>
    internal static bool IsProtected(MatchState state, PlayerId player) =>
        state.Player(player).Resources[ProtectionKey] > state.TurnNumber;
}

public sealed partial class MagicRules
{
    private bool OfferIslandSanctuarySkip(MatchState state, IEffectRuntime runtime)
    {
        var player = state.ActivePlayer;
        if (state.Stack.Count != 0 || state.Phase != nameof(MagicPhase.Draw)
            || !state.TryGetPlayer(player, out var seat) || seat.HasLost) return false;
        if (!IslandSanctuaryStatics.ActiveFor(state, player)) return false;
        runtime.CreateDecision(new DecisionRequest(runtime.NewDecisionId(), player, DecisionKind.ChooseOne,
            IslandSanctuaryStatics.Prompt,
            [new DecisionOption(IslandSanctuaryStatics.SkipId, "Skip the draw"),
             new DecisionOption(DecisionOptions.Decline, "Draw normally")],
            1, 1, FormattableString.Invariant($"{IslandSanctuaryStatics.Prefix}{player.Value}:{state.TurnNumber}")));
        return true;
    }

    private DecisionValidation ValidateIslandSanctuarySkip(MatchState state, DecisionRequest request, DecisionAnswer answer)
    {
        var shape = DecisionValidator.Validate(request, answer);
        if (!shape.Success) return shape;
        var parts = request.AbilityId![IslandSanctuaryStatics.Prefix.Length..].Split(':');
        var ok = parts.Length == 2
            && int.TryParse(parts[0], NumberStyles.None, CultureInfo.InvariantCulture, out var seat)
            && int.TryParse(parts[1], NumberStyles.None, CultureInfo.InvariantCulture, out var turn)
            && request.AbilityId == FormattableString.Invariant($"{IslandSanctuaryStatics.Prefix}{seat}:{turn}")
            && request.Player == new PlayerId(seat) && state.ActivePlayer == request.Player && state.TurnNumber == turn
            && state.Phase == nameof(MagicPhase.Draw) && state.Stack.Count == 0
            && !state.Player(request.Player).HasLost
            && IslandSanctuaryStatics.ActiveFor(state, request.Player)
            && request.Kind == DecisionKind.ChooseOne && request.Prompt == IslandSanctuaryStatics.Prompt
            && request.MinSelections == 1 && request.MaxSelections == 1 && !request.RequiresOrdering
            && request.MoveToZone is null && !request.TapOnArrival
            && request.Options.Count == 2
            && request.Options[0].Id == IslandSanctuaryStatics.SkipId
            && request.Options[1].Id == DecisionOptions.Decline;
        return ok ? DecisionValidation.Ok : DecisionValidation.Fail("This skip choice is no longer available.");
    }

    private DecisionValidation ApplyIslandSanctuarySkip(MatchState state, DecisionRequest request, DecisionAnswer answer, IEffectRuntime runtime)
    {
        var validation = ValidateIslandSanctuarySkip(state, request, answer);
        if (!validation.Success) return validation;
        state.RemovePendingDecision(request.Id);
        runtime.Emit(new DecisionMadeEvent(request.Id, request.Player, request.Kind.ToString()));
        if (answer.SelectedOptionIds is [IslandSanctuaryStatics.SkipId])
        {
            var order = state.TurnOrder.ToList();
            var distance = order.Count;
            if (order.Count > 0 && order.IndexOf(request.Player) >= 0 && order.IndexOf(state.ActivePlayer) >= 0)
            {
                distance = order.IndexOf(request.Player) - order.IndexOf(state.ActivePlayer);
                if (distance <= 0) distance += order.Count;
            }
            state.Player(request.Player).Resources.Set(IslandSanctuaryStatics.ProtectionKey, checked(state.TurnNumber + distance));
            runtime.Log($"{request.Player} skips their draw and can't be attacked until their next turn (except by flying or islandwalk creatures).");
        }
        else DrawForTurn(state, runtime);
        return DecisionValidation.Ok;
    }
}
