// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using System.Globalization;
using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>
/// "Then that player or that creature's controller may pay {R}{R}. If the player does,
/// they may copy this spell and may choose new targets for the copy. This process may
/// repeat as often as its controller wishes." (Chain Lightning): after the damage, the
/// damaged player (or the damaged creature's controller) is asked to pay; paying lets
/// them copy the spell onto a new target, and the copy's own continuation repeats the
/// process. A sequential dispatcher process with progress in the question keys.
/// </summary>
internal sealed class ChainLightningContinueEffect : EffectComponent
{
    public override string Id => "magic:chain-lightning-continue";
    public override string Describe() => "that player may pay {R}{R}; if they do, they may copy this spell and may choose new targets for the copy; repeat";

    public override void Resolve(EffectContext context)
    {
        if (ChainLightning.DamagedPlayer(context.State, context.Resolution) is not { } payer) return;
        ChainLightning.AskPay(context.State, context.Runtime, context.Resolution.Id, payer);
    }
}

internal static class ChainLightning
{
    internal const string Prefix = "magic.chain-lightning:";
    internal const string PayId = "pay";
    internal const string DeclineId = "decline";
    internal static readonly MagicMana.ManaCost CopyCost = new(0, [MagicColors.Red, MagicColors.Red]);

    internal static string KeyPrefix(AbilityInstanceId resolution) =>
        FormattableString.Invariant($"{Prefix}{resolution.Value}:");

    internal static bool IsChoice(DecisionRequest request) =>
        request.AbilityId?.StartsWith(Prefix, StringComparison.Ordinal) == true;

    internal static PlayerId? DamagedPlayer(MatchState state, AbilityResolution resolution)
    {
        if (resolution.PlayerTargets.FirstOrDefault() is { } player && player.IsValid
            && state.TryGetPlayer(player, out var seat) && !seat.HasLost)
            return player;
        if (resolution.Targets.FirstOrDefault() is { } cardId && state.Cards.TryGet(cardId) is { } card)
            return card.Controller.IsValid ? card.Controller : card.Owner;
        return null;
    }

    internal static string PayPrompt(PlayerId player) =>
        FormattableString.Invariant($"Pay {{R}}{{R}} to copy Chain Lightning?");

    internal static DecisionOption[] PayOptions(MatchState state, PlayerId player)
    {
        var options = new List<DecisionOption>();
        if (MagicMana.CanPay(state, player, CopyCost) is null)
            options.Add(new DecisionOption(PayId, "Pay {R}{R}"));
        options.Add(new DecisionOption(DeclineId, "Do not pay"));
        return options.ToArray();
    }

    internal static void AskPay(MatchState state, IEffectRuntime runtime, AbilityInstanceId resolution, PlayerId payer)
    {
        var seat = state.Players.ToList().IndexOf(state.Player(payer));
        runtime.CreateDecision(new DecisionRequest(runtime.NewDecisionId(), payer, DecisionKind.ChooseOne,
            PayPrompt(payer), PayOptions(state, payer), 1, 1,
            FormattableString.Invariant($"{Prefix}{resolution.Value}:0:{seat}")));
    }

    internal static DecisionOption[] TargetOptions(MatchState state, PlayerId payer)
    {
        var options = state.Battlefields.OrderBy(card => card.Id.Value)
            .Select(card => new DecisionOption(card.Id.Value.ToString(CultureInfo.InvariantCulture),
                state.Cards.GetDefinition(card.Id).Name, card.Id)).ToList();
        foreach (var player in state.Players.Where(p => !p.HasLost))
            options.Add(new DecisionOption("player:" + player.Id.Value.ToString(CultureInfo.InvariantCulture),
                player.DisplayName));
        options.Add(new DecisionOption(DeclineId, "Do not copy"));
        return options.ToArray();
    }

    internal static void AskCopyTarget(MatchState state, IEffectRuntime runtime, AbilityInstanceId resolution, PlayerId payer)
    {
        var seat = state.Players.ToList().IndexOf(state.Player(payer));
        runtime.CreateDecision(new DecisionRequest(runtime.NewDecisionId(), payer, DecisionKind.ChooseOne,
            "Choose a new target for the copy.", TargetOptions(state, payer), 1, 1,
            FormattableString.Invariant($"{Prefix}{resolution.Value}:1:{seat}")));
    }
}

