// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using System.Globalization;
using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

public sealed partial class MagicRules
{
    private const string TawnosGrant = "magic.tawnos-endures.exile-grant";
    private const string PerpetualPowerAndToughness = "magic.perpetual.power-and-toughness";
    private const string TawnosChoicePrefix = "magic.tawnos-endures.choice:";
    private const string TawnosOptionalPrompt = "Put the exiled card onto the battlefield?";
    private const string TawnosUpkeepReason = "the beginning of the exiled card owner's upkeep";

    private void ResolveTawnosExile(EffectContext context)
    {
        if (context.TargetOrNull(0) is not { Zone.Kind: ZoneKind.Battlefield } target) return;
        var exile = ZoneId.Of(ZoneKind.Exile, target.Owner);
        context.Runtime.MoveCard(target.Id, exile);
        if (target.Zone == exile && !target.IsToken && !target.IsFaceDown)
            target.TurnBound.Add(new(TawnosGrant, IncarnationOf(target.Id).ToString(CultureInfo.InvariantCulture), null));
    }

    private static bool HasTawnosGrant(CardInstance card, long version) => version > 0
        && card is { IsToken: false, IsFaceDown: false } && card.Zone == ZoneId.Of(ZoneKind.Exile, card.Owner)
        && card.TurnBound.Any(grant => grant.Kind == TawnosGrant && grant.ExpiresOnTurn is null
            && grant.Keyword == version.ToString(CultureInfo.InvariantCulture));

    private void CollectTawnosUpkeep(MatchState state, IEffectRuntime runtime, string phase)
    {
        // CR 805.4a: with shared team turns it is the upkeep of every active player.
        foreach (var owner in state.ActivePlayers)
            CollectTawnosUpkeep(state, runtime, phase, owner);
    }

    private void CollectTawnosUpkeep(MatchState state, IEffectRuntime runtime, string phase, PlayerId owner)
    {
        if (phase != nameof(MagicPhase.Upkeep) || state.Player(owner).HasLost
            || !state.TryGetZone(ZoneId.Of(ZoneKind.Exile, owner), out var exile)) return;
        foreach (var id in exile.Order)
        {
            var version = IncarnationOf(id);
            if (state.Cards.TryGet(id) is not { } card || !HasTawnosGrant(card, version)) continue;
            // CR 113.8: an exiled card has no controller; its owner controls the granted trigger.
            var upkeep = TawnosEnduresRecipe.Upkeep();
            _waitingTriggers.Add(new TriggerEngine.Pending
            {
                Id = FormattableString.Invariant($"{upkeep.Trigger}:{id}:{_triggers.NextSequence++}"),
                Ability = upkeep, Source = id, Controller = owner, TriggerObject = new(id, version), Reason = TawnosUpkeepReason,
            });
            runtime.Log($"{owner} has a waiting trigger: {upkeep.Name}");
        }
    }

    private CardInstance? TawnosExileObject(MatchState state, StackEntry entry) =>
        entry is { Kind: StackItemKind.TriggeredAbility, Countered: false } && TawnosEnduresRecipe.IsUpkeep(entry.Resolution.Ability)
        && entry.Resolution.TriggerObject is { } bound && bound.Card == entry.SourceCard && IncarnationOf(bound.Card) == bound.Version
        && state.Cards.TryGet(bound.Card) is { } card && card.Owner == entry.Controller && !state.Player(card.Owner).HasLost
        && HasTawnosGrant(card, bound.Version) && state.TryGetZone(card.Zone, out var exile) && exile.Order.Contains(card.Id) ? card : null;

    private static decimal PerpetualStatBonus(CardInstance card) => card.StatModifiers
        .Where(modifier => modifier.Stat == PerpetualPowerAndToughness).Sum(modifier => (decimal)modifier.Delta);

    private void ResolveTawnosUpkeep(EffectContext context, StackEntry entry)
    {
        var state = context.State;
        if (TawnosExileObject(state, entry) is not { } card)
        {
            CompleteResolution(state, entry, context.Runtime);
            return;
        }
        // The bonus is a layer-7c modifier on the individual physical card, not a counter on this zone object.
        var previous = (int)PerpetualStatBonus(card);
        card.StatModifiers.RemoveAll(modifier => modifier.Stat == PerpetualPowerAndToughness);
        card.StatModifiers.Add(new(PerpetualPowerAndToughness, previous == int.MaxValue ? previous : previous + 1, TawnosEnduresRecipe.TriggerId));
        context.Runtime.Log($"{state.Cards.GetDefinition(card.Id).Name} perpetually gets +1/+1.");
        AskTawnosChoice(state, entry, card, context.Runtime, entryChoice: false, TawnosOptionalPrompt, TawnosReturnOptions(card.Id));
    }

