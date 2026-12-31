// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using System.Globalization;
using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>
/// "You and target player exchange control of the creature you each control with the highest
/// converted mana cost. Then exchange control of artifacts the same way. If two or more
/// permanents a player controls are tied for highest cost, their controller chooses one of
/// them." (Juxtapose): a sequential dispatcher process — for creatures, then artifacts, each
/// player (caster, then the target player) picks among their tied highest-cost permanents
/// (a unique highest costs no question; the official simultaneous secret choices are a
/// sequential deviation), and the pair swaps control before the next category is chosen.
/// </summary>
internal sealed class JuxtaposeEffect : EffectComponent
{
    public override string Id => "magic:juxtapose-process";
    public override string Describe() =>
        "exchange control of the highest-cost creature each, then of the highest-cost artifact each";

    public override void Resolve(EffectContext context)
    {
        if (context.PlayerTargetOrNull(0) is not { } target || target.HasLost)
        {
            context.Log("Juxtapose has no legal target player; nothing is exchanged.");
            return;
        }
        if (!Juxtapose.AskNext(context.State, context.Runtime, context.Resolution.Id,
                context.Controller, target.Id, 0, -1, -1))
            context.Log("Nothing was exchanged.");
    }
}

internal static class Juxtapose
{
    internal const string Prefix = "magic.juxtapose:";

    internal static string KeyPrefix(AbilityInstanceId resolution) =>
        FormattableString.Invariant($"{Prefix}{resolution.Value}:");

    internal static bool IsChoice(DecisionRequest request) =>
        request.AbilityId?.StartsWith(Prefix, StringComparison.Ordinal) == true;

    private static string Category(int phase) => phase < 2 ? "creature" : "artifact";

    internal static string PromptFor(int phase) =>
        FormattableString.Invariant($"Choose your {Category(phase)} with the highest mana value to exchange:");

    private static CardInstanceId[] Candidates(MatchState state, PlayerId player, int phase)
    {
        var candidates = state.Battlefields
            .Where(card => card.Controller == player && !card.IsFaceDown
                && (phase < 2
                    ? MagicRules.HasCurrentType(state, card.Id, MagicCardTypes.Creature)
                    : MagicRules.HasCurrentType(state, card.Id, MagicCardTypes.Artifact)))
            .ToArray();
        if (candidates.Length == 0) return [];
        var highest = candidates.Max(card => MagicPermanentManaValue.Of(state, card));
        return candidates.Where(card => MagicPermanentManaValue.Of(state, card) == highest)
            .OrderBy(card => card.Id.Value).Select(card => card.Id).ToArray();
    }

    internal static DecisionOption[] OptionsFor(MatchState state, PlayerId player, int phase) =>
        Candidates(state, player, phase)
            .Select(id => new DecisionOption(id.Value.ToString(CultureInfo.InvariantCulture),
                state.Cards.GetDefinition(id).Name, id)).ToArray();

    private static PlayerId PlayerOf(PlayerId caster, PlayerId targetPlayer, int phase) =>
        phase % 2 == 0 ? caster : targetPlayer;

    /// <summary>Advances the exchange: asks the next tied choice, or reports completion.
    /// Creature picks swap when the creature phase completes (picks -1 = that player had none).</summary>
    internal static bool AskNext(MatchState state, IEffectRuntime runtime, AbilityInstanceId resolution,
        PlayerId caster, PlayerId targetPlayer, int phase, long casterPick, long targetPick)
    {
        for (var next = phase; next < 4; next++)
        {
            var player = PlayerOf(caster, targetPlayer, next);
            var options = OptionsFor(state, player, next);
            if (options.Length == 0)
            {
                if (next % 2 == 0) casterPick = -1; else targetPick = -1;
                if (next == 1) Swap(state, runtime, caster, targetPlayer, casterPick, targetPick, creature: true);
                if (next == 3) Swap(state, runtime, caster, targetPlayer, casterPick, targetPick, creature: false);
                continue;
            }
            if (options.Length == 1)
            {
                var only = options[0].Card!.Value.Value;
                if (next % 2 == 0) casterPick = only; else targetPick = only;
                if (next == 1) Swap(state, runtime, caster, targetPlayer, casterPick, targetPick, creature: true);
                if (next == 3) Swap(state, runtime, caster, targetPlayer, casterPick, targetPick, creature: false);
                continue;
            }
            runtime.CreateDecision(new DecisionRequest(runtime.NewDecisionId(), player, DecisionKind.ChooseOne,
                PromptFor(next), options, 1, 1,
                FormattableString.Invariant($"{Prefix}{resolution.Value}:{next}:{casterPick}:{targetPick}")));
            return true;
        }
        return false;
    }

