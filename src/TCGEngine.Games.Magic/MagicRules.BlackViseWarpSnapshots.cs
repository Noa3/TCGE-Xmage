// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using System.Text.Json;
using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

public sealed partial class MagicRules
{
    private const string BlackViseWarpBindingPrefix = "magic.black-vise.warp-binding:";
    private const string BlackViseWarpPaymentCounter = "magic.black-vise.warp-payment";
    private const string AuraWarpBindingPrefix = "magic.aura.warp-binding:";
    private const string AuraWarpPaymentCounter = "magic.aura.warp-payment";
    private const long DepartedWarpSource = -1;

    private static string WarpBindingKey(string prefix, long stack, long source, PlayerId caster, long question, PlayerId owner,
        CardInstanceId original, string entryKey, string ability) =>
        FormattableString.Invariant($"{prefix}{stack}:{source}:{caster.Value}:{question}:{owner.Value}:{original.Value}:{entryKey}:{ability}");

    private void CaptureWarpSnapshot(MatchState state, IDictionary<string, long> counters)
    {
        if (state.Stack.LastOrDefault() is not { } entry || entry.Resolution.Targets is not [var original]) return;
        var aura = AuraWarpEntry.TryGetPending(state, entry, out var request, out _);
        if (!aura && !BlackViseWarpEntry.TryGetPending(state, entry, out request, out _)) return;

        // The parked resolution survives a departing caster. Record whether its physical source
        // was still present separately from the stored card rows and the editable choice.
        var key = WarpBindingKey(aura ? AuraWarpBindingPrefix : BlackViseWarpBindingPrefix,
            entry.Id.Value, entry.SourceCard.Value, entry.Controller,
            request.Id.Value, request.Player, original, request.AbilityId!, entry.Resolution.Ability.Id);
        var source = state.Cards.TryGet(entry.SourceCard);
        counters[key] = source is null ? DepartedWarpSource : (long)source.Owner.Value + 1;
        CaptureFixedSpellPayment(entry, counters, aura ? AuraWarpPaymentCounter : BlackViseWarpPaymentCounter);
    }

    private bool TryValidateWarpSnapshot(MatchSnapshot.SnapshotState state, out string? error) =>
        TryValidateWarpEntrySnapshot(state, aura: false, out error) && TryValidateWarpEntrySnapshot(state, aura: true, out error);

    private bool TryValidateWarpEntrySnapshot(MatchSnapshot.SnapshotState state, bool aura, out string? error)
    {
        var prefix = aura ? AuraWarpBindingPrefix : BlackViseWarpBindingPrefix;
        var paymentKey = aura ? AuraWarpPaymentCounter : BlackViseWarpPaymentCounter;
        var bindings = state.ModuleCounters.Keys.Where(key => key.StartsWith(prefix, StringComparison.Ordinal)).ToArray();
        var requests = state.PendingDecisions.Where(request => aura ? AuraWarpEntry.IsChoice(request.AbilityId)
            : BlackViseWarpEntry.IsChoice(request.AbilityId)).ToArray();
        var hasPayment = state.ModuleCounters.TryGetValue(paymentKey, out var payment);
        error = null;
        if (bindings.Length == 0 && requests.Length == 0 && !hasPayment) return true;

        error = aura ? "The Magic snapshot contains an invalid Aura Chaos Warp continuation."
            : "The Magic snapshot contains an invalid Black Vise Chaos Warp continuation.";
        try
        {
            if (bindings is not [var binding] || !hasPayment || payment != 0
                || requests is not [var request] || state.PendingDecisions.Count != 1
                || request is not { Kind: nameof(DecisionKind.ChooseOne),
                    MinSelections: 1, MaxSelections: 1, RequiresOrdering: false, MoveToZone: null, TapOnArrival: false }
                || request.Id <= 0 || request.Id >= state.NextDecisionId
                || state.Stack.LastOrDefault() is not { Id: > 0, SourceCard: > 0, Kind: StackItemKind.Spell, Countered: false } entry
                || state.Stack.Count(other => other.Id == entry.Id || other.Ability == entry.Ability || other.SourceCard == entry.SourceCard) != 1
                || ParseCardAbility(entry.AbilityJson) is not { Targets.Count: 1, Effects: [ChaosWarpEffect { Slot: 0 }] } ability
                || !ability.Id.EndsWith(":spell", StringComparison.Ordinal)
                || _pool.Find(ability.Id[..^6]) is not { Name: "Chaos Warp" } definition
                || !ReferenceEquals(_pool.SpellEntryOf(definition.Id), ability)
                || ResolutionSerializer.DeserializeResolution(entry.ResolutionJson, JsonSerializerOptions.Default) is not
                    { Id.Value: > 0, Targets: [var original], PlayerTargets.Count: 0, StackTargets.Count: 0, ChosenModes.Count: 0,
                      EventController: null, TriggerObject: null } run
                || run.Id.Value != entry.Ability || run.Source.Value != entry.SourceCard || run.Controller != entry.Controller
                || run.SuspendedDecisionId != request.Id || !original.IsValid
                || !HasValidFixedSpellPayment(state, entry, definition, paymentKey)
                || !SavedWarpSourceMatches(state, entry, definition, state.ModuleCounters[binding])
                || state.Players.Count(player => player.Id == request.Player.Value && !player.HasLost) != 1) return false;

            var owner = request.Player;
            if (state.Zones.Where(zone => zone.Kind == ZoneKind.Library && zone.Owner == owner && zone.Slot == 0).ToArray() is not [var library]
                || library.Order.FirstOrDefault() is not > 0) return false;
            var revealed = new CardInstanceId(library.Order[0]);
            var entryKey = aura ? AuraWarpEntry.Key(run.Id, revealed) : BlackViseWarpEntry.Key(run.Id, revealed);
            if (request.AbilityId != entryKey || binding != WarpBindingKey(prefix, entry.Id, entry.SourceCard, entry.Controller,
                    request.Id, owner, original, entryKey, ability.Id)
                || SavedWarpLibraryCard(state, library, original) is null
                || SavedWarpLibraryCard(state, library, revealed) is not { IsToken: false, IsFaceDown: false } card
                || _pool.Find(card.DefinitionId) is not { } revealedDefinition) return false;
            if (aura ? !AuraWarpEntry.Supports(revealedDefinition) || card.AttachedTo is not null
                           || request.Prompt != AuraWarpEntry.PromptFor(revealedDefinition.Name)
                           || !SavedAuraWarpOptionsMatch(state, request, revealedDefinition)
                     : !BlackViseRecipe.Matches(revealedDefinition) || request.Prompt != BlackViseRecipe.EntryPrompt
                           || !SavedBlackViseOpponentOptionsMatch(state, request)) return false;
        }
        catch (JsonException) { return false; }
        error = null;
        return true;
    }

