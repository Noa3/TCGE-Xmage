// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using System.Globalization;
using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

internal sealed class TapSelfUnlessPayLifeUpkeepEffect(int life) : EffectComponent
{
    internal int Life { get; } = life;
    public override string Id => $"tap-self-unless-pay-life:{Life}";
    public override string Describe() => $"tap this permanent unless you pay {Life} life";
    public override void Resolve(EffectContext context) =>
        TapSelfUnlessPayLifeProcess.Ask(context.State, context.Runtime, context.Resolution.Id, context.Controller, Life);
}

internal static class TapSelfUnlessPayLifeProcess
{
    internal const string Prefix = "magic.tap-self-unless-pay-life:";
    internal const string PayId = "pay";
    internal const string DeclineId = "decline";

    internal static bool IsChoice(DecisionRequest request) =>
        request.AbilityId?.StartsWith(Prefix, StringComparison.Ordinal) == true;

    internal static string Prompt(int life) => $"Pay {life} life?";

    internal static DecisionOption[] Options(MatchState state, PlayerId payer, int life)
    {
        var options = new List<DecisionOption>();
        if (state.TryGetPlayer(payer, out var player) && player.Life >= life)
            options.Add(new DecisionOption(PayId, $"Pay {life} life"));
        options.Add(new DecisionOption(DeclineId, "Do not pay"));
        return options.ToArray();
    }

    internal static void Ask(MatchState state, IEffectRuntime runtime, AbilityInstanceId resolution, PlayerId payer, int life)
    {
        var seat = state.Players.ToList().IndexOf(state.Player(payer));
        runtime.CreateDecision(new DecisionRequest(runtime.NewDecisionId(), payer, DecisionKind.ChooseOne,
            Prompt(life), Options(state, payer, life), 1, 1,
            FormattableString.Invariant($"{Prefix}{resolution.Value}:0:{seat}:{life}")));
    }
}

public sealed partial class MagicRules
{
    private static bool ShapeOk(DecisionRequest request, string prompt, DecisionOption[] options) =>
        request.Kind == DecisionKind.ChooseOne && request.Prompt == prompt
        && request.MinSelections == 1 && request.MaxSelections == 1 && !request.RequiresOrdering
        && request.MoveToZone is null && !request.TapOnArrival
        && request.Options.SequenceEqual(options);

    private void CompleteSimpleChoice(MatchState state, StackEntry entry, IEffectRuntime runtime, Func<IEffect, bool> marker)
    {
        state.PopStack();
        var program = entry.Resolution.Ability.Effects;
        var index = -1;
        for (var i = 0; i < program.Count; i++)
            if (marker(program[i])) { index = i; break; }
        var remaining = index >= 0 ? program.Skip(index + 1).ToArray() : [];
        if (remaining.Length > 0)
            ExecuteResolutionEffects(remaining, new EffectContext(state, entry.Controller, entry.Resolution, runtime), entry);
        else
            CompleteResolution(state, entry, runtime);
    }

    private DecisionValidation ApplyTapSelfUnlessPayLife(MatchState state, DecisionRequest request, DecisionAnswer answer, IEffectRuntime runtime)
    {
        const string unavailable = "That choice is no longer available.";
        var entry = state.Stack.LastOrDefault();
        if (entry is null) return DecisionValidation.Fail(unavailable);
        var key = request.AbilityId!.Substring(TapSelfUnlessPayLifeProcess.Prefix.Length).Split(':');
        if (key.Length != 4
            || !long.TryParse(key[0], NumberStyles.None, CultureInfo.InvariantCulture, out var resolutionId)
            || !int.TryParse(key[1], NumberStyles.None, CultureInfo.InvariantCulture, out var phase)
            || !int.TryParse(key[2], NumberStyles.None, CultureInfo.InvariantCulture, out var seat)
            || !int.TryParse(key[3], NumberStyles.None, CultureInfo.InvariantCulture, out var life)
            || phase != 0 || entry.Resolution.Id.Value != resolutionId
            || seat < 0 || seat >= state.Players.Count
            || request.Player != state.Players[seat].Id
            || !ShapeOk(request, TapSelfUnlessPayLifeProcess.Prompt(life), TapSelfUnlessPayLifeProcess.Options(state, request.Player, life)))
            return DecisionValidation.Fail(unavailable);
        var validation = DecisionValidator.Validate(request, answer);
        if (!validation.Success) return validation;
        state.RemovePendingDecision(request.Id);
        runtime.Emit(new DecisionMadeEvent(request.Id, request.Player, request.Kind.ToString()));
        if (answer.SelectedOptionIds is [TapSelfUnlessPayLifeProcess.PayId])
            runtime.LoseLife(request.Player, life);
        else if (state.Cards.TryGet(entry.SourceCard) is { Zone.Kind: ZoneKind.Battlefield } source && !source.IsTapped)
            runtime.Tap(source.Id);
        CompleteSimpleChoice(state, entry, runtime, e => e is TapSelfUnlessPayLifeUpkeepEffect);
        return DecisionValidation.Ok;
    }
}
