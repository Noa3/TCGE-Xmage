// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using System.Globalization;
using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>
/// "When Cataclysmic Gearhulk enters the battlefield, each player chooses an
/// artifact, a creature, an enchantment, and a planeswalker from among the
/// nonland permanents they control, then sacrifices the rest."
/// (Cataclysmic Gearhulk): players choose in turn order starting with the
/// trigger's controller, one permanent of each listed type they control
/// (a permanent of several types may answer more than one category), then
/// every unchosen nonland permanent is sacrificed together. A sequential
/// dispatcher process with progress in the question keys (the Plaguecrafter
/// pattern); the official simultaneous choice is a sequential deviation.
/// </summary>
internal static class CataclysmicGearhulkTriggers
{
    internal static string TextFor(string name) =>
        $"When {name} enters the battlefield, each player chooses an artifact, a creature, an enchantment, and a planeswalker from among the nonland permanents they control, then sacrifices the rest.";

    internal static TriggeredAbility? Read(XmageCard card, string text, int index) =>
        text.Trim() == TextFor(card.Name)
            ? new TriggeredAbility($"{card.Id}:event{index}", $"{card.Name} enters", TriggerType.OnEnterBattlefield,
                [], [], [new CataclysmicGearhulkEffect()], text.Trim(), [], needsOnBattlefield: true, step: "")
            : null;

    internal static bool Supports(CardDefinition definition, TriggeredAbility ability) =>
        ability is { Trigger: TriggerType.OnEnterBattlefield, Costs.Count: 0, Targets.Count: 0, Conditions.Count: 0,
            NeedsOnBattlefield: true, Step.Length: 0, Effects: [CataclysmicGearhulkEffect] }
        && ability.Text == TextFor(definition.Name);
}

internal sealed class CataclysmicGearhulkEffect : EffectComponent
{
    public override string Id => "magic:cataclysmic-gearhulk-process";
    public override string Describe() =>
        "each player chooses an artifact, a creature, an enchantment, and a planeswalker, then sacrifices the rest of their nonland permanents";

    public override void Resolve(EffectContext context)
    {
        var order = CataclysmicGearhulkProcess.PlayerOrder(context.State, context.Controller);
        if (CataclysmicGearhulkProcess.AskFrom(context.State, context.Runtime, context.Resolution.Id, order, 0, 0, []))
            return;
        context.Log("No nonland permanents to sacrifice.");
    }
}

internal static class CataclysmicGearhulkProcess
{
    internal const string Prefix = "magic.cataclysmic-gearhulk:";
    internal static readonly string[] Types = ["artifact", "creature", "enchantment", "planeswalker"];

    internal static string KeyPrefix(AbilityInstanceId resolution) =>
        FormattableString.Invariant($"{Prefix}{resolution.Value}:");

    internal static bool IsChoice(DecisionRequest request) =>
        request.AbilityId?.StartsWith(Prefix, StringComparison.Ordinal) == true;

    internal static string PromptFor(string type) =>
        FormattableString.Invariant($"Choose an {type} to keep.");

    internal static IReadOnlyList<PlayerId> PlayerOrder(MatchState state, PlayerId first)
    {
        var seats = state.Players.Select(player => player.Id).ToArray();
        var start = Array.IndexOf(seats, first);
        if (start < 0) return seats;
        return [.. seats.Skip(start), .. seats.Take(start)];
    }

    internal static DecisionOption[] OptionsFor(MatchState state, PlayerId player, int typeIndex)
    {
        var type = typeIndex switch
        {
            0 => MagicCardTypes.Artifact,
            1 => MagicCardTypes.Creature,
            2 => MagicCardTypes.Enchantment,
            _ => MagicCardTypes.Planeswalker,
        };
        return state.Battlefields
            .Where(card => card.Controller == player
                && !MagicRules.HasCurrentType(state, card.Id, MagicCardTypes.Land)
                && MagicRules.HasCurrentType(state, card.Id, type))
            .OrderBy(card => card.Id.Value)
            .Select(card => new DecisionOption(card.Id.Value.ToString(CultureInfo.InvariantCulture),
                state.Cards.GetDefinition(card.Id).Name, card.Id)).ToArray();
    }

