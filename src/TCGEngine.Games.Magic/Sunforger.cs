// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using System.Globalization;
using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>"Unattach Sunforger" as an activation cost: the Equipment must be attached to a
/// creature, and paying detaches it (CR 602.2b).</summary>
internal sealed record UnattachSourceCost : ICost
{
    public string ResourceType => string.Empty;
    public int Amount => 0;
    public string Describe() => "unattach this Equipment";

    internal bool CanPay(CardInstance source) => source.IsAttached;

    internal void Pay(CardInstance source) => source.AttachedTo = null;
}

/// <summary>
/// "{R}{W}, Unattach Sunforger: Search your library for a red or white instant card with
/// converted mana cost 4 or less and cast that card without paying its mana cost. Then shuffle
/// your library." A sequential dispatcher process (the Veteran Explorer / DungeonLair shape):
/// pick the instant, choose its targets (Cascade.CastOptions), cast it free during the
/// resolution (tagged SunforgerEffect.IsOffered so SpellCostFor charges {0}), then shuffle.
/// </summary>
internal sealed class SunforgerEffect : EffectComponent
{
    internal const string OfferPrefix = "magic.sunforger-offer:";

    internal static bool IsOffered(CardInstance card) =>
        card.Tags.Any(tag => tag.StartsWith(OfferPrefix, StringComparison.Ordinal));

    public override string Id => "magic:sunforger-process";
    public override string Describe() =>
        "search your library for a red or white instant card with mana value 4 or less and cast it without paying its mana cost, then shuffle";

    public override void Resolve(EffectContext context)
    {
        context.Runtime.CreateDecision(new DecisionRequest(context.Runtime.NewDecisionId(), context.Controller,
            DecisionKind.ChooseOne, SunforgerProcess.PickPrompt, SunforgerProcess.PickOptions(context.State, context.Controller), 1, 1,
            SunforgerProcess.PickKey(context.Resolution.Id)));
    }
}

internal static class SunforgerProcess
{
    internal const string Prefix = "magic.sunforger:";
    internal const string PickPrompt =
        "Search your library for a red or white instant card with mana value 4 or less and cast it without paying its mana cost.";

    internal static string KeyPrefix(AbilityInstanceId resolution) =>
        FormattableString.Invariant($"{Prefix}{resolution.Value}:");

    internal static string PickKey(AbilityInstanceId resolution) => KeyPrefix(resolution) + "pick";

    internal static string TargetsKey(AbilityInstanceId resolution, CardInstanceId card) =>
        FormattableString.Invariant($"{KeyPrefix(resolution)}targets:{card.Value}");

    internal static bool IsChoice(DecisionRequest request) =>
        request.AbilityId?.StartsWith(Prefix, StringComparison.Ordinal) == true;

    internal static bool IsRedOrWhite(CardDefinition definition) =>
        definition.ManaColors.Any(color => color is "R" or "W" or "Red" or "White"
            || string.Equals(color, "red", StringComparison.OrdinalIgnoreCase)
            || string.Equals(color, "white", StringComparison.OrdinalIgnoreCase));

    internal static DecisionOption[] MatchingOptions(MatchState state, PlayerId player) =>
    [
        .. state.Zone(ZoneId.Of(ZoneKind.Library, player)).Order
            .Where(id =>
            {
                var definition = state.Cards.GetDefinition(id);
                return definition.HasType(MagicCardTypes.Instant) && IsRedOrWhite(definition)
                    && definition.ManaValue + definition.ManaColors.Count <= 4;
            })
            .Select(id => new DecisionOption($"card:{id.Value}", state.Cards.GetDefinition(id).Name, id)),
    ];

    internal static DecisionOption[] PickOptions(MatchState state, PlayerId player) =>
        [.. MatchingOptions(state, player), new DecisionOption(DecisionOptions.Decline, "Cast nothing")];
}

public sealed partial class MagicRules
{
    private DecisionValidation ApplySunforger(MatchState state, DecisionRequest request, DecisionAnswer answer, IEffectRuntime runtime)
    {
        const string unavailable = "That Sunforger choice is no longer available.";
        var key = request.AbilityId!.Substring(SunforgerProcess.Prefix.Length).Split(':');
        if (key.Length < 2
            || !long.TryParse(key[0], NumberStyles.None, CultureInfo.InvariantCulture, out var resolutionId))
            return DecisionValidation.Fail(unavailable);
        var entry = state.Stack.LastOrDefault(candidate => candidate.Resolution.Id.Value == resolutionId);
        if (entry is null) return DecisionValidation.Fail(unavailable);
        state.RemovePendingDecision(request.Id);
        runtime.Emit(new DecisionMadeEvent(request.Id, request.Player, request.Kind.ToString()));
        return key[1] switch
        {
            "pick" => ApplySunforgerPick(state, request, answer, runtime, entry),
            "targets" => ApplySunforgerTargets(state, request, answer, runtime, entry, key),
            _ => DecisionValidation.Fail(unavailable),
        };
    }

