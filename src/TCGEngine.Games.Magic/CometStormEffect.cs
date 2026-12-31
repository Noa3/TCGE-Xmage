// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using System.Globalization;
using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>
/// "Multikicker {1}. Choose any target, then choose another any target for each
/// time Comet Storm was kicked. Comet Storm deals X damage to each of them."
/// (Comet Storm): the target count scales with the multikicker count, which no
/// fixed target spec can express, so the targets are chosen on resolution (a
/// moment later than CR 601.2c puts the choice, with the same recipients).
/// The announced-X machinery cannot own it (its program wrapper cannot suspend
/// for this choice), so the recipe admits the cost in the shared gates instead.
/// </summary>
internal static class CometStormRecipe
{
    internal const string Name = "Comet Storm";
    internal const string Text =
        "Choose any target, then choose another any target for each time Comet Storm was kicked. Comet Storm deals X damage to each of them.";

    internal static bool Matches(CardDefinition definition) =>
        definition.Name == Name
        && definition.OracleText.Split('$').Any(field => field.Trim() == Text)
        && definition.PrintedManaCost?.Contains("{X}", StringComparison.Ordinal) == true;
}

internal sealed class CometStormEffect : EffectComponent
{
    public override string Id => "comet-storm:choose-targets";
    public override string Describe() =>
        "choose any target, then another any target for each time it was kicked; deals X damage to each of them";

    public override void Resolve(EffectContext context)
    {
        var kicks = context.State.Cards.TryGet(context.Resolution.Source) is { } source ? Multikicker.TimesOf(source) : 0;
        var options = CometProcess.Options(context.State, context.Controller);
        if (options.Length == 0)
        {
            context.Log("Comet Storm has no legal targets.");
            return;
        }
        CometProcess.Ask(context.State, context.Runtime, context.Resolution.Id, context.Controller, 1 + kicks, options);
    }
}

internal static class CometProcess
{
    internal const string Prefix = "magic.comet-storm:";
    internal const string PromptText = "Choose targets for Comet Storm.";

    internal static string KeyPrefix(AbilityInstanceId resolution) =>
        FormattableString.Invariant($"{Prefix}{resolution.Value}:");

    internal static bool IsChoice(DecisionRequest request) =>
        request.AbilityId?.StartsWith(Prefix, StringComparison.Ordinal) == true;

    internal static DecisionOption[] Options(MatchState state, PlayerId chooser)
    {
        var spec = new DamageTargetSpec();
        var options = spec.GetLegalTargets(state, chooser)
            .Select(id => new DecisionOption(FormattableString.Invariant($"card:{id.Value}"),
                state.Cards.GetDefinition(id).Name, id)).ToList();
        options.AddRange(new PlayerTargetSpec().GetLegalPlayerTargets(state, chooser)
            .Select(player => new DecisionOption(FormattableString.Invariant($"player:{player.Value}"),
                state.Player(player).DisplayName)));
        return options.ToArray();
    }

    internal static int Wanted(MatchState state, CardInstanceId source, int optionCount) =>
        Math.Min(1 + (state.Cards.TryGet(source) is { } card ? Multikicker.TimesOf(card) : 0), optionCount);

    internal static void Ask(MatchState state, IEffectRuntime runtime, AbilityInstanceId resolution,
        PlayerId chooser, int wanted, DecisionOption[] options)
    {
        var seat = state.Players.ToList().IndexOf(state.Player(chooser));
        var count = Math.Min(wanted, options.Length);
        runtime.CreateDecision(new DecisionRequest(runtime.NewDecisionId(), chooser, DecisionKind.ChooseCard,
            PromptText, options, count, count,
            FormattableString.Invariant($"{Prefix}{resolution.Value}:{seat}")));
    }
}

public sealed partial class MagicRules
{
    private DecisionValidation ApplyCometStorm(MatchState state, DecisionRequest request, DecisionAnswer answer, IEffectRuntime runtime)
    {
        const string unavailable = "That Comet Storm choice is no longer available.";
        var entry = state.Stack.LastOrDefault();
        if (entry is null) return DecisionValidation.Fail(unavailable);
        var key = request.AbilityId!.Substring(CometProcess.Prefix.Length).Split(':');
        if (key.Length != 2
            || !long.TryParse(key[0], NumberStyles.None, CultureInfo.InvariantCulture, out var resolutionId)
            || !int.TryParse(key[1], NumberStyles.None, CultureInfo.InvariantCulture, out var seat)
            || entry.Resolution.Id.Value != resolutionId
            || seat < 0 || seat >= state.Players.Count
            || request.Player != state.Players[seat].Id)
            return DecisionValidation.Fail(unavailable);
        var validation = DecisionValidator.Validate(request, answer);
        if (!validation.Success) return validation;

        var options = CometProcess.Options(state, request.Player);
        var wanted = CometProcess.Wanted(state, entry.SourceCard, options.Length);
        if (request.Kind != DecisionKind.ChooseCard || request.Prompt != CometProcess.PromptText
            || request.MinSelections != wanted || request.MaxSelections != wanted || request.RequiresOrdering
            || request.MoveToZone is not null || request.TapOnArrival
            || !request.Options.SequenceEqual(options))
            return DecisionValidation.Fail(unavailable);

        state.RemovePendingDecision(request.Id);
        runtime.Emit(new DecisionMadeEvent(request.Id, request.Player, request.Kind.ToString()));
        var x = XValue.TryRead(entry.Resolution.ChosenModes, out var announced) ? announced : 0;
        foreach (var chosen in answer.SelectedOptionIds)
        {
            if (chosen.StartsWith("card:", StringComparison.Ordinal)
                && long.TryParse(chosen["card:".Length..], NumberStyles.None, CultureInfo.InvariantCulture, out var cardValue))
            {
                var target = new CardInstanceId(cardValue);
                if (state.Cards.TryGet(target) is { Zone.Kind: ZoneKind.Battlefield })
                    DealSourceDamageToPermanent(state, runtime, entry.SourceCard, target, x, "Comet Storm");
            }
            else if (chosen.StartsWith("player:", StringComparison.Ordinal)
                && int.TryParse(chosen["player:".Length..], NumberStyles.None, CultureInfo.InvariantCulture, out var playerValue))
            {
                var player = new PlayerId(playerValue);
                if (state.TryGetPlayer(player, out var seatRecord) && !seatRecord.HasLost)
                    runtime.DealDamageToPlayer(new PlayerDamage(entry.SourceCard, entry.Controller, player, x));
            }
        }

        state.PopStack();
        var program = entry.Resolution.Ability.Effects;
        var index = -1;
        for (var i = 0; i < program.Count; i++)
            if (program[i] is CometStormEffect) { index = i; break; }
        var remaining = index >= 0 ? program.Skip(index + 1).ToArray() : [];
        if (remaining.Length > 0)
            ExecuteResolutionEffects(remaining, new EffectContext(state, entry.Controller, entry.Resolution, runtime), entry);
        else
            CompleteResolution(state, entry, runtime);
        return DecisionValidation.Ok;
    }
}