    internal static void Swap(MatchState state, IEffectRuntime runtime, PlayerId caster, PlayerId targetPlayer,
        long casterPick, long targetPick, bool creature)
    {
        if (casterPick < 0 || targetPick < 0) return;
        var mine = state.Cards.TryGet(new CardInstanceId(casterPick));
        var theirs = state.Cards.TryGet(new CardInstanceId(targetPick));
        if (mine is not { Zone.Kind: ZoneKind.Battlefield } || theirs is not { Zone.Kind: ZoneKind.Battlefield }) return;
        mine.Controller = targetPlayer;
        mine.HasSummoningSickness = true;
        theirs.Controller = caster;
        theirs.HasSummoningSickness = true;
        runtime.Log(FormattableString.Invariant(
            $"{caster} and {targetPlayer} exchange control of {state.Cards.GetDefinition(mine.Id).Name} and {state.Cards.GetDefinition(theirs.Id).Name} ({(creature ? "creatures" : "artifacts")})."));
    }
}

public sealed partial class MagicRules
{
    private DecisionValidation ApplyJuxtapose(MatchState state, DecisionRequest request, DecisionAnswer answer, IEffectRuntime runtime)
    {
        const string unavailable = "That Juxtapose choice is no longer available.";
        var entry = state.Stack.LastOrDefault();
        if (entry is null) return DecisionValidation.Fail(unavailable);
        var key = request.AbilityId!.Substring(Juxtapose.Prefix.Length).Split(':');
        if (key.Length != 4
            || !long.TryParse(key[0], NumberStyles.None, CultureInfo.InvariantCulture, out var resolutionId)
            || !int.TryParse(key[1], NumberStyles.None, CultureInfo.InvariantCulture, out var phase)
            || !long.TryParse(key[2], NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out var casterPick)
            || !long.TryParse(key[3], NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out var targetPick)
            || entry.Resolution.Id.Value != resolutionId || phase is < 0 or > 3)
            return DecisionValidation.Fail(unavailable);
        if (entry.Resolution.PlayerTargets is not [var targetPlayer]
            || !state.TryGetPlayer(targetPlayer, out var targetState) || targetState.HasLost)
            return DecisionValidation.Fail(unavailable);
        var caster = entry.Controller;
        var expectedPlayer = phase % 2 == 0 ? caster : targetPlayer;
        if (request.Player != expectedPlayer) return DecisionValidation.Fail(unavailable);
        var validation = DecisionValidator.Validate(request, answer);
        if (!validation.Success) return validation;

        var expected = Juxtapose.OptionsFor(state, request.Player, phase);
        if (request.Kind != DecisionKind.ChooseOne
            || request.Prompt != Juxtapose.PromptFor(phase)
            || request.MinSelections != 1 || request.MaxSelections != 1 || request.RequiresOrdering
            || request.MoveToZone is not null || request.TapOnArrival
            || !request.Options.SequenceEqual(expected))
            return DecisionValidation.Fail(unavailable);

        state.RemovePendingDecision(request.Id);
        runtime.Emit(new DecisionMadeEvent(request.Id, request.Player, request.Kind.ToString()));
        var picked = request.Options.Single(option => option.Id == answer.SelectedOptionIds[0]).Card!.Value.Value;
        if (phase % 2 == 0) casterPick = picked; else targetPick = picked;
        if (phase == 1) Juxtapose.Swap(state, runtime, caster, targetPlayer, casterPick, targetPick, creature: true);
        if (phase == 3) Juxtapose.Swap(state, runtime, caster, targetPlayer, casterPick, targetPick, creature: false);

        if (Juxtapose.AskNext(state, runtime, entry.Resolution.Id, caster, targetPlayer, phase + 1, casterPick, targetPick))
            return DecisionValidation.Ok;

        state.PopStack();
        var program = entry.Resolution.Ability.Effects;
        var index = -1;
        for (var i = 0; i < program.Count; i++)
            if (program[i] is JuxtaposeEffect) { index = i; break; }
        var remaining = index >= 0 ? program.Skip(index + 1).ToArray() : [];
        if (remaining.Length > 0)
            ExecuteResolutionEffects(remaining, new EffectContext(state, entry.Controller, entry.Resolution, runtime), entry);
        else
            CompleteResolution(state, entry, runtime);
        return DecisionValidation.Ok;
    }
}