    private static DecisionOption[] TawnosReturnOptions(CardInstanceId card) =>
        [new("return", "Put it onto the battlefield.", card), new("leave", "Leave it in exile.")];

    private static string TawnosChoiceKey(AbilityInstanceId ability, CardInstanceId card, bool entryChoice) =>
        FormattableString.Invariant($"{TawnosChoicePrefix}{ability.Value}:{card.Value}:{(entryChoice ? "entry" : "return")}");

    private static bool IsTawnosChoice(string? key) => key?.StartsWith(TawnosChoicePrefix, StringComparison.Ordinal) == true;

    private static void AskTawnosChoice(MatchState state, StackEntry entry, CardInstance card, IEffectRuntime runtime,
        bool entryChoice, string prompt, DecisionOption[] options)
    {
        var id = runtime.NewDecisionId();
        entry.Resolution.SuspendForDecision(id);
        state.PushStack(entry);
        runtime.CreateDecision(new DecisionRequest(id, card.Owner, DecisionKind.ChooseOne, prompt, options,
            abilityId: TawnosChoiceKey(entry.Resolution.Id, card.Id, entryChoice)));
    }

    private DecisionValidation ValidateTawnosChoice(MatchState state, DecisionRequest request, DecisionAnswer answer)
    {
        var shape = DecisionValidator.Validate(request, answer);
        if (!shape.Success) return shape;
        if (state.Stack.LastOrDefault() is not { } entry || entry.Resolution.SuspendedDecision != request.Id
            || TawnosExileObject(state, entry) is not { } card || card.Owner != request.Player
            || request.Kind != DecisionKind.ChooseOne || request.MinSelections != 1 || request.MaxSelections != 1
            || request.RequiresOrdering || request.MoveToZone is not null || request.TapOnArrival)
            return DecisionValidation.Fail("That Tawnos Endures choice is no longer available.");
        if (request.AbilityId == TawnosChoiceKey(entry.Resolution.Id, card.Id, entryChoice: false)
            && request.Prompt == TawnosOptionalPrompt && request.Options.SequenceEqual(TawnosReturnOptions(card.Id))) return DecisionValidation.Ok;
        return request.AbilityId == TawnosChoiceKey(entry.Resolution.Id, card.Id, entryChoice: true)
            && ExileReturnEntryChoice(state, card) is { } choice && request.Prompt == choice.Prompt && request.Options.SequenceEqual(choice.Options)
            ? DecisionValidation.Ok : DecisionValidation.Fail("That Tawnos Endures choice is no longer available.");
    }

    private DecisionValidation ApplyTawnosChoice(MatchState state, DecisionRequest request, DecisionAnswer answer, IEffectRuntime runtime)
    {
        var validation = ValidateTawnosChoice(state, request, answer);
        if (!validation.Success) return validation;
        state.RemovePendingDecision(request.Id);
        var entry = state.PopStack()!;
        var card = TawnosExileObject(state, entry)!;
        var selected = answer.SelectedOptionIds[0];
        runtime.Emit(new DecisionMadeEvent(request.Id, request.Player, request.Kind.ToString()));
        if (request.AbilityId == TawnosChoiceKey(entry.Resolution.Id, card.Id, entryChoice: true))
        {
            ApplyExileEntrySelection(state, card, selected);
            ReturnCardFromExile(state, card, runtime, addsCounter: false);
        }
        else if (selected == "return")
        {
            if (ExileReturnEntryChoice(state, card) is { Options.Length: > 0 } choice)
            {
                AskTawnosChoice(state, entry, card, runtime, entryChoice: true, choice.Prompt, choice.Options);
                return DecisionValidation.Ok;
            }
            ReturnCardFromExile(state, card, runtime, addsCounter: false);
        }
        CompleteResolution(state, entry, runtime);
        return DecisionValidation.Ok;
    }

    private void ReconcileTawnosChoice(MatchState state)
    {
        if (state.Stack.LastOrDefault() is not { } entry || entry.Resolution.SuspendedDecision is not { } id
            || state.FindPendingDecision(id) is not { } request || !IsTawnosChoice(request.AbilityId)) return;
        if (TawnosExileObject(state, entry) is not { } card)
        {
            state.RemovePendingDecision(id);
            state.PopStack();
        }
        else if (request.AbilityId == TawnosChoiceKey(entry.Resolution.Id, card.Id, entryChoice: true)
            && ExileReturnEntryChoice(state, card) is { Options.Length: > 0 } choice && !request.Options.SequenceEqual(choice.Options))
            state.ReplacePendingDecisions(state.PendingDecisions.Select(other => other.Id == id
                ? new DecisionRequest(id, card.Owner, DecisionKind.ChooseOne, choice.Prompt, choice.Options, abilityId: request.AbilityId)
                : other).ToArray());
    }
}
