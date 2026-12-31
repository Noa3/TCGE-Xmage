// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using System.Text.Json;
using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

public sealed partial class MagicRules
{
    private const string ExploreDecisionCounter = "magic.explore.question";

    private void ExecuteEntryExplore(EffectContext context)
    {
        var source = context.Resolution.Source;
        if (!_counterSources.TryGetValue(CounterSourceStackKey(context.Resolution.Id), out var binding)
            || binding.Source != source.Value)
            throw new InvalidOperationException("The entry Explore has no bound source.");
        var original = binding.LastKnown is null && IncarnationOf(source) == binding.Incarnation
            && context.State.Cards.TryGet(source) is { Zone.Kind: ZoneKind.Battlefield } explorer ? explorer : null;
        var chooser = original?.Controller ?? new PlayerId(binding.LastKnown ?? PlayerId.None.Value);
        ExploreTargetEffect.Explore(context, original, chooser, ExploreChoice.EntryKey(context.Resolution.Id, chooser));
    }

    private DecisionValidation ApplyExplore(MatchState state, DecisionRequest request, DecisionAnswer answer, IEffectRuntime runtime)
    {
        var validation = ExploreChoice.Validate(state, request, answer);
        if (!validation.Success) return validation;
        var entry = ExploreChoice.EntryFor(state, request)!;
        if (answer.SelectedOptionIds[0] == "graveyard")
            runtime.MoveCard(request.Options[0].Card!.Value, ZoneId.Of(ZoneKind.Graveyard, request.Player));
        runtime.Emit(new DecisionMadeEvent(request.Id, request.Player, request.Kind.ToString()));
        state.RemovePendingDecision(request.Id);
        state.PopStack();
        CompleteResolution(state, entry, runtime);
        return DecisionValidation.Ok;
    }

    private bool TryValidateExploreSnapshot(MatchSnapshot.SnapshotState state, out string? error)
    {
        error = "The Magic snapshot contains an invalid Map activation or Explore choice.";
        var marked = state.ModuleCounters.TryGetValue(ExploreDecisionCounter, out var marker);
        if (marked && marker <= 0) return false;
        var questions = state.PendingDecisions.Where(q => marked && q.Id == marker || ExploreChoice.IsChoice(q.AbilityId, q.Prompt)).ToArray();
        var found = false;
        try
        {
            foreach (var saved in state.Stack)
            {
                var ability = ParseCardAbility(saved.AbilityJson);
                if (!ExploreChoice.IsProgram(ability)) continue;
                var entryExplore = EntryExploreRecipe.Source(ability) is not null;
                var plain = ResolutionSerializer.DeserializeResolution(saved.ResolutionJson, JsonSerializerOptions.Default);
                if (plain is not
                    { Id.Value: > 0, Source.Value: > 0, StackTargets.Count: 0, PlayerTargets.Count: 0, ChosenModes.Count: 0 }
                    || plain.Id.Value != saved.Ability || plain.Source.Value != saved.SourceCard || plain.Controller != saved.Controller
                    || plain.Source.Value >= state.NextCardId) return false;
                if (entryExplore)
                {
                    // The counter-source validator binds the exact printing and original incarnation.
                    if (saved.Kind != StackItemKind.TriggeredAbility || plain.Targets is not { Count: 0 }
                        || state.ModuleCounters.ContainsKey(AuraTargetLockKey(plain.Id, 0))
                        || state.PendingPayments.Any(payment => payment.ResolutionId == saved.Ability)) return false;
                }
                else
                {
                    if (_pool.RuntimeTokenDefinitionOf(MapTokenRecipe.Token.DefinitionId) is not { } map
                        || !MapTokenRecipe.Supports(map, ability!) || saved.Kind != StackItemKind.ActivatedAbility
                        || plain.Targets is not [{ Value: > 0 } target] || target.Value >= state.NextCardId
                        || plain.Source == target && plain.SuspendedDecisionId is not null
                        || !state.ModuleCounters.ContainsKey(AuraTargetLockKey(plain.Id, 0))
                        || state.ModuleCounters.ContainsKey(AuraTargetLockKey(plain.Id, 1))) return false;
                    var sources = state.Cards.Where(card => card.Id == saved.SourceCard).ToArray();
                    if (sources is not [] && (sources is not [var source] || !source.IsToken || source.DefinitionId != MapTokenRecipe.Token.DefinitionId
                        || source.Zone != ZoneId.Of(ZoneKind.Graveyard, source.Owner))) return false;
                }
                if (plain.SuspendedDecisionId is not { } suspended) continue;
                if (found || !ReferenceEquals(saved, state.Stack.LastOrDefault()) || saved.Countered || !marked || marker != suspended
                    || questions is not [var q] || state.PendingDecisions.Count != 1 || q.Id != suspended || q.Id >= state.NextDecisionId
                    || q.Kind != DecisionKind.ChooseOne.ToString() || q.MinSelections != 1 || q.MaxSelections != 1
                    || q.RequiresOrdering || q.MoveToZone is not null || q.TapOnArrival
                    || (entryExplore ? q.AbilityId != ExploreChoice.EntryKey(plain.Id, q.Player)
                        : q.Player != saved.Controller || q.AbilityId != ExploreChoice.Key(plain.Id))
                    || !state.Players.Any(player => player.Id == q.Player.Value && !player.HasLost)) return false;
                var library = ZoneId.Of(ZoneKind.Library, q.Player);
                var zones = state.Zones.Where(zone => zone.Kind == library.Kind && zone.Owner == library.Owner && zone.Slot == library.Slot).ToArray();
                if (zones is not [var savedLibrary] || savedLibrary.Order is not { Count: > 0 } order) return false;
                var cards = state.Cards.Where(card => card.Id == order[0]).ToArray();
                if (cards is not [var top] || top.IsToken || top.Owner != q.Player || top.Zone != library
                    || _pool.Find(top.DefinitionId) is not { } definition || definition.HasType(MagicCardTypes.Land)
                    || q.Prompt != ExploreChoice.Prompt(definition.Name) || q.OptionsJson is null
                    || JsonSerializer.Deserialize<DecisionOption[]>(q.OptionsJson) is not { } options
                    || !options.SequenceEqual(ExploreChoice.Options(new CardInstanceId(top.Id)))) return false;
                found = true;
            }
        }
        catch (JsonException) { return false; }
        if (!found && (marked || questions.Length != 0)) return false;
        error = null;
        return true;
    }
}
