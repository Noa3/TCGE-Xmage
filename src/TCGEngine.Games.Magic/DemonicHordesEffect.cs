// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using System.Globalization;
using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>
/// "At the beginning of your upkeep, unless you pay {B}{B}{B}, tap Demonic Hordes
/// and sacrifice a land of an opponent's choice." (Demonic Hordes): a sequential
/// dispatcher process — the controller is asked to pay; declining taps the Hordes
/// and an opponent (the first still in the game) chooses which of the controller's
/// lands is sacrificed. Progress rides in the question keys.
/// </summary>
internal sealed class DemonicHordesUpkeepEffect : EffectComponent
{
    public override string Id => "demonic-hordes-upkeep";
    public override string Describe() =>
        "unless you pay {B}{B}{B}, tap Demonic Hordes and sacrifice a land of an opponent's choice";

    public override void Resolve(EffectContext context) =>
        HordesProcess.AskPay(context.State, context.Runtime, context.Resolution.Id, context.Controller);
}

internal static class HordesProcess
{
    internal const string Prefix = "magic.demonic-hordes:";
    internal const string PayId = "pay";
    internal const string DeclineId = "decline";
    internal const string PayPromptText = "Pay {B}{B}{B}?";
    internal const string LandPromptText = "Choose a land to sacrifice.";
    internal static readonly MagicMana.ManaCost Cost = new(0, [MagicColors.Black, MagicColors.Black, MagicColors.Black]);

    internal static string KeyPrefix(AbilityInstanceId resolution) =>
        FormattableString.Invariant($"{Prefix}{resolution.Value}:");

    internal static bool IsChoice(DecisionRequest request) =>
        request.AbilityId?.StartsWith(Prefix, StringComparison.Ordinal) == true;

    internal static DecisionOption[] PayOptions(MatchState state, PlayerId payer)
    {
        var options = new List<DecisionOption>();
        if (MagicMana.CanPay(state, payer, Cost) is null)
            options.Add(new DecisionOption(PayId, "Pay {B}{B}{B}"));
        options.Add(new DecisionOption(DeclineId, "Do not pay"));
        return options.ToArray();
    }

    internal static void AskPay(MatchState state, IEffectRuntime runtime, AbilityInstanceId resolution, PlayerId payer)
    {
        var seat = state.Players.ToList().IndexOf(state.Player(payer));
        runtime.CreateDecision(new DecisionRequest(runtime.NewDecisionId(), payer, DecisionKind.ChooseOne,
            PayPromptText, PayOptions(state, payer), 1, 1,
            FormattableString.Invariant($"{Prefix}{resolution.Value}:0:{seat}")));
    }

    internal static DecisionOption[] LandOptions(MatchState state, PlayerId owner) =>
        state.Battlefields
            .Where(card => card.Controller == owner && MagicRules.HasCurrentType(state, card.Id, MagicCardTypes.Land))
            .OrderBy(card => card.Id.Value)
            .Select(card => new DecisionOption(card.Id.Value.ToString(CultureInfo.InvariantCulture),
                state.Cards.GetDefinition(card.Id).Name, card.Id)).ToArray();

    internal static void AskLand(MatchState state, IEffectRuntime runtime, AbilityInstanceId resolution, PlayerId chooser, PlayerId owner)
    {
        var chooserSeat = state.Players.ToList().IndexOf(state.Player(chooser));
        var ownerSeat = state.Players.ToList().IndexOf(state.Player(owner));
        runtime.CreateDecision(new DecisionRequest(runtime.NewDecisionId(), chooser, DecisionKind.ChooseOne,
            LandPromptText, LandOptions(state, owner), 1, 1,
            FormattableString.Invariant($"{Prefix}{resolution.Value}:1:{chooserSeat}:{ownerSeat}")));
    }
}