public sealed partial class MagicRules
{
    private DecisionValidation ApplyChainLightning(MatchState state, DecisionRequest request, DecisionAnswer answer, IEffectRuntime runtime)
    {
        const string unavailable = "That Chain Lightning choice is no longer available.";
        var entry = state.Stack.LastOrDefault();
        if (entry is null) return DecisionValidation.Fail(unavailable);
        var key = request.AbilityId!.Substring(ChainLightning.Prefix.Length).Split(':');
        if (key.Length != 3
            || !long.TryParse(key[0], NumberStyles.None, CultureInfo.InvariantCulture, out var resolutionId)
            || !int.TryParse(key[1], NumberStyles.None, CultureInfo.InvariantCulture, out var phase)
            || !int.TryParse(key[2], NumberStyles.None, CultureInfo.InvariantCulture, out var seat)
            || entry.Resolution.Id.Value != resolutionId
            || seat < 0 || seat >= state.Players.Count
            || request.Player != state.Players[seat].Id)
            return DecisionValidation.Fail(unavailable);
        var validation = DecisionValidator.Validate(request, answer);
        if (!validation.Success) return validation;

        void Complete()
        {
            state.PopStack();
            var program = entry.Resolution.Ability.Effects;
            var index = -1;
            for (var i = 0; i < program.Count; i++)
                if (program[i] is ChainLightningContinueEffect) { index = i; break; }
            var remaining = index >= 0 ? program.Skip(index + 1).ToArray() : [];
            if (remaining.Length > 0)
                ExecuteResolutionEffects(remaining, new EffectContext(state, entry.Controller, entry.Resolution, runtime), entry);
            else
                CompleteResolution(state, entry, runtime);
        }

        switch (phase)
        {
            case 0:
            {
                if (request.Kind != DecisionKind.ChooseOne || request.Prompt != ChainLightning.PayPrompt(request.Player)
                    || request.MinSelections != 1 || request.MaxSelections != 1 || request.RequiresOrdering
                    || request.MoveToZone is not null || request.TapOnArrival
                    || !request.Options.SequenceEqual(ChainLightning.PayOptions(state, request.Player)))
                    return DecisionValidation.Fail(unavailable);
                state.RemovePendingDecision(request.Id);
                runtime.Emit(new DecisionMadeEvent(request.Id, request.Player, request.Kind.ToString()));
                if (answer.SelectedOptionIds is not [ChainLightning.PayId]) { Complete(); return DecisionValidation.Ok; }
                // A copy has no card of its own (CR 707.10); the card it copies says what the mana may be spent on.
                using var restricted = MagicMana.ForSpellCost(state.Cards.GetDefinition(SpellCardOf(entry)), ChainLightning.CopyCost);
                MagicMana.Pay(state, request.Player, ChainLightning.CopyCost,
                    MagicMana.FirstPayment(state, request.Player, ChainLightning.CopyCost), runtime);
                runtime.Log(FormattableString.Invariant($"{request.Player} pays {{R}}{{R}} to copy Chain Lightning."));
                ChainLightning.AskCopyTarget(state, runtime, entry.Resolution.Id, request.Player);
                return DecisionValidation.Ok;
            }
            case 1:
            {
                if (request.Kind != DecisionKind.ChooseOne || request.Prompt != "Choose a new target for the copy."
                    || request.MinSelections != 1 || request.MaxSelections != 1 || request.RequiresOrdering
                    || request.MoveToZone is not null || request.TapOnArrival
                    || !request.Options.SequenceEqual(ChainLightning.TargetOptions(state, request.Player)))
                    return DecisionValidation.Fail(unavailable);
                state.RemovePendingDecision(request.Id);
                runtime.Emit(new DecisionMadeEvent(request.Id, request.Player, request.Kind.ToString()));
                var selected = answer.SelectedOptionIds[0];
                if (selected == ChainLightning.DeclineId) { Complete(); return DecisionValidation.Ok; }
                CardInstanceId? newCard = null;
                PlayerId? newPlayer = null;
                if (selected.StartsWith("player:", StringComparison.Ordinal)
                    && int.TryParse(selected["player:".Length..], NumberStyles.None, CultureInfo.InvariantCulture, out var seatValue))
                    newPlayer = new PlayerId(seatValue);
                else if (long.TryParse(selected, NumberStyles.None, CultureInfo.InvariantCulture, out var cardValue))
                    newCard = new CardInstanceId(cardValue);
                else { Complete(); return DecisionValidation.Ok; }
                // Push the copy with the chosen target; the copy's own continuation repeats the process.
                var original = entry.Resolution;
                var resolution = new AbilityResolution(new AbilityInstanceId(_nextAbilityId++), original.Ability,
                    SpellCardOf(entry), request.Player,
                    newCard is { } chosenCard ? [chosenCard] : [], original.ChosenModes, original.StackTargets,
                    newPlayer is { } chosenPlayer ? [chosenPlayer] : []);
                var copy = new StackEntry(new StackItemId(_nextStackId++), CardInstanceId.None, resolution.Id,
                    entry.Description.StartsWith("Copy of ", StringComparison.Ordinal) ? entry.Description : "Copy of " + entry.Description,
                    request.Player, resolution);
                // Finish this entry first (its pop belongs to it), then put the copy on top.
                Complete();
                state.PushStack(copy);
                runtime.Emit(new StackItemPushedEvent(copy.Id, copy.Description));
                CollectCopyTriggers(state, copy, runtime);
                return DecisionValidation.Ok;
            }
            default:
                return DecisionValidation.Fail(unavailable);
        }
    }
}
