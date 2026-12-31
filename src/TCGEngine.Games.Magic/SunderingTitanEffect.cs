// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using System.Globalization;
using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>
/// "When Sundering Titan enters the battlefield or leaves the battlefield,
/// choose a land of each basic land type, then destroy those lands."
/// (Sundering Titan): the controller chooses one land of each basic type in
/// turn (types with no land are skipped), then the chosen lands are destroyed
/// together. A sequential dispatcher process with progress in the question
/// keys (the Plaguecrafter pattern); ReadDual supplies the two halves.
/// </summary>
internal static class SunderingTitanTriggers
{
    internal const string Body = "choose a land of each basic land type, then destroy those lands.";

    internal static string EntryTextFor(string name) => $"When {name} enters the battlefield, {Body}";
    internal static string LeavesTextFor(string name) => $"When {name} leaves the battlefield, {Body}";

    internal static TriggeredAbility? Read(XmageCard card, string text, int index)
    {
        var trimmed = text.Trim();
        if (trimmed == EntryTextFor(card.Name))
            return new TriggeredAbility($"{card.Id}:event{index}", $"{card.Name} enters", TriggerType.OnEnterBattlefield,
                [], [], [new SunderingTitanEffect()], trimmed, [], needsOnBattlefield: true, step: "");
        if (trimmed == LeavesTextFor(card.Name))
            return new TriggeredAbility($"{card.Id}:event{index}", $"{card.Name} leaves", TriggerType.OnLeavesBattlefield,
                [], [], [new SunderingTitanEffect()], trimmed, [SelfDeparture.Condition], needsOnBattlefield: false, step: "");
        return null;
    }

    internal static bool Supports(CardDefinition definition, TriggeredAbility ability) =>
        SupportsEntry(definition, ability) || SupportsLeaves(definition, ability);

    private static bool SupportsEntry(CardDefinition definition, TriggeredAbility ability) =>
        ability is { Trigger: TriggerType.OnEnterBattlefield, Costs.Count: 0, Targets.Count: 0, Conditions.Count: 0,
            NeedsOnBattlefield: true, Step.Length: 0, Effects: [SunderingTitanEffect] }
        && ability.Text == EntryTextFor(definition.Name);

    private static bool SupportsLeaves(CardDefinition definition, TriggeredAbility ability) =>
        ability is { Trigger: TriggerType.OnLeavesBattlefield, Costs.Count: 0, Targets.Count: 0,
            NeedsOnBattlefield: false, Step.Length: 0, Effects: [SunderingTitanEffect] }
        && ability.Text == LeavesTextFor(definition.Name)
        && ability.Conditions.Count == 1 && ReferenceEquals(ability.Conditions[0], SelfDeparture.Condition);
}

internal sealed class SunderingTitanEffect : EffectComponent
{
    public override string Id => "magic:sundering-titan-process";
    public override string Describe() =>
        "choose a land of each basic land type, then destroy those lands";

    public override void Resolve(EffectContext context)
    {
        if (SunderingTitanProcess.AskFrom(context.State, context.Runtime, context.Resolution.Id,
                context.Controller, 0, []))
            return;
        context.Log("No lands were chosen.");
    }
}

internal static class SunderingTitanProcess
{
    internal const string Prefix = "magic.sundering-titan:";
    internal static readonly string[] BasicTypes = ["Plains", "Island", "Swamp", "Mountain", "Forest"];

    internal static string KeyPrefix(AbilityInstanceId resolution) =>
        FormattableString.Invariant($"{Prefix}{resolution.Value}:");

    internal static bool IsChoice(DecisionRequest request) =>
        request.AbilityId?.StartsWith(Prefix, StringComparison.Ordinal) == true;

    internal static string PromptFor(string type) => FormattableString.Invariant($"Choose a {type} land to destroy.");

    internal static DecisionOption[] OptionsFor(MatchState state, string type) =>
        state.Battlefields
            .Where(card => MagicRules.HasCurrentType(state, card.Id, MagicCardTypes.Land)
                && MagicRules.HasCurrentSubtype(state, card.Id, type))
            .OrderBy(card => card.Id.Value)
            .Select(card => new DecisionOption(card.Id.Value.ToString(CultureInfo.InvariantCulture),
                state.Cards.GetDefinition(card.Id).Name, card.Id)).ToArray();