    /// <summary>Asks the next seat/type that has a choice; false when every player is done.</summary>
    internal static bool AskFrom(MatchState state, IEffectRuntime runtime, AbilityInstanceId resolution,
        IReadOnlyList<PlayerId> order, int seat, int typeIndex, IReadOnlyList<CardInstanceId> chosen)
    {
        for (var s = seat; s < order.Count; s++)
        {
            for (var t = s == seat ? typeIndex : 0; t < Types.Length; t++)
            {
                var options = OptionsFor(state, order[s], t);
                if (options.Length == 0) continue;
                var csv = string.Join(",", chosen.Select(id => id.Value.ToString(CultureInfo.InvariantCulture)));
                runtime.CreateDecision(new DecisionRequest(runtime.NewDecisionId(), order[s], DecisionKind.ChooseOne,
                    PromptFor(Types[t]), options, 1, 1,
                    FormattableString.Invariant($"{Prefix}{resolution.Value}:{s}:{t}:{csv}")));
                return true;
            }
        }
        return false;
    }
}

public sealed partial class MagicRules
{
    private DecisionValidation ApplyCataclysmicGearhulk(MatchState state, DecisionRequest request, DecisionAnswer answer, IEffectRuntime runtime)
    {
        const string unavailable = "That Cataclysmic Gearhulk choice is no longer available.";
        var entry = state.Stack.LastOrDefault();
        if (entry is null) return DecisionValidation.Fail(unavailable);
        var key = request.AbilityId!.Substring(CataclysmicGearhulkProcess.Prefix.Length).Split(':');
        if (key.Length != 4
            || !long.TryParse(key[0], NumberStyles.None, CultureInfo.InvariantCulture, out var resolutionId)
            || !int.TryParse(key[1], NumberStyles.None, CultureInfo.InvariantCulture, out var seat)
            || !int.TryParse(key[2], NumberStyles.None, CultureInfo.InvariantCulture, out var typeIndex)
            || entry.Resolution.Id.Value != resolutionId
            || typeIndex < 0 || typeIndex >= CataclysmicGearhulkProcess.Types.Length)
            return DecisionValidation.Fail(unavailable);
        var order = CataclysmicGearhulkProcess.PlayerOrder(state, entry.Controller);
        if (seat < 0 || seat >= order.Count || request.Player != order[seat])
            return DecisionValidation.Fail(unavailable);
        var chosen = new List<CardInstanceId>();
        if (key[3].Length > 0)
        {
            foreach (var part in key[3].Split(','))
            {
                if (!long.TryParse(part, NumberStyles.None, CultureInfo.InvariantCulture, out var chosenId))
                    return DecisionValidation.Fail(unavailable);
                chosen.Add(new CardInstanceId(chosenId));
            }
        }
        var validation = DecisionValidator.Validate(request, answer);
        if (!validation.Success) return validation;

        var expected = CataclysmicGearhulkProcess.OptionsFor(state, request.Player, typeIndex);
        if (request.Kind != DecisionKind.ChooseOne
            || request.Prompt != CataclysmicGearhulkProcess.PromptFor(CataclysmicGearhulkProcess.Types[typeIndex])
            || request.MinSelections != 1 || request.MaxSelections != 1 || request.RequiresOrdering
            || request.MoveToZone is not null || request.TapOnArrival
            || !request.Options.SequenceEqual(expected))
            return DecisionValidation.Fail(unavailable);

        state.RemovePendingDecision(request.Id);
        runtime.Emit(new DecisionMadeEvent(request.Id, request.Player, request.Kind.ToString()));
        chosen.Add(request.Options.Single(option => option.Id == answer.SelectedOptionIds[0]).Card!.Value);
        runtime.Log(FormattableString.Invariant(
            $"{request.Player} keeps {state.Cards.GetDefinition(chosen[^1]).Name}."));

        if (CataclysmicGearhulkProcess.AskFrom(state, runtime, entry.Resolution.Id, order, seat, typeIndex + 1, chosen))
            return DecisionValidation.Ok;

        var keep = chosen.ToHashSet();
        var victims = state.Battlefields
            .Where(card => !MagicRules.HasCurrentType(state, card.Id, MagicCardTypes.Land) && !keep.Contains(card.Id))
            .OrderBy(card => card.Id.Value)
            .Select(card => card.Id)
            .ToArray();
        if (victims.Length > 0)
        {
            runtime.SacrificePermanentsTogether(victims);
            runtime.Log(FormattableString.Invariant(
                $"The rest are sacrificed: {string.Join(", ", victims.Select(id => state.Cards.GetDefinition(id).Name))}."));
        }
        state.PopStack();
        var program = entry.Resolution.Ability.Effects;
        var index = -1;
        for (var i = 0; i < program.Count; i++)
            if (program[i] is CataclysmicGearhulkEffect) { index = i; break; }
        var remaining = index >= 0 ? program.Skip(index + 1).ToArray() : [];
        if (remaining.Length > 0)
            ExecuteResolutionEffects(remaining, new EffectContext(state, entry.Controller, entry.Resolution, runtime), entry);
        else
            CompleteResolution(state, entry, runtime);
        return DecisionValidation.Ok;
    }
}
