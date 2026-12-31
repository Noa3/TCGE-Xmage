// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

public sealed partial class MagicRules
{
    private const string JourneyDelay = "magic.otherworldly-journey.next-end-step";
    private const string JourneyEntryPrefix = "magic.otherworldly-journey.entry:";
    private const string JourneyReturnReason = "the beginning of the next end step";

    private sealed record JourneyBinding(string Printing, CardInstanceId Source, PlayerId SourceOwner, PlayerId Controller,
        ObjectIncarnation Target, AbilityInstanceId Cast)
    {
        internal string Encode() => FormattableString.Invariant($"{JourneyDelay}:{Printing}:{Source.Value}:{SourceOwner.Value}:{Controller.Value}:{Target.Card.Value}:{Target.Version}:{Cast.Value}");
    }

    private static bool IsJourneyDelay(DelayedEffect effect) => effect.Kind == JourneyDelay
        || effect.Detail?.StartsWith(JourneyDelay + ":", StringComparison.Ordinal) == true;

    private static JourneyBinding? ReadJourneyDelay(DelayedEffect effect)
    {
        if (effect is not { Kind: JourneyDelay, Step: nameof(MagicPhase.End), Amount: 0, OnTurnNumber: > 0 }
            || effect.Detail?.Split(':') is not [JourneyDelay, var printing, var source, var owner, var controller, var target, var version, var cast]
            || !ReadNatural(source, out var sourceId) || sourceId == 0 || !ReadNatural(owner, out var ownerId) || ownerId > int.MaxValue
            || !ReadNatural(controller, out var controllerId) || controllerId > int.MaxValue
            || !ReadNatural(target, out var targetId) || targetId == 0 || targetId == sourceId && printing != VoyagerStaffRecipe.Printing
            || !ReadNatural(version, out var incarnation) || incarnation == 0 || !ReadNatural(cast, out var castId) || castId == 0)
            return null;
        var binding = new JourneyBinding(printing, new(sourceId), new((int)ownerId), new((int)controllerId), new(new(targetId), incarnation), new(castId));
        return binding.Encode() == effect.Detail ? binding : null;
    }

    private void ResolveJourneyExile(EffectContext context)
    {
        var state = context.State;
        if (context.TargetOrNull(0) is not { Zone: { Kind: ZoneKind.Battlefield } } target) return;
        var source = context.Resolution.Source;
        string printing;
        PlayerId owner;
        if (state.Cards.TryGet(source) is { } physical)
            (printing, owner) = (physical.DefinitionId, physical.Owner);
        else if (VoyagerStaffRecipe.IsProgram(context.Resolution.Ability)
            && DepartedEntryOwner(state, source, VoyagerStaffRecipe.Printing, context.Controller) is { } departed)
            (printing, owner) = (VoyagerStaffRecipe.Printing, departed);
        else return;
        var exile = ZoneId.Of(ZoneKind.Exile, target.Owner);
        context.Runtime.MoveCard(target.Id, exile);
        if (target.Zone != exile) return;
        var binding = new JourneyBinding(printing, source, owner, context.Controller,
            new(target.Id, IncarnationOf(target.Id)), context.Resolution.Id);
        var due = HasEnteredEndStep(state.Phase) ? checked(state.TurnNumber + 1) : state.TurnNumber;
        state.Player(context.Controller).Delayed.Add(new(nameof(MagicPhase.End), due, JourneyDelay, 0, binding.Encode()));
    }

