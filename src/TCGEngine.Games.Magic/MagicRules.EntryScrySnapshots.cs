// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using System.Text.Json;
using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

public sealed partial class MagicRules
{
    private const string EntryScryDecisionCounter = "magic.entry-scry.question";
    private bool TryValidateEntryScrySnapshot(MatchSnapshot.SnapshotState state, out string? error)
    {
        error = null;
        var hasMarker = state.ModuleCounters.TryGetValue(EntryScryDecisionCounter, out var bound);
        if (bound < 0 || state.PendingDecisions.Any(question => question is null || question.Prompt is null))
            return InvalidEntryScrySnapshot(out error);
        var questions = state.PendingDecisions.Where(question => bound > 0 && question.Id == bound
            || question.AbilityId?.StartsWith("magic.entry-scry:", StringComparison.Ordinal) == true
            || Enumerable.Range(1, 3).Any(count =>
                question.Prompt.StartsWith(EntryScryRequest.PromptPrefix(count, forActivation: true), StringComparison.Ordinal)
                || question.Prompt.StartsWith(EntryScryRequest.PromptPrefix(count, forActivation: false), StringComparison.Ordinal))).ToArray();
        try
        {
            var top = state.Stack.LastOrDefault();
            foreach (var saved in state.Stack)
            {
                if (ParseCardAbility(saved.AbilityJson) is not { } registered || EntryScryRequest.Instruction(registered) is null) continue;
                var savedResolution = ResolutionSerializer.DeserializeResolution(saved.ResolutionJson, JsonSerializerOptions.Default);
                if (!EntryScryRequest.MatchesStackKind(saved.Kind, registered) || savedResolution is null
                    || savedResolution.Id.Value <= 0 || savedResolution.Id.Value != saved.Ability
                    || saved.SourceCard <= 0 || savedResolution.Source.Value != saved.SourceCard || savedResolution.Controller != saved.Controller
                    || savedResolution.SuspendedDecisionId is not null && !ReferenceEquals(saved, top)
                    || savedResolution.Targets is not { Count: 0 } || savedResolution.StackTargets is not { Count: 0 }
                    || savedResolution.PlayerTargets is not { Count: 0 }
                    || (saved.Kind == StackItemKind.ActivatedAbility || SpellCastGrowthRecipe.TerminalHeroicScry(registered) is not null
                        || OmenEnchantmentRecipe.DrawEntrySource(registered) is not null)
                        && savedResolution.ChosenModes is not { Count: 0 }
                    || !EntryScrySnapshotSourceMatches(state, saved.SourceCard, registered))
                    return InvalidEntryScrySnapshot(out error);
            }
            if (!TryReadEntryTriggerCounters(state.ModuleCounters, out _, out var waiting, out _))
                return InvalidEntryScrySnapshot(out error);
            foreach (var pending in waiting.Where(pending => EntryScryRequest.Instruction(pending.Ability) is not null))
                if (!EntryScrySnapshotSourceMatches(state, pending.Source.Value, pending.Ability,
                        allowMissing: SpellCastGrowthRecipe.TerminalHeroicScry(pending.Ability) is not null))
                    return InvalidEntryScrySnapshot(out error);
            var ability = top is null ? null : ParseCardAbility(top.AbilityJson);
            var effect = ability is not null ? EntryScryRequest.Instruction(ability) : null;
            var plain = effect is not null ? ResolutionSerializer.DeserializeResolution(top!.ResolutionJson, JsonSerializerOptions.Default) : null;
            var omenDraw = OmenEnchantmentRecipe.DrawEntrySource(ability) is not null;
            if (questions.Length == 0)
                return bound == 0 && (plain?.SuspendedDecisionId is null
                    // The draw validator checks the other stage of this same stack entry.
                    || omenDraw && state.ModuleCounters.GetValueOrDefault(CreatureEntryDrawRemainingCounter) == 1
                    && state.PendingDecisions.Any(question => question.Id == plain.SuspendedDecisionId
                        && question.AbilityId?.StartsWith(FormattableString.Invariant($"{CommanderDrawReplacementPrefix}{plain.Id.Value}:"), StringComparison.Ordinal) == true))
                    || InvalidEntryScrySnapshot(out error);
            if (questions.Length != 1 || state.PendingDecisions.Count != 1 || effect is null
                || top is not { Countered: false } || plain is null || !EntryScryRequest.MatchesStackKind(top.Kind, ability!))
                return InvalidEntryScrySnapshot(out error);
            var question = questions[0];
            var readsSingleActualCard = EntryScryRequest.ReadsSingleActualCard(ability!, effect);
            if (question.Id <= 0 || (hasMarker || readsSingleActualCard || omenDraw || OmenEnchantmentRecipe.ActivationSource(ability) is not null)
                && bound != question.Id || question.OptionsJson is null
                || question.Kind != DecisionKind.ChooseOne.ToString() || question.MinSelections != 1 || question.MaxSelections != 1
                || question.RequiresOrdering || question.MoveToZone is not null || question.TapOnArrival
                || top.Controller != question.Player || plain.Controller != question.Player
                || plain.Id.Value <= 0 || plain.Id.Value != top.Ability || plain.Source.Value != top.SourceCard
                || plain.SuspendedDecisionId != question.Id || question.AbilityId != $"magic.entry-scry:{plain.Id.Value}"
                || plain.Targets is not { Count: 0 } || plain.StackTargets is not { Count: 0 } || plain.PlayerTargets is not { Count: 0 }
                || !state.Players.Any(player => player.Id == question.Player.Value && !player.HasLost))
                return InvalidEntryScrySnapshot(out error);
            if (!EntryScrySnapshotSourceMatches(state, top.SourceCard, ability!)) return InvalidEntryScrySnapshot(out error);
            var zones = state.Zones.Where(zone => zone.Kind == ZoneKind.Library && zone.Owner == question.Player && zone.Slot == 0).ToArray();
            if (zones.Length != 1) return InvalidEntryScrySnapshot(out error);
            var order = zones[0].Order.AsEnumerable();
            if (readsSingleActualCard)
            {
                var tokens = state.Cards.Where(card => card.IsToken).Select(card => card.Id).ToHashSet();
                order = order.Where(id => !tokens.Contains(id));
            }
            var cards = order.Take(effect.Count).Select(id => new CardInstanceId(id)).ToArray();
            var library = ZoneId.Of(ZoneKind.Library, question.Player);
            if (cards.Length == 0 || cards.Distinct().Count() != cards.Length
                || cards.Any(id => state.Cards.Count(card => card.Id == id.Value && !card.IsToken && card.Owner == question.Player && card.Zone == library) != 1))
                return InvalidEntryScrySnapshot(out error);
            var projected = EntryTargetProjection(state);
            var options = JsonSerializer.Deserialize<DecisionOption[]>(question.OptionsJson);
            if (projected is null || options is null || question.Prompt != EntryScryRequest.Prompt(projected, cards, effect.Count, effect.ForActivation)
                || !options.SequenceEqual(EntryScryRequest.Options(cards))) return InvalidEntryScrySnapshot(out error);
        }
        catch (JsonException) { return InvalidEntryScrySnapshot(out error); }
        return true;
    }
    private bool EntryScrySnapshotSourceMatches(MatchSnapshot.SnapshotState state, long source, ICardAbility ability, bool allowMissing = true)
    {
        var cards = state.Cards.Where(card => card.Id == source).ToArray();
        if (cards.Length == 1)
            return _pool.Find(cards[0].DefinitionId) is { } definition && EntryScryRequest.SupportsSource(definition, ability);
        // The physical source can be gone while a living controller's registered ability remains.
        return allowMissing && cards.Length == 0 && EntryScryRequest.SourceDefinitionId(ability) is { } definitionId
            && _pool.Find(definitionId) is { } sourceDefinition && EntryScryRequest.SupportsSource(sourceDefinition, ability);
    }
    private static bool InvalidEntryScrySnapshot(out string? error)
    {
        error = "The Magic snapshot contains an invalid entry-scry decision binding.";
        return false;
    }
}
