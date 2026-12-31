// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using System.Globalization;
using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>
/// "When Plaguecrafter enters the battlefield, each player sacrifices a
/// creature or planeswalker. Each player who can't discards a card."
/// (Plaguecrafter): players choose in turn order starting with the trigger's
/// controller (each choice final before the next player is asked); a player
/// with no creature or planeswalker discards a card instead. A sequential
/// dispatcher process with progress in the question keys.
/// </summary>
internal static class PlaguecrafterTriggers
{
    internal static string TextFor(string name) =>
        $"When {name} enters the battlefield, each player sacrifices a creature or planeswalker. Each player who can't discards a card.";

    internal static TriggeredAbility? Read(XmageCard card, string text, int index) =>
        text.Trim() == TextFor(card.Name)
            ? new TriggeredAbility($"{card.Id}:event{index}", $"{card.Name} enters", TriggerType.OnEnterBattlefield,
                [], [], [new PlaguecrafterEffect()], text.Trim(), [])
            : null;

    internal static bool Supports(CardDefinition definition, TriggeredAbility ability) =>
        ability is { Trigger: TriggerType.OnEnterBattlefield, Costs.Count: 0, Targets.Count: 0, Conditions.Count: 0,
            NeedsOnBattlefield: true, Step.Length: 0, Effects: [PlaguecrafterEffect] }
        && ability.Text == TextFor(definition.Name);
}

internal sealed class PlaguecrafterEffect : EffectComponent
{
    public override string Id => "magic:plaguecrafter-process";
    public override string Describe() =>
        "each player sacrifices a creature or planeswalker; players who can't discard a card";

    public override void Resolve(EffectContext context)
    {
        var order = PlaguecrafterProcess.PlayerOrder(context.State, context.Controller);
        for (var seat = 0; seat < order.Count; seat++)
        {
            if (PlaguecrafterProcess.AskNext(context.State, context.Runtime, context.Resolution.Id, order, seat)) return;
        }
        context.Log("No player has anything to sacrifice or discard.");
    }
}

internal static class PlaguecrafterProcess
{
    internal const string Prefix = "magic.plaguecrafter:";
    internal const string SacrificePrompt = "Sacrifice a creature or planeswalker.";
    internal const string DiscardPrompt = "Discard a card.";

    internal static string KeyPrefix(AbilityInstanceId resolution) =>
        FormattableString.Invariant($"{Prefix}{resolution.Value}:");

    internal static bool IsChoice(DecisionRequest request) =>
        request.AbilityId?.StartsWith(Prefix, StringComparison.Ordinal) == true;

    internal static IReadOnlyList<PlayerId> PlayerOrder(MatchState state, PlayerId first)
    {
        var seats = state.Players.Select(player => player.Id).ToArray();
        var start = Array.IndexOf(seats, first);
        if (start < 0) return seats;
        return [.. seats.Skip(start), .. seats.Take(start)];
    }

    internal static DecisionOption[] SacrificeOptions(MatchState state, PlayerId player) =>
        state.Battlefields
            .Where(card => card.Controller == player
                && (MagicRules.HasCurrentType(state, card.Id, MagicCardTypes.Creature)
                    || MagicRules.HasCurrentType(state, card.Id, MagicCardTypes.Planeswalker)))
            .OrderBy(card => card.Id.Value)
            .Select(card => new DecisionOption(card.Id.Value.ToString(CultureInfo.InvariantCulture),
                state.Cards.GetDefinition(card.Id).Name, card.Id)).ToArray();

    internal static DecisionOption[] DiscardOptions(MatchState state, PlayerId player) =>
        state.Zone(ZoneId.Of(ZoneKind.Hand, player)).Order
            .Select(id => new DecisionOption(id.Value.ToString(CultureInfo.InvariantCulture),
                state.Cards.GetDefinition(id).Name, id)).ToArray();

