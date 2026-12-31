// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using System.Globalization;
using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>
/// "Counter target spell. Its controller may draw up to two cards at the beginning of the next turn's
/// upkeep. You draw a card at the beginning of the next turn's upkeep." (Arcane Denial): both delayed
/// draws are records on the players' Delayed lists, fired by MagicRules.FireDelayedEffects at the next
/// turn's upkeep (whoever's turn it is); the countered spell's controller chooses 0, 1 or 2 then.
/// </summary>
internal sealed class ArcaneDenialDelayedEffect : EffectComponent
{
    internal const string CounteredKind = "magic.arcane-denial-countered";
    internal const string CasterKind = "magic.arcane-denial-caster";

    public override string Id => "arcane-denial-delayed";
    public override string Describe() => "its controller may draw up to two cards at the beginning of the next turn's upkeep; you draw a card then";

    public override void Resolve(EffectContext ctx)
    {
        var state = ctx.State;
        var due = checked(state.TurnNumber + 1);
        var detail = ctx.Resolution.Source.Value.ToString(CultureInfo.InvariantCulture);
        if (ctx.StackTargetOrNull(0) is { } countered
            && state.TryGetPlayer(countered.Controller, out var victim) && !victim.HasLost)
            victim.Delayed.Add(new DelayedEffect(nameof(MagicPhase.Upkeep), due, CounteredKind, 2, detail));
        if (state.TryGetPlayer(ctx.Controller, out var caster) && !caster.HasLost)
            caster.Delayed.Add(new DelayedEffect(nameof(MagicPhase.Upkeep), due, CasterKind, 1, detail));
        ctx.Log("Delayed upkeep draws are scheduled for the next turn.");
    }
}

public sealed partial class MagicRules
{
    private const string ArcaneDenialPrefix = "magic.arcane-denial:";
    internal const string ArcaneDenialPrompt = "Arcane Denial: draw up to two cards?";

    private static bool IsArcaneDenialChoice(DecisionRequest request) =>
        request.AbilityId?.StartsWith(ArcaneDenialPrefix, StringComparison.Ordinal) == true;

    private static string ArcaneDenialKey(PlayerId player, int turn) =>
        FormattableString.Invariant($"{ArcaneDenialPrefix}{player.Value}:{turn}");

    private static DecisionOption[] ArcaneDenialOptions() =>
        [new("draw:0", "Draw no cards"), new("draw:1", "Draw one card"), new("draw:2", "Draw two cards")];

    /// <summary>Fires this turn's Arcane Denial delayed draws at the upkeep step, whoever is active.</summary>
    private void FireArcaneDenialDelayed(MatchState state, IEffectRuntime runtime)
    {
        foreach (var player in state.Players.ToList())
        {
            var due = player.Delayed.Where(effect =>
                (effect.Kind == ArcaneDenialDelayedEffect.CounteredKind || effect.Kind == ArcaneDenialDelayedEffect.CasterKind)
                && effect.Step == nameof(MagicPhase.Upkeep) && effect.OnTurnNumber == state.TurnNumber).ToArray();
            foreach (var effect in due)
            {
                player.Delayed.Remove(effect);
                if (player.HasLost) continue;
                if (effect.Kind == ArcaneDenialDelayedEffect.CasterKind)
                {
                    runtime.DrawCard(player.Id, 1);
                    runtime.Log($"{player.DisplayName} draws a card (Arcane Denial).");
                }
                else
                {
                    runtime.CreateDecision(new DecisionRequest(runtime.NewDecisionId(), player.Id, DecisionKind.ChooseOne,
                        ArcaneDenialPrompt, ArcaneDenialOptions(), 1, 1, ArcaneDenialKey(player.Id, state.TurnNumber)));
                }
            }
        }
    }

    private DecisionValidation ValidateArcaneDenialChoice(MatchState state, DecisionRequest request, DecisionAnswer answer)
    {
        var shape = DecisionValidator.Validate(request, answer);
        if (!shape.Success) return shape;
        var parts = request.AbilityId![ArcaneDenialPrefix.Length..].Split(':');
        var ok = parts.Length == 2
            && int.TryParse(parts[0], NumberStyles.None, CultureInfo.InvariantCulture, out var seat)
            && int.TryParse(parts[1], NumberStyles.None, CultureInfo.InvariantCulture, out var turn)
            && request.AbilityId == ArcaneDenialKey(new PlayerId(seat), turn)
            && request.Player == new PlayerId(seat) && state.TurnNumber == turn
            && state.Phase == nameof(MagicPhase.Upkeep)
            && state.TryGetPlayer(request.Player, out var player) && !player.HasLost
            && request.Kind == DecisionKind.ChooseOne && request.Prompt == ArcaneDenialPrompt
            && request.MinSelections == 1 && request.MaxSelections == 1 && !request.RequiresOrdering
            && request.MoveToZone is null && !request.TapOnArrival
            && request.Options.SequenceEqual(ArcaneDenialOptions());
        return ok ? DecisionValidation.Ok : DecisionValidation.Fail("This Arcane Denial choice is no longer available.");
    }

    private DecisionValidation ApplyArcaneDenialChoice(MatchState state, DecisionRequest request, DecisionAnswer answer, IEffectRuntime runtime)
    {
        var validation = ValidateArcaneDenialChoice(state, request, answer);
        if (!validation.Success) return validation;
        state.RemovePendingDecision(request.Id);
        var count = answer.SelectedOptionIds is ["draw:2"] ? 2 : answer.SelectedOptionIds is ["draw:1"] ? 1 : 0;
        if (count > 0) runtime.DrawCard(request.Player, count);
        runtime.Emit(new DecisionMadeEvent(request.Id, request.Player, request.Kind.ToString()));
        return DecisionValidation.Ok;
    }
}