    private void CollectJourneyTriggers(MatchState state, IEffectRuntime runtime, string phase)
    {
        if (phase != nameof(MagicPhase.End)) return;
        foreach (var player in state.Players.Where(player => !player.HasLost))
        foreach (var effect in player.Delayed.Where(effect => IsJourneyDelay(effect) && effect.OnTurnNumber == state.TurnNumber).ToArray())
        {
            if (ReadJourneyDelay(effect) is not { } binding || binding.Controller != player.Id)
                throw new InvalidOperationException("An end-step return lost its delayed binding.");
            player.Delayed.Remove(effect);
            var ability = OtherworldlyJourneyRecipe.Trigger(binding.Printing);
            _waitingTriggers.Add(new TriggerEngine.Pending
            {
                Id = FormattableString.Invariant($"{ability.Trigger}:{binding.Source}:{_triggers.NextSequence++}"),
                Ability = ability, Source = binding.Source, Controller = player.Id, TriggerObject = binding.Target, Reason = JourneyReturnReason,
            });
            if (state.Cards.TryGet(binding.Source) is null)
                _departedEntryManaSources[FixedEntryManaSourceKey(binding.Source.Value, binding.Printing, player.Id)] = (long)binding.SourceOwner.Value + 1;
            runtime.Log($"{player.Id} has a waiting trigger: {ability.Name}");
        }
    }

    private void TrackExileReturnDeparture(MatchState state, CardInstanceId card, ZoneId from)
    {
        if (from.Kind != ZoneKind.Exile) return;
        var witness = new ObjectIncarnation(card, IncarnationOf(card));
        // Re-exile in the same pile is also a different object (CR 400.8). Track only an exile
        // object that a live exile grant, registered delay, or pending return still knows about.
        var tawnosGrant = state.Cards.TryGet(card)?.TurnBound.RemoveAll(grant => grant.Kind == TawnosGrant) > 0;
        if (tawnosGrant || state.Players.Any(player => player.Delayed.Any(effect => ReadJourneyDelay(effect)?.Target == witness))
            || _waitingTriggers.Any(pending => pending.TriggerObject == witness && OtherworldlyJourneyRecipe.TriggerSource(pending.Ability) is not null)
            || state.Stack.Any(entry => entry.Resolution.TriggerObject == witness && OtherworldlyJourneyRecipe.TriggerSource(entry.Resolution.Ability) is not null))
            _auraIncarnations[card] = checked(++_auraIncarnationSequence);
    }

    private CardInstance? JourneyReturnCard(MatchState state, StackEntry entry)
    {
        if (entry is not { Kind: StackItemKind.TriggeredAbility, Countered: false }
            || OtherworldlyJourneyRecipe.TriggerSource(entry.Resolution.Ability) is null
            || entry.Resolution.TriggerObject is not { } bound || IncarnationOf(bound.Card) != bound.Version
            || state.Cards.TryGet(bound.Card) is not { IsToken: false, IsFaceDown: false } card
            || card.Zone != ZoneId.Of(ZoneKind.Exile, card.Owner) || state.Player(card.Owner).HasLost
            || !state.TryGetZone(card.Zone, out var exile) || !exile.Order.Contains(card.Id)) return null;
        return card;
    }

    private static bool IsJourneyEntry(string? key) => key?.StartsWith(JourneyEntryPrefix, StringComparison.Ordinal) == true;
    private static string JourneyEntryKey(AbilityInstanceId ability, CardInstanceId card) =>
        FormattableString.Invariant($"{JourneyEntryPrefix}{ability.Value}:{card.Value}");

    private (string Prompt, DecisionOption[] Options)? ExileReturnEntryChoice(MatchState state, CardInstance card)
    {
        var definition = state.Cards.GetDefinition(card.Id);
        if (BlackViseRecipe.Matches(definition)) return (BlackViseRecipe.EntryPrompt, BlackViseOpponents(state, card.Owner));
        if (ChosenTypeEntry.HasProgram(definition)) return (ChosenTypeEntry.Prompt, ChosenTypeEntry.Options(card.Id));
        return null;
    }

    private void ResolveJourneyReturn(EffectContext context, StackEntry entry)
    {
        var state = context.State;
        if (JourneyReturnCard(state, entry) is not { } card) { CompleteResolution(state, entry, context.Runtime); return; }
        if (ExileReturnEntryChoice(state, card) is { Options.Length: > 0 } choice)
        {
            var question = context.Runtime.NewDecisionId();
            entry.Resolution.SuspendForDecision(question);
            state.PushStack(entry);
            context.Runtime.CreateDecision(new DecisionRequest(question, card.Owner, DecisionKind.ChooseOne,
                choice.Prompt, choice.Options, abilityId: JourneyEntryKey(entry.Resolution.Id, card.Id)));
            return;
        }
        ReturnCardFromExile(state, card, context.Runtime, JourneyAddsCounter(entry));
        CompleteResolution(state, entry, context.Runtime);
    }