    /// <summary>Asks this seat its sacrifice-or-discard question; false when it has neither.</summary>
    internal static bool AskNext(MatchState state, IEffectRuntime runtime, AbilityInstanceId resolution,
        IReadOnlyList<PlayerId> order, int seat)
    {
        var player = order[seat];
        var sacrifices = SacrificeOptions(state, player);
        string prompt;
        DecisionOption[] options;
        if (sacrifices.Length > 0) { prompt = SacrificePrompt; options = sacrifices; }
        else
        {
            options = DiscardOptions(state, player);
            if (options.Length == 0) return false;
            prompt = DiscardPrompt;
        }
        runtime.CreateDecision(new DecisionRequest(runtime.NewDecisionId(), player, DecisionKind.ChooseOne,
            prompt, options, 1, 1,
            FormattableString.Invariant($"{Prefix}{resolution.Value}:{seat}")));
        return true;
    }
}

public sealed partial class MagicRules
{
    private DecisionValidation ApplyPlaguecrafter(MatchState state, DecisionRequest request, DecisionAnswer answer, IEffectRuntime runtime)
    {
        const string unavailable = "That Plaguecrafter choice is no longer available.";
        var entry = state.Stack.LastOrDefault();
        if (entry is null) return DecisionValidation.Fail(unavailable);
        var key = request.AbilityId!.Substring(PlaguecrafterProcess.Prefix.Length).Split(':');
        if (key.Length != 2
            || !long.TryParse(key[0], NumberStyles.None, CultureInfo.InvariantCulture, out var resolutionId)
            || !int.TryParse(key[1], NumberStyles.None, CultureInfo.InvariantCulture, out var seat)
            || entry.Resolution.Id.Value != resolutionId)
            return DecisionValidation.Fail(unavailable);
        var order = PlaguecrafterProcess.PlayerOrder(state, entry.Controller);
        if (seat < 0 || seat >= order.Count || request.Player != order[seat])
            return DecisionValidation.Fail(unavailable);
        var validation = DecisionValidator.Validate(request, answer);
        if (!validation.Success) return validation;

        var sacrificeExpected = PlaguecrafterProcess.SacrificeOptions(state, request.Player);
        var discarding = sacrificeExpected.Length == 0;
        var expected = discarding ? PlaguecrafterProcess.DiscardOptions(state, request.Player) : sacrificeExpected;
        if (request.Kind != DecisionKind.ChooseOne
            || request.Prompt != (discarding ? PlaguecrafterProcess.DiscardPrompt : PlaguecrafterProcess.SacrificePrompt)
            || request.MinSelections != 1 || request.MaxSelections != 1 || request.RequiresOrdering
            || request.MoveToZone is not null || request.TapOnArrival
            || !request.Options.SequenceEqual(expected))
            return DecisionValidation.Fail(unavailable);

        state.RemovePendingDecision(request.Id);
        runtime.Emit(new DecisionMadeEvent(request.Id, request.Player, request.Kind.ToString()));
        var chosen = request.Options.Single(option => option.Id == answer.SelectedOptionIds[0]).Card!.Value;
        if (discarding)
        {
            var owner = state.Cards.Get(chosen).Owner;
            runtime.MoveCard(chosen, ZoneId.Of(ZoneKind.Graveyard, owner));
            runtime.Log(FormattableString.Invariant($"{request.Player} discards {state.Cards.GetDefinition(chosen).Name}."));
        }
        else
        {
            runtime.SacrificePermanentsTogether([chosen]);
            runtime.Log(FormattableString.Invariant($"{request.Player} sacrifices {state.Cards.GetDefinition(chosen).Name}."));
        }
        for (var next = seat + 1; next < order.Count; next++)
        {
            if (PlaguecrafterProcess.AskNext(state, runtime, entry.Resolution.Id, order, next))
                return DecisionValidation.Ok;
        }
        state.PopStack();
        var program = entry.Resolution.Ability.Effects;
        var index = -1;
        for (var i = 0; i < program.Count; i++)
            if (program[i] is PlaguecrafterEffect) { index = i; break; }
        var remaining = index >= 0 ? program.Skip(index + 1).ToArray() : [];
        if (remaining.Length > 0)
            ExecuteResolutionEffects(remaining, new EffectContext(state, entry.Controller, entry.Resolution, runtime), entry);
        else
            CompleteResolution(state, entry, runtime);
        return DecisionValidation.Ok;
    }
}
