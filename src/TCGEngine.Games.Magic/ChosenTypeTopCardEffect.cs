// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>The complete chosen-type upkeep instruction, not a draw or a scry.</summary>
internal sealed class ChosenTypeTopCardEffect : EffectComponent
{
    internal const string Body = "look at the top card of your library. If it is a creature card of the chosen type, you may reveal it and put it into your hand.";
    public override string Id => "chosen-type-top-card";
    public override string Describe() => Body;

    internal static bool Reads(string text) =>
        string.Equals(text, Body, StringComparison.OrdinalIgnoreCase)
        || string.Equals(text, Body.Replace("If it is", "If it's", StringComparison.Ordinal), StringComparison.OrdinalIgnoreCase);

    internal static bool Supports(TriggeredAbility ability) =>
        ability.Trigger == TriggerType.OnTurnStart && ability.Step == nameof(MagicPhase.Upkeep)
        && ability.Effects is [ChosenTypeTopCardEffect] && ability.Conditions.Count == 0
        && ability.Targets.Count == 0 && ability.Costs.Count == 0
        && ability.Text.StartsWith("At the beginning of your upkeep, ", StringComparison.OrdinalIgnoreCase)
        && Reads(ability.Text["At the beginning of your upkeep, ".Length..]);

    public override void Resolve(EffectContext context)
    {
        if (ScryOneRequest.CurrentTopCard(context.State, context.Controller) is not { } top) return;
        context.Runtime.CreateDecision(new DecisionRequest(context.Runtime.NewDecisionId(), context.Controller,
            DecisionKind.ChooseOne, ChosenTypeTopCardRequest.Prompt,
            ChosenTypeTopCardRequest.Options(context.State, context.Resolution, top),
            minSelections: 1, maxSelections: 1, abilityId: ChosenTypeTopCardRequest.KeyFor(context.Resolution)));
    }
}

/// <summary>The authoritative top-card option and live stack entry encode the flat continuation.</summary>
internal static class ChosenTypeTopCardRequest
{
    internal const string Prompt = "Look at the top card of your library.";
    private const string Prefix = "magic.chosen-type-top:";
    internal static string KeyFor(AbilityResolution resolution) => Prefix + resolution.Id.Value;
    internal static bool IsLook(DecisionRequest request) => request.AbilityId?.StartsWith(Prefix, StringComparison.Ordinal) == true;

    internal static bool HasCapturedType(AbilityResolution resolution) => HasCapturedType(resolution.ChosenModes);

    internal static bool HasCapturedType(IReadOnlyList<string>? modes) => modes is [string type]
        && (type.Length == 0 || CreatureTypes.All.Contains(type, StringComparer.Ordinal));

    internal static StackEntry? EntryFor(MatchState state, DecisionRequest request) =>
        IsLook(request) && state.Stack.LastOrDefault() is { Kind: StackItemKind.TriggeredAbility, Countered: false } entry
        && entry.SourceCard == entry.Resolution.Source && entry.Controller == entry.Resolution.Controller
        && entry.Controller == request.Player && request.AbilityId == KeyFor(entry.Resolution)
        && entry.Resolution.Ability is TriggeredAbility ability && ChosenTypeTopCardEffect.Supports(ability)
        && HasCapturedType(entry.Resolution) && entry.Resolution.Targets.Count == 0
        && entry.Resolution.StackTargets.Count == 0 && entry.Resolution.PlayerTargets.Count == 0
        && state.TryGetPlayer(request.Player, out var player) && !player.HasLost ? entry : null;

    internal static DecisionOption[] Options(MatchState state, AbilityResolution resolution, CardInstanceId top)
    {
        var definition = state.Cards.GetDefinition(top);
        var type = resolution.ChosenModes is [string captured] ? captured : string.Empty;
        return definition.HasType(MagicCardTypes.Creature) && type.Length != 0 && CountSubtypePermanents.HasSubtype(definition, type)
            ? [new DecisionOption("leave", "Leave it on top", top), new DecisionOption("take", "Reveal it and put it into your hand", top)]
            : [new DecisionOption("leave", "Leave it on top", top)];
    }

    internal static bool OffersCurrentTop(MatchState state, DecisionRequest request, CardInstanceId card) =>
        EntryFor(state, request) is { } entry && request.Kind == DecisionKind.ChooseOne
        && request.Prompt == Prompt && request.MinSelections == 1 && request.MaxSelections == 1
        && !request.RequiresOrdering && request.MoveToZone is null && !request.TapOnArrival
        && ScryOneRequest.CurrentTopCard(state, request.Player) == card
        && state.Cards.TryGet(card) is { } instance && instance.Owner == request.Player
        && instance.Zone == ZoneId.Of(ZoneKind.Library, request.Player)
        && request.Options.SequenceEqual(Options(state, entry.Resolution, card));

    internal static DecisionValidation Validate(MatchState state, DecisionRequest request, DecisionAnswer answer)
    {
        var shape = DecisionValidator.Validate(request, answer);
        if (!shape.Success) return shape;
        return request.Options.FirstOrDefault()?.Card is { } top && OffersCurrentTop(state, request, top)
            ? DecisionValidation.Ok : DecisionValidation.Fail("That upkeep look or its original top card is no longer available.");
    }

    internal static DecisionValidation Apply(MatchState state, DecisionRequest request, DecisionAnswer answer, IEffectRuntime runtime)
    {
        var valid = Validate(state, request, answer);
        if (!valid.Success) return valid;
        if (answer.SelectedOptionIds[0] == "take")
        {
            var top = request.Options[0].Card!.Value;
            runtime.Log($"{request.Player} reveals {state.Cards.GetDefinition(top).Name} and puts it into their hand.");
            runtime.MoveCard(top, ZoneId.Of(ZoneKind.Hand, request.Player));
        }
        runtime.Emit(new DecisionMadeEvent(request.Id, request.Player, request.Kind.ToString()));
        return DecisionValidation.Ok;
    }
}