    private static bool JourneyAddsCounter(StackEntry entry) =>
        ((OtherworldlyJourneyRecipe.ReturnInstruction)entry.Resolution.Ability.Effects[0]).AddsCounter;

    private void ReturnCardFromExile(MatchState state, CardInstance card, IEffectRuntime runtime, bool addsCounter)
    {
        card.Controller = card.Owner;
        // CR 122.6: existing intrinsic entry counters are in addition to Journey's counter.
        var counters = BattlefieldEntryCounters(state, card.Id, card.Zone);
        runtime.MoveCardToBattlefieldWithCounters(card.Id, addsCounter
            ? [.. counters, (MagicCounters.PlusOnePlusOne, 1)] : counters);
    }

    private DecisionValidation ValidateJourneyEntry(MatchState state, DecisionRequest request, DecisionAnswer answer)
    {
        var validation = DecisionValidator.Validate(request, answer);
        if (!validation.Success) return validation;
        return state.Stack.LastOrDefault() is { } entry && entry.Resolution.SuspendedDecision == request.Id
            && JourneyReturnCard(state, entry) is { } card && card.Owner == request.Player
            && request.AbilityId == JourneyEntryKey(entry.Resolution.Id, card.Id)
            && ExileReturnEntryChoice(state, card) is { } choice && request.Kind == DecisionKind.ChooseOne && request.Prompt == choice.Prompt
            && request.MinSelections == 1 && request.MaxSelections == 1 && !request.RequiresOrdering
            && request.MoveToZone is null && !request.TapOnArrival && request.Options.SequenceEqual(choice.Options)
            ? DecisionValidation.Ok : DecisionValidation.Fail("That end-step return entry choice is no longer available.");
    }

    private DecisionValidation ApplyJourneyEntry(MatchState state, DecisionRequest request, DecisionAnswer answer, IEffectRuntime runtime)
    {
        var validation = ValidateJourneyEntry(state, request, answer);
        if (!validation.Success) return validation;
        state.RemovePendingDecision(request.Id);
        var entry = state.PopStack()!;
        var card = JourneyReturnCard(state, entry)!;
        ApplyExileEntrySelection(state, card, answer.SelectedOptionIds[0]);
        runtime.Emit(new DecisionMadeEvent(request.Id, request.Player, request.Kind.ToString()));
        ReturnCardFromExile(state, card, runtime, JourneyAddsCounter(entry));
        CompleteResolution(state, entry, runtime);
        return DecisionValidation.Ok;
    }

    private static void ApplyExileEntrySelection(MatchState state, CardInstance card, string selection)
    {
        if (BlackViseRecipe.Matches(state.Cards.GetDefinition(card.Id))) BlackViseRecipe.ChooseOpponent(card, selection);
        else CreatureTypeChoice.Choose(state, card.Id, selection);
    }

    private long? ReconcileJourneyEntry(MatchState state)
    {
        if (state.Stack.LastOrDefault() is not { } entry || entry.Resolution.SuspendedDecision is not { } id
            || state.FindPendingDecision(id) is not { } request || !IsJourneyEntry(request.AbilityId)) return null;
        if (JourneyReturnCard(state, entry) is not { } card || ExileReturnEntryChoice(state, card) is not { Options.Length: > 0 } choice)
        {
            // The owner left, or there is no remaining opponent. Do not answer for them.
            state.RemovePendingDecision(id);
            state.PopStack();
            return null;
        }
        if (!request.Options.SequenceEqual(choice.Options))
            state.ReplacePendingDecisions(state.PendingDecisions.Select(other => other.Id == id
                ? new DecisionRequest(id, card.Owner, DecisionKind.ChooseOne, choice.Prompt, choice.Options, abilityId: request.AbilityId)
                : other).ToArray());
        // CR 608.2m: when the controller leaves, a surviving owner can finish the started resolution.
        return entry.Resolution.Id.Value;
    }
}
