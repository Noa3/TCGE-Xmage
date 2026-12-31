// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using System.Globalization;
using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>
/// "Any player may have ~ deal 3 damage to them. If no one does, target player draws
/// three cards." (Browbeat): a sequential dispatcher process — each player in turn
/// order starting with the active player is asked whether Browbeat deals 3 damage to
/// them; the first acceptance stops the process, and only if everyone declines does
/// the target player draw three.
/// </summary>
internal sealed class BrowbeatEffect(int damage) : EffectComponent
{
    internal int DamageAmount { get; } = damage;

    public override string Id => "magic:browbeat-process";
    public override string Describe() =>
        $"any player may have Browbeat deal {DamageAmount} damage to them; if no one does, target player draws three cards";

    public override void Resolve(EffectContext context)
    {
        Browbeat.Ask(context.State, context.Runtime, context.Resolution.Id, DamageAmount, 0);
    }
}

internal static class Browbeat
{
    internal const string Prefix = "magic.browbeat:";
    internal const string YesId = "yes";
    internal const string NoId = "no";

    internal static string KeyPrefix(AbilityInstanceId resolution) =>
        FormattableString.Invariant($"{Prefix}{resolution.Value}:");

    internal static bool IsChoice(DecisionRequest request) =>
        request.AbilityId?.StartsWith(Prefix, StringComparison.Ordinal) == true;

    internal static PlayerId PlayerAt(MatchState state, int step)
    {
        var order = state.TurnOrder;
        var active = order.ToList().IndexOf(state.ActivePlayer);
        return order[(active + step) % order.Count];
    }

    internal static string PromptFor(PlayerId player, int damage) =>
        FormattableString.Invariant($"Have Browbeat deal {damage} damage to {player}?");

    internal static DecisionOption[] OfferOptions() =>
        [new DecisionOption(YesId, "Take the damage"), new DecisionOption(NoId, "Decline")];

    internal static void Ask(MatchState state, IEffectRuntime runtime, AbilityInstanceId resolution, int damage, int step)
    {
        var player = PlayerAt(state, step);
        runtime.CreateDecision(new DecisionRequest(runtime.NewDecisionId(), player, DecisionKind.ChooseOne,
            PromptFor(player, damage), OfferOptions(), 1, 1,
            FormattableString.Invariant($"{Prefix}{resolution.Value}:{step}")));
    }
}

public sealed partial class MagicRules
{
    private DecisionValidation ApplyBrowbeat(MatchState state, DecisionRequest request, DecisionAnswer answer, IEffectRuntime runtime)
    {
        const string unavailable = "That Browbeat choice is no longer available.";
        var entry = state.Stack.LastOrDefault();
        if (entry is null) return DecisionValidation.Fail(unavailable);
        var key = request.AbilityId!.Substring(Browbeat.Prefix.Length).Split(':');
        if (key.Length != 2
            || !long.TryParse(key[0], NumberStyles.None, CultureInfo.InvariantCulture, out var resolutionId)
            || !int.TryParse(key[1], NumberStyles.None, CultureInfo.InvariantCulture, out var step)
            || entry.Resolution.Id.Value != resolutionId
            || step < 0 || step >= state.TurnOrder.Count
            || request.Player != Browbeat.PlayerAt(state, step))
            return DecisionValidation.Fail(unavailable);
        var validation = DecisionValidator.Validate(request, answer);
        if (!validation.Success) return validation;
        var damage = entry.Resolution.Ability.Effects.OfType<BrowbeatEffect>().FirstOrDefault()?.DamageAmount ?? 0;
        if (request.Kind != DecisionKind.ChooseOne || request.Prompt != Browbeat.PromptFor(request.Player, damage)
            || request.MinSelections != 1 || request.MaxSelections != 1 || request.RequiresOrdering
            || request.MoveToZone is not null || request.TapOnArrival
            || !request.Options.SequenceEqual(Browbeat.OfferOptions()))
            return DecisionValidation.Fail(unavailable);
        state.RemovePendingDecision(request.Id);
        runtime.Emit(new DecisionMadeEvent(request.Id, request.Player, request.Kind.ToString()));

        void Complete()
        {
            state.PopStack();
            var program = entry.Resolution.Ability.Effects;
            var index = -1;
            for (var i = 0; i < program.Count; i++)
                if (program[i] is BrowbeatEffect) { index = i; break; }
            var remaining = index >= 0 ? program.Skip(index + 1).ToArray() : [];
            if (remaining.Length > 0)
                ExecuteResolutionEffects(remaining, new EffectContext(state, entry.Controller, entry.Resolution, runtime), entry);
            else
                CompleteResolution(state, entry, runtime);
        }

        if (answer.SelectedOptionIds is [Browbeat.YesId])
        {
            runtime.DealDamageToPlayer(new PlayerDamage(entry.SourceCard, entry.Controller, request.Player, damage));
            runtime.Log(FormattableString.Invariant($"Browbeat deals {damage} damage to {request.Player}."));
            Complete();
            return DecisionValidation.Ok;
        }
        if (step + 1 < state.TurnOrder.Count)
        {
            Browbeat.Ask(state, runtime, entry.Resolution.Id, damage, step + 1);
            return DecisionValidation.Ok;
        }
        var drawer = entry.Resolution.PlayerTargets.FirstOrDefault();
        if (drawer.IsValid && state.TryGetPlayer(drawer, out var drawerState) && !drawerState.HasLost)
        {
            runtime.DrawCard(drawer, 3);
            runtime.Log(FormattableString.Invariant($"{drawer} draws three cards."));
        }
        Complete();
        return DecisionValidation.Ok;
    }
}