public sealed partial class MagicRules
{
    private DecisionValidation ApplyDemonicHordes(MatchState state, DecisionRequest request, DecisionAnswer answer, IEffectRuntime runtime)
    {
        const string unavailable = "That Demonic Hordes choice is no longer available.";
        var entry = state.Stack.LastOrDefault();
        if (entry is null) return DecisionValidation.Fail(unavailable);
        var key = request.AbilityId!.Substring(HordesProcess.Prefix.Length).Split(':');
        if (key.Length < 3
            || !long.TryParse(key[0], NumberStyles.None, CultureInfo.InvariantCulture, out var resolutionId)
            || !int.TryParse(key[1], NumberStyles.None, CultureInfo.InvariantCulture, out var phase)
            || entry.Resolution.Id.Value != resolutionId)
            return DecisionValidation.Fail(unavailable);
        var validation = DecisionValidator.Validate(request, answer);
        if (!validation.Success) return validation;

        void Complete()
        {
            state.PopStack();
            var program = entry.Resolution.Ability.Effects;
            var index = -1;
            for (var i = 0; i < program.Count; i++)
                if (program[i] is DemonicHordesUpkeepEffect) { index = i; break; }
            var remaining = index >= 0 ? program.Skip(index + 1).ToArray() : [];
            if (remaining.Length > 0)
                ExecuteResolutionEffects(remaining, new EffectContext(state, entry.Controller, entry.Resolution, runtime), entry);
            else
                CompleteResolution(state, entry, runtime);
        }

        bool ShapeOk(string prompt, DecisionOption[] options) =>
            request.Kind == DecisionKind.ChooseOne && request.Prompt == prompt
            && request.MinSelections == 1 && request.MaxSelections == 1 && !request.RequiresOrdering
            && request.MoveToZone is null && !request.TapOnArrival
            && request.Options.SequenceEqual(options);

        switch (phase)
        {
            case 0:
            {
                if (key.Length != 3
                    || !int.TryParse(key[2], NumberStyles.None, CultureInfo.InvariantCulture, out var seat)
                    || seat < 0 || seat >= state.Players.Count
                    || request.Player != state.Players[seat].Id
                    || !ShapeOk(HordesProcess.PayPromptText, HordesProcess.PayOptions(state, request.Player)))
                    return DecisionValidation.Fail(unavailable);
                state.RemovePendingDecision(request.Id);
                runtime.Emit(new DecisionMadeEvent(request.Id, request.Player, request.Kind.ToString()));
                if (answer.SelectedOptionIds is [HordesProcess.PayId])
                {
                    using var restricted = MagicMana.ForSpellCost(state.Cards.GetDefinition(entry.SourceCard), HordesProcess.Cost);
                    MagicMana.Pay(state, request.Player, HordesProcess.Cost,
                        MagicMana.FirstPayment(state, request.Player, HordesProcess.Cost), runtime);
                    runtime.Log(FormattableString.Invariant($"{request.Player} pays {{B}}{{B}}{{B}}."));
                    Complete();
                    return DecisionValidation.Ok;
                }
                // Declined: tap the Hordes, then an opponent chooses the land.
                if (state.Cards.TryGet(entry.SourceCard) is { Zone.Kind: ZoneKind.Battlefield } hordes
                    && !hordes.IsTapped)
                    runtime.Tap(hordes.Id);
                var owner = entry.Controller;
                var chooser = state.OpponentsOf(owner).FirstOrDefault(player => !player.HasLost)?.Id ?? PlayerId.None;
                if (chooser.IsValid && HordesProcess.LandOptions(state, owner).Length > 0)
                {
                    HordesProcess.AskLand(state, runtime, entry.Resolution.Id, chooser, owner);
                    return DecisionValidation.Ok;
                }
                Complete();
                return DecisionValidation.Ok;
            }
            case 1:
            {
                if (key.Length != 4
                    || !int.TryParse(key[2], NumberStyles.None, CultureInfo.InvariantCulture, out var chooserSeat)
                    || !int.TryParse(key[3], NumberStyles.None, CultureInfo.InvariantCulture, out var ownerSeat)
                    || chooserSeat < 0 || chooserSeat >= state.Players.Count
                    || ownerSeat < 0 || ownerSeat >= state.Players.Count
                    || request.Player != state.Players[chooserSeat].Id
                    || !ShapeOk(HordesProcess.LandPromptText, HordesProcess.LandOptions(state, state.Players[ownerSeat].Id)))
                    return DecisionValidation.Fail(unavailable);
                state.RemovePendingDecision(request.Id);
                runtime.Emit(new DecisionMadeEvent(request.Id, request.Player, request.Kind.ToString()));
                if (long.TryParse(answer.SelectedOptionIds[0], NumberStyles.None, CultureInfo.InvariantCulture, out var landValue))
                {
                    var land = new CardInstanceId(landValue);
                    if (state.Cards.TryGet(land) is { Zone.Kind: ZoneKind.Battlefield } chosen
                        && chosen.Controller == state.Players[ownerSeat].Id
                        && MagicRules.HasCurrentType(state, land, MagicCardTypes.Land))
                    {
                        Sacrifices.One(runtime, land);
                        runtime.Log(FormattableString.Invariant(
                            $"{state.Cards.GetDefinition(land).Name} is sacrificed."));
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