    /// <summary>Asks the next type that has a land; false when every type is done.</summary>
    internal static bool AskFrom(MatchState state, IEffectRuntime runtime, AbilityInstanceId resolution,
        PlayerId player, int typeIndex, IReadOnlyList<CardInstanceId> chosen)
    {
        for (var type = typeIndex; type < BasicTypes.Length; type++)
        {
            var options = OptionsFor(state, BasicTypes[type]);
            if (options.Length == 0) continue;
            var csv = string.Join(",", chosen.Select(id => id.Value.ToString(CultureInfo.InvariantCulture)));
            runtime.CreateDecision(new DecisionRequest(runtime.NewDecisionId(), player, DecisionKind.ChooseOne,
                PromptFor(BasicTypes[type]), options, 1, 1,
                FormattableString.Invariant($"{Prefix}{resolution.Value}:{type}:{csv}")));
            return true;
        }
        return false;
    }
}

public sealed partial class MagicRules
{
    private DecisionValidation ApplySunderingTitan(MatchState state, DecisionRequest request, DecisionAnswer answer, IEffectRuntime runtime)
    {
        const string unavailable = "That Sundering Titan choice is no longer available.";
        var entry = state.Stack.LastOrDefault();
        if (entry is null) return DecisionValidation.Fail(unavailable);
        var key = request.AbilityId!.Substring(SunderingTitanProcess.Prefix.Length).Split(':');
        if (key.Length != 3
            || !long.TryParse(key[0], NumberStyles.None, CultureInfo.InvariantCulture, out var resolutionId)
            || !int.TryParse(key[1], NumberStyles.None, CultureInfo.InvariantCulture, out var typeIndex)
            || entry.Resolution.Id.Value != resolutionId
            || typeIndex < 0 || typeIndex >= SunderingTitanProcess.BasicTypes.Length
            || request.Player != entry.Controller)
            return DecisionValidation.Fail(unavailable);
        var chosen = new List<CardInstanceId>();
        if (key[2].Length > 0)
        {
            foreach (var part in key[2].Split(','))
            {
                if (!long.TryParse(part, NumberStyles.None, CultureInfo.InvariantCulture, out var chosenId))
                    return DecisionValidation.Fail(unavailable);
                chosen.Add(new CardInstanceId(chosenId));
            }
        }
        var validation = DecisionValidator.Validate(request, answer);
        if (!validation.Success) return validation;

        var expected = SunderingTitanProcess.OptionsFor(state, SunderingTitanProcess.BasicTypes[typeIndex]);
        if (request.Kind != DecisionKind.ChooseOne
            || request.Prompt != SunderingTitanProcess.PromptFor(SunderingTitanProcess.BasicTypes[typeIndex])
            || request.MinSelections != 1 || request.MaxSelections != 1 || request.RequiresOrdering
            || request.MoveToZone is not null || request.TapOnArrival
            || !request.Options.SequenceEqual(expected))
            return DecisionValidation.Fail(unavailable);

        state.RemovePendingDecision(request.Id);
        runtime.Emit(new DecisionMadeEvent(request.Id, request.Player, request.Kind.ToString()));
        chosen.Add(request.Options.Single(option => option.Id == answer.SelectedOptionIds[0]).Card!.Value);

        if (SunderingTitanProcess.AskFrom(state, runtime, entry.Resolution.Id, entry.Controller, typeIndex + 1, chosen))
            return DecisionValidation.Ok;

        var victims = chosen.Where(id => state.Battlefields.Any(card => card.Id == id)).ToArray();
        if (victims.Length > 0)
        {
            runtime.DestroyPermanentsTogether(victims, "Sundering Titan");
            runtime.Log(FormattableString.Invariant(
                $"Sundering Titan destroys {string.Join(", ", victims.Select(id => state.Cards.GetDefinition(id).Name))}."));
        }
        state.PopStack();
        var program = entry.Resolution.Ability.Effects;
        var index = -1;
        for (var i = 0; i < program.Count; i++)
            if (program[i] is SunderingTitanEffect) { index = i; break; }
        var remaining = index >= 0 ? program.Skip(index + 1).ToArray() : [];
        if (remaining.Length > 0)
            ExecuteResolutionEffects(remaining, new EffectContext(state, entry.Controller, entry.Resolution, runtime), entry);
        else
            CompleteResolution(state, entry, runtime);
        return DecisionValidation.Ok;
    }
}
