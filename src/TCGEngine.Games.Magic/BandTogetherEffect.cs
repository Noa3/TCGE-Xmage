// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using System.Globalization;
using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>
/// "Up to two target creatures you control each deal damage equal to their
/// power to another target creature." (Band Together): the recipient and
/// the (up to) two attacking creatures you control are chosen on resolution
/// in two questions (a moment later than CR 601.2c puts the choices, with
/// the same legal recipients), because a variable-count target word beside a
/// second target slot is not expressible in the cast-time spec walk. Each
/// chosen creature deals damage equal to its own power; nothing deals back.
/// </summary>
internal sealed class BandTogetherEffect : EffectComponent
{
    public override string Id => "magic:band-together-process";
    public override string Describe() =>
        "up to two target creatures you control each deal damage equal to their power to another target creature";

    public override void Resolve(EffectContext context)
    {
        var options = BandTogetherProcess.RecipientOptions(context.State);
        if (options.Length == 0)
        {
            context.Log("Band Together has no legal target creature.");
            return;
        }
        BandTogetherProcess.Ask(context.State, context.Runtime, context.Resolution.Id, context.Controller,
            BandTogetherProcess.StageRecipient, "0", BandTogetherProcess.RecipientPrompt, options, 1, 1);
    }
}

internal static class BandTogetherProcess
{
    internal const string Prefix = "magic.band-together:";
    internal const string RecipientPrompt = "Choose a creature to deal damage to.";
    internal const string FightersPrompt = "Choose up to two creatures you control to deal damage.";
    internal const int StageRecipient = 0;
    internal const int StageFighters = 1;

    internal static string KeyPrefix(AbilityInstanceId resolution) =>
        FormattableString.Invariant($"{Prefix}{resolution.Value}:");

    internal static bool IsChoice(DecisionRequest request) =>
        request.AbilityId?.StartsWith(Prefix, StringComparison.Ordinal) == true;

    internal static DecisionOption[] RecipientOptions(MatchState state) =>
        state.Battlefields
            .Where(card => MagicRules.HasCurrentType(state, card.Id, MagicCardTypes.Creature))
            .OrderBy(card => card.Id.Value)
            .Select(card => new DecisionOption(card.Id.Value.ToString(CultureInfo.InvariantCulture),
                state.Cards.GetDefinition(card.Id).Name, card.Id)).ToArray();

    internal static DecisionOption[] FighterOptions(MatchState state, PlayerId controller, CardInstanceId recipient) =>
        state.Battlefields
            .Where(card => card.Controller == controller && card.Id != recipient
                && MagicRules.HasCurrentType(state, card.Id, MagicCardTypes.Creature))
            .OrderBy(card => card.Id.Value)
            .Select(card => new DecisionOption(card.Id.Value.ToString(CultureInfo.InvariantCulture),
                state.Cards.GetDefinition(card.Id).Name, card.Id)).ToArray();

    internal static void Ask(MatchState state, IEffectRuntime runtime, AbilityInstanceId resolution,
        PlayerId chooser, int stage, string carried, string prompt, DecisionOption[] options, int min, int max)
    {
        runtime.CreateDecision(new DecisionRequest(runtime.NewDecisionId(), chooser, DecisionKind.ChooseCard,
            prompt, options, min, max,
            FormattableString.Invariant($"{Prefix}{resolution.Value}:{stage}:{carried}")));
    }
}