    private bool SavedAuraWarpOptionsMatch(MatchSnapshot.SnapshotState state, MatchSnapshot.SnapshotDecision request, CardDefinition aura)
    {
        if (request.OptionsJson is null || EntryTargetProjection(state) is not { } projected
            || JsonSerializer.Deserialize<DecisionOption[]>(request.OptionsJson) is not { Length: > 0 } options
            || state.Zones.Where(zone => zone.Kind == ZoneKind.Battlefield && zone.Owner is null && zone.Slot == 0).ToArray() is not [var battlefield]
            || !options.SequenceEqual(AuraWarpEntry.Options(projected, aura))) return false;
        return options.All(option => option.Card is { } host && battlefield.Order.Count(id => id == host.Value) == 1
            && !state.Zones.Any(zone => !ReferenceEquals(zone, battlefield) && zone.Order.Contains(host.Value)));
    }

    private static bool SavedWarpSourceMatches(MatchSnapshot.SnapshotState state, MatchSnapshot.SnapshotStackEntry entry,
        CardDefinition definition, long owner)
    {
        if (state.Players.Where(player => player.Id == entry.Controller.Value).ToArray() is not [var caster]) return false;
        var sources = state.Cards.Where(card => card.Id == entry.SourceCard).ToArray();
        if (owner == DepartedWarpSource)
            return caster.HasLost && sources.Length == 0 && !state.Zones.Any(zone => zone.Order.Contains(entry.SourceCard));
        return sources is [{ IsFaceDown: false, IsToken: false } source] && source.DefinitionId == definition.Id
            && source.Controller == entry.Controller && owner == (long)source.Owner.Value + 1
            && state.Players.Count(player => player.Id == source.Owner.Value && !player.HasLost) == 1
            && SavedPhysicalSpellPlacementMatches(state, source);
    }

    private static MatchSnapshot.SnapshotCard? SavedWarpLibraryCard(MatchSnapshot.SnapshotState state,
        MatchSnapshot.SnapshotZone library, CardInstanceId id) =>
        state.Cards.Where(card => card.Id == id.Value).ToArray() is [var card] && card.Owner == library.Owner
        && card.Zone == new ZoneId(ZoneKind.Library, library.Owner)
        && library.Order.Count(value => value == id.Value) == 1
        && !state.Zones.Any(zone => !ReferenceEquals(zone, library) && zone.Order.Contains(id.Value)) ? card : null;
}