    private DecisionValidation ApplySunforgerPick(MatchState state, DecisionRequest request, DecisionAnswer answer,
        IEffectRuntime runtime, StackEntry entry)
    {
        const string unavailable = "That Sunforger choice is no longer available.";
        var validation = DecisionValidator.Validate(request, answer);
        if (!validation.Success) return validation;
        var expected = SunforgerProcess.PickOptions(state, request.Player);
        if (request.Kind != DecisionKind.ChooseOne || request.Prompt != SunforgerProcess.PickPrompt
            || request.MinSelections != 1 || request.MaxSelections != 1 || request.RequiresOrdering
            || request.MoveToZone is not null || request.TapOnArrival
            || !request.Options.SequenceEqual(expected))
            return DecisionValidation.Fail(unavailable);

        var selected = answer.SelectedOptionIds[0];
        if (selected == DecisionOptions.Decline)
        {
            runtime.Shuffle(ZoneId.Of(ZoneKind.Library, request.Player));
            FinishSunforger(state, entry, runtime);
            return DecisionValidation.Ok;
        }
        if (request.Options.Single(option => option.Id == selected).Card is not { } cardId
            || state.Cards.TryGet(cardId) is not { } card)
            return DecisionValidation.Fail(unavailable);

        card.Tags.Add(SunforgerEffect.OfferPrefix + entry.Resolution.Id.Value.ToString(CultureInfo.InvariantCulture));
        var targetOptions = Cascade.CastOptions(state, request.Player, cardId);
        if (targetOptions.Count == 0)
        {
            card.Tags.RemoveWhere(tag => tag.StartsWith(SunforgerEffect.OfferPrefix, StringComparison.Ordinal));
            runtime.Log("No legal cast for the searched card; nothing is cast.");
            runtime.Shuffle(ZoneId.Of(ZoneKind.Library, request.Player));
            FinishSunforger(state, entry, runtime);
            return DecisionValidation.Ok;
        }
        runtime.CreateDecision(new DecisionRequest(runtime.NewDecisionId(), request.Player, DecisionKind.ChooseOne,
            $"Cast {state.Cards.GetDefinition(cardId).Name} without paying its mana cost: choose its targets.",
            targetOptions, 1, 1, SunforgerProcess.TargetsKey(entry.Resolution.Id, cardId)));
        return DecisionValidation.Ok;
    }

    private DecisionValidation ApplySunforgerTargets(MatchState state, DecisionRequest request, DecisionAnswer answer,
        IEffectRuntime runtime, StackEntry entry, string[] key)
    {
        const string unavailable = "That Sunforger choice is no longer available.";
        if (key.Length != 3
            || !long.TryParse(key[2], NumberStyles.None, CultureInfo.InvariantCulture, out var cardValue))
            return DecisionValidation.Fail(unavailable);
        var cardId = new CardInstanceId(cardValue);
        var validation = DecisionValidator.Validate(request, answer);
        if (!validation.Success) return validation;
        if (request.Kind != DecisionKind.ChooseOne || request.RequiresOrdering
            || request.MoveToZone is not null || request.TapOnArrival
            || Cascade.TargetsOf(answer.SelectedOptionIds) is not { } targets
            || state.Cards.TryGet(cardId) is not { } card
            || !SunforgerEffect.IsOffered(card))
            return DecisionValidation.Fail(unavailable);
        var expected = Cascade.CastOptions(state, request.Player, cardId);
        if (expected.Count == 0 || !request.Options.SequenceEqual(expected))
            return DecisionValidation.Fail(unavailable);

        var definition = state.Cards.GetDefinition(cardId);
        var play = new PlayCardAction
        {
            Player = request.Player, Card = cardId, Targets = targets.Targets, PlayerTargets = targets.Players,
            ChosenModes = RequiresX(definition) ? [Cascade.FreeCastChoice, XValue.Choice(0)] : [Cascade.FreeCastChoice],
        };
        if (!ValidateTargets(state, _pool.GetTargetSpecs(definition), play.Targets, [], request.Player, play.PlayerTargets).Accepted)
            return DecisionValidation.Fail(unavailable);
        CastCard(state, play, runtime);
        card.Tags.RemoveWhere(tag => tag.StartsWith(SunforgerEffect.OfferPrefix, StringComparison.Ordinal));
        runtime.Shuffle(ZoneId.Of(ZoneKind.Library, request.Player));
        FinishSunforger(state, entry, runtime);
        return DecisionValidation.Ok;
    }

    private void FinishSunforger(MatchState state, StackEntry entry, IEffectRuntime runtime)
    {
        state.RemoveFromStack(entry.Id);
        var program = entry.Resolution.Ability.Effects;
        var index = -1;
        for (var i = 0; i < program.Count; i++)
            if (program[i] is SunforgerEffect) { index = i; break; }
        var remaining = index >= 0 ? program.Skip(index + 1).ToArray() : [];
        if (remaining.Length > 0)
            ExecuteResolutionEffects(remaining, new EffectContext(state, entry.Controller, entry.Resolution, runtime), entry);
        else
            CompleteResolution(state, entry, runtime);
    }
}