public sealed partial class MagicRules
{
    private DecisionValidation ApplyBandTogether(MatchState state, DecisionRequest request, DecisionAnswer answer, IEffectRuntime runtime)
    {
        const string unavailable = "That Band Together choice is no longer available.";
        var entry = state.Stack.LastOrDefault();
        if (entry is null) return DecisionValidation.Fail(unavailable);
        var key = request.AbilityId!.Substring(BandTogetherProcess.Prefix.Length).Split(':');
        if (key.Length != 3
            || !long.TryParse(key[0], NumberStyles.None, CultureInfo.InvariantCulture, out var resolutionId)
            || !int.TryParse(key[1], NumberStyles.None, CultureInfo.InvariantCulture, out var stage)
            || !long.TryParse(key[2], NumberStyles.None, CultureInfo.InvariantCulture, out var carried)
            || entry.Resolution.Id.Value != resolutionId
            || request.Player != entry.Controller)
            return DecisionValidation.Fail(unavailable);
        var validation = DecisionValidator.Validate(request, answer);
        if (!validation.Success) return validation;

        void Complete()
        {
            state.PopStack();
            var program = entry.Resolution.Ability.Effects;
            var index = -1;
            for (var i = 0; i < program.Count; i++)
                if (program[i] is BandTogetherEffect) { index = i; break; }
            var remaining = index >= 0 ? program.Skip(index + 1).ToArray() : [];
            if (remaining.Length > 0)
                ExecuteResolutionEffects(remaining, new EffectContext(state, entry.Controller, entry.Resolution, runtime), entry);
            else
                CompleteResolution(state, entry, runtime);
        }

        switch (stage)
        {
            case BandTogetherProcess.StageRecipient:
            {
                var expected = BandTogetherProcess.RecipientOptions(state);
                if (request.Kind != DecisionKind.ChooseCard || request.Prompt != BandTogetherProcess.RecipientPrompt
                    || request.MinSelections != 1 || request.MaxSelections != 1 || request.RequiresOrdering
                    || request.MoveToZone is not null || request.TapOnArrival
                    || !request.Options.SequenceEqual(expected)
                    || answer.SelectedOptionIds.Count != 1)
                    return DecisionValidation.Fail(unavailable);
                state.RemovePendingDecision(request.Id);
                runtime.Emit(new DecisionMadeEvent(request.Id, request.Player, request.Kind.ToString()));
                var recipient = request.Options.Single(option => option.Id == answer.SelectedOptionIds[0]).Card!.Value;
                var fighters = BandTogetherProcess.FighterOptions(state, request.Player, recipient);
                if (fighters.Length == 0)
                {
                    Complete();
                    return DecisionValidation.Ok;
                }
                BandTogetherProcess.Ask(state, runtime, entry.Resolution.Id, request.Player,
                    BandTogetherProcess.StageFighters, recipient.Value.ToString(CultureInfo.InvariantCulture),
                    BandTogetherProcess.FightersPrompt, fighters, 0, Math.Min(2, fighters.Length));
                return DecisionValidation.Ok;
            }
            case BandTogetherProcess.StageFighters:
            {
                var recipient = new CardInstanceId(carried);
                var expected = BandTogetherProcess.FighterOptions(state, request.Player, recipient);
                if (request.Kind != DecisionKind.ChooseCard || request.Prompt != BandTogetherProcess.FightersPrompt
                    || request.MinSelections != 0 || request.MaxSelections != Math.Min(2, expected.Length) || request.RequiresOrdering
                    || request.MoveToZone is not null || request.TapOnArrival
                    || !request.Options.SequenceEqual(expected)
                    || answer.SelectedOptionIds.Count > 2)
                    return DecisionValidation.Fail(unavailable);
                state.RemovePendingDecision(request.Id);
                runtime.Emit(new DecisionMadeEvent(request.Id, request.Player, request.Kind.ToString()));
                if (state.Cards.TryGet(recipient) is { Zone.Kind: ZoneKind.Battlefield })
                {
                    foreach (var option in request.Options.Where(option => answer.SelectedOptionIds.Contains(option.Id)))
                    {
                        var fighter = option.Card!.Value;
                        if (state.Cards.TryGet(fighter) is not { Zone.Kind: ZoneKind.Battlefield } attacker) continue;
                        var power = MagicRules.PowerOf(state, attacker);
                        if (power <= 0) continue;
                        DealSourceDamageToPermanent(state, runtime, fighter, recipient, power, "Band Together");
                    }
                }
                Complete();
                return DecisionValidation.Ok;
            }
            default:
                return DecisionValidation.Fail(unavailable);
        }
    }
}
