// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using System.Globalization;
using System.Text.Json;
using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

public sealed partial class MagicRules
{
    private const string CommanderAbilityDrawSourcePrefix = "magic.commander.ability-draw-source:";
    private const string CommanderAbilityDrawSourceCount = "magic.commander.ability-draw-source.count";
    private sealed record CommanderAbilityDrawSource(long Resolution, long Source, int Owner);
    private readonly Dictionary<long, CommanderAbilityDrawSource> _commanderAbilityDrawSources = new();

    private static bool IsCommanderActivatedDrawLifeProgram(ICardAbility? ability) =>
        ability is ActivatedAbility { IsManaAbility: false, Targets.Count: 0 }
        && ability.Effects is [DrawCardsEffect { Value: StaticValue { Value: 2 }, Who: null },
            ChangeLifeEffect { Value: StaticValue { Value: -2 }, Who: null }]
        && ability.Costs.OfType<SacrificeCost>().ToArray() is [SacrificeCost { Count: 1 }]
        && ability.Costs.All(cost => cost is MagicManaCost or TapCost or SacrificeCost);

    private static bool IsCommanderActivatedFixedDrawProgram(ICardAbility? ability) =>
        PublicLandAndGraveyardActivationRecipe.IsExcavation(ability)
        || ability is ActivatedAbility { IsManaAbility: false, Targets.Count: 0 }
        && ability.Effects is [DrawCardsEffect { Value: StaticValue { Value: 1 or 2 or 3 }, Who: null }]
        && ability.Costs.All(cost => cost is MagicManaCost or TapCost or SacrificeCost { Count: 1 }
            or ResourceCost { ResourceType: "mana", Amount: >= 0 })
        && ability.Costs.OfType<SacrificeCost>().Count() <= 1;

    private static bool IsCommanderActivatedDrawDiscardProgram(ICardAbility? ability) =>
        TapDrawDiscardRecipe.IsProgram(ability) || PaidLootLandRecipe.IsLootActivation(ability)
        || ManaTapLootRecipe.IsProgram(ability);

    private static bool IsCommanderIndependentActivatedDrawProgram(ICardAbility? ability) =>
        IsCommanderActivatedDrawLifeProgram(ability) || IsCommanderActivatedFixedDrawProgram(ability)
        || IsCommanderActivatedDrawDiscardProgram(ability) || IsTargetedActivatedDrawDiscardProgram(ability)
        || CreatureSacrificeLandRecipe.IsBackwoodsDraw(ability) || VampiricRitesRecipe.IsActivation(ability)
        || ScrySacrificeArtifactRecipe.IsCandyActivation(ability)
        || ability is not null && IsCommanderGraveyardExileDraw(ability);

    private static string CommanderAbilityDrawSourceKey(CommanderAbilityDrawSource binding) =>
        FormattableString.Invariant($"{CommanderAbilityDrawSourcePrefix}{binding.Resolution}:{binding.Source}:{binding.Owner}");

    private void CaptureCommanderAbilityDrawSource(AbilityResolution resolution, CardInstance source)
    {
        if (Commander is not null && IsCommanderIndependentActivatedDrawProgram(resolution.Ability))
            _commanderAbilityDrawSources.Add(resolution.Id.Value, new(resolution.Id.Value, source.Id.Value, source.Owner.Value));
    }

    private PlayerId? CommanderAbilityDrawSourceOwner(MatchState state, StackEntry entry)
    {
        if (entry.Kind != StackItemKind.ActivatedAbility || !IsCommanderIndependentActivatedDrawProgram(entry.Resolution.Ability)
            || !_commanderAbilityDrawSources.TryGetValue(entry.Resolution.Id.Value, out var binding)
            || binding.Source != entry.SourceCard.Value || !state.TryGetPlayer(new PlayerId(binding.Owner), out _)) return null;
        // CR 113.7a: the independent ability survives source movement, a new incarnation or removal.
        // The physical owner was captured before costs; never substitute the ability's controller.
        var source = state.Cards.TryGet(entry.SourceCard);
        return source is not null && source.Owner.Value != binding.Owner ? null : new PlayerId(binding.Owner);
    }

    private void SweepCommanderAbilityDrawSources(MatchState state)
    {
        if (_commanderAbilityDrawSources.Count == 0) return;
        var live = state.Stack.Select(entry => entry.Resolution.Id.Value).ToHashSet();
        foreach (var id in _commanderAbilityDrawSources.Keys.Where(id => !live.Contains(id)).ToArray())
            _commanderAbilityDrawSources.Remove(id);
    }

    private void CaptureCommanderAbilityDrawSources(MatchState state, IDictionary<string, long> counters)
    {
        SweepCommanderAbilityDrawSources(state);
        if (_commanderAbilityDrawSources.Count == 0) return;
        counters[CommanderAbilityDrawSourceCount] = _commanderAbilityDrawSources.Count;
        foreach (var binding in _commanderAbilityDrawSources.Values) counters[CommanderAbilityDrawSourceKey(binding)] = 1;
    }

    private static bool TryReadCommanderAbilityDrawSources(IReadOnlyDictionary<string, long> counters,
        out Dictionary<long, CommanderAbilityDrawSource> bindings, out string? error)
    {
        bindings = new(); error = null; counters.TryGetValue(CommanderAbilityDrawSourceCount, out var count);
        if (count < 0 || count > int.MaxValue) return InvalidCommanderAbilityDrawSnapshot(out error);
        foreach (var (key, value) in counters)
        {
            if (!key.StartsWith(CommanderAbilityDrawSourcePrefix, StringComparison.Ordinal)) continue;
            var parts = key[CommanderAbilityDrawSourcePrefix.Length..].Split(':');
            if (value != 1 || parts.Length != 3
                || !long.TryParse(parts[0], NumberStyles.None, CultureInfo.InvariantCulture, out var resolution) || resolution <= 0
                || !long.TryParse(parts[1], NumberStyles.None, CultureInfo.InvariantCulture, out var source) || source <= 0
                || !int.TryParse(parts[2], NumberStyles.None, CultureInfo.InvariantCulture, out var owner) || owner < 0)
                return InvalidCommanderAbilityDrawSnapshot(out error);
            var binding = new CommanderAbilityDrawSource(resolution, source, owner);
            if (key != CommanderAbilityDrawSourceKey(binding) || !bindings.TryAdd(resolution, binding))
                return InvalidCommanderAbilityDrawSnapshot(out error);
        }
        return count == bindings.Count || InvalidCommanderAbilityDrawSnapshot(out error);
    }

    private void RestoreCommanderAbilityDrawSources(IReadOnlyDictionary<string, long> counters)
    {
        if (!TryReadCommanderAbilityDrawSources(counters, out var bindings, out var error))
            throw new ArgumentException(error, nameof(counters));
        _commanderAbilityDrawSources.Clear();
        foreach (var pair in bindings) _commanderAbilityDrawSources.Add(pair.Key, pair.Value);
    }

    private bool TryValidateCommanderAbilityDrawSnapshot(MatchSnapshot.SnapshotState state,
        out Dictionary<long, CommanderAbilityDrawSource> bindings, out string? error)
    {
        if (!TryReadCommanderAbilityDrawSources(state.ModuleCounters, out bindings, out error)) return false;
        if (Commander is null) return bindings.Count == 0 || InvalidCommanderAbilityDrawSnapshot(out error);
        var expected = new HashSet<long>();
        try
        {
            foreach (var entry in state.Stack.Where(entry => entry.Kind == StackItemKind.ActivatedAbility))
            {
                var ability = ParseCardAbility(entry.AbilityJson);
                if (ability is null || !IsCommanderIndependentActivatedDrawProgram(ability)) continue;
                var plain = ResolutionSerializer.DeserializeResolution(entry.ResolutionJson, JsonSerializerOptions.Default);
                if (plain is null || plain.Id.Value != entry.Ability || plain.Source.Value != entry.SourceCard
                    || plain.Controller != entry.Controller || plain.Targets is null
                    || plain.Targets.Count != (IsTargetedGraveyardExileDraw(ability) ? 1 : 0)
                    || plain.StackTargets is not { Count: 0 }
                    || (IsTargetedActivatedDrawDiscardProgram(ability)
                        ? plain.PlayerTargets is not [var recipient] || !state.Players.Any(player => player.Id == recipient.Value)
                        : plain.PlayerTargets is not { Count: 0 })
                    || plain.ChosenModes is not { Count: 0 }
                    || plain.SuspendedDecisionId is not null && !IsActivatedLootProgram(ability)
                    || !expected.Add(entry.Ability) || !bindings.TryGetValue(entry.Ability, out var binding)
                    || binding.Source != entry.SourceCard
                    || !state.Players.Any(player => player.Id == binding.Owner)
                    || !state.Players.Any(player => player.Id == entry.Controller.Value
                        && (!player.HasLost || HasSurvivingTargetedDrawContinuation(state, entry, ability, plain, binding.Owner)))
                    || !state.TurnOrder.Contains(entry.Controller.Value)
                    || IsActivatedLootProgram(ability) && !HasSavedActivatedLootSource(state, binding.Source, binding.Owner)
                    || state.Cards.Where(card => card.Id == entry.SourceCard).Any(card => card.Owner.Value != binding.Owner))
                    return InvalidCommanderAbilityDrawSnapshot(out error);
                if (ReferenceEquals(entry, state.Stack.LastOrDefault())
                    && IsCommanderDrawDiscardProgram(ability) && !entry.Countered
                    && HasTerminalCommanderActivatedDrawDiscard(state, entry, ability, plain))
                {
                    error = "A concluded Magic match cannot have a pending Commander activated draw/discard continuation.";
                    return false;
                }
            }
        }
        catch (Exception exception) when (exception is JsonException or ArgumentException)
        {
            return InvalidCommanderAbilityDrawSnapshot(out error);
        }
        if (!expected.SetEquals(bindings.Keys)) return InvalidCommanderAbilityDrawSnapshot(out error);
        if (bindings.Count != 0)
        {
            if (!state.ModuleCounters.TryGetValue(AbilityCounter, out var nextAbility)
                || !state.ModuleCounters.TryGetValue(StackCounter, out var nextStack)
                || state.Stack.Any(entry => entry.Ability <= 0 || entry.Id <= 0 || nextAbility <= entry.Ability || nextStack <= entry.Id)
                || state.Stack.Select(entry => entry.Ability).Distinct().Count() != state.Stack.Count
                || state.Stack.Select(entry => entry.Id).Distinct().Count() != state.Stack.Count)
                return InvalidCommanderAbilityDrawSnapshot(out error);
        }
        return true;
    }

    private bool HasTerminalCommanderActivatedDrawDiscard(MatchSnapshot.SnapshotState state,
        MatchSnapshot.SnapshotStackEntry snapshot, ICardAbility ability, ResolutionSerializer.PlainResolution plain)
    {
        if (state.PendingDecisions.Count == 0) return false;
        var survivors = state.Players.Where(player => !player.HasLost).Select(player => new PlayerId(player.Id)).ToArray();
        if (!MatchResolver.Resolve(state.Players.Count, survivors, Seating, Teams).Concluded) return false;
        var entry = ReadCommanderAbilityDrawEntry(snapshot, ability, plain);
        foreach (var saved in state.PendingDecisions)
        {
            if (!Enum.TryParse<DecisionKind>(saved.Kind, out var kind)) continue;
            // Only phase and binding metadata are needed to recognize an impossible continuation.
            var request = new DecisionRequest(new DecisionId(saved.Id), saved.Player, kind, saved.Prompt,
                [], saved.MinSelections, saved.MaxSelections, saved.AbilityId) {
                RequiresOrdering = saved.RequiresOrdering, MoveToZone = saved.MoveToZone, TapOnArrival = saved.TapOnArrival };
            if (IsCommanderActivatedDrawDiscardContinuation(entry, request)) return true;
        }
        return false;
    }

    private static StackEntry ReadCommanderAbilityDrawEntry(MatchSnapshot.SnapshotStackEntry snapshot,
        ICardAbility ability, ResolutionSerializer.PlainResolution plain) =>
        new(new StackItemId(snapshot.Id), new CardInstanceId(snapshot.SourceCard), new AbilityInstanceId(snapshot.Ability),
            snapshot.Description, snapshot.Controller, new AbilityResolution(plain.Id, ability, plain.Source, plain.Controller,
                plain.Targets, plain.ChosenModes, plain.StackTargets, plain.PlayerTargets), snapshot.Kind);

    private static bool HasSurvivingTargetedDrawContinuation(MatchSnapshot.SnapshotState state,
        MatchSnapshot.SnapshotStackEntry snapshot, ICardAbility ability, ResolutionSerializer.PlainResolution plain, int sourceOwner)
    {
        if (snapshot.Countered || !IsTargetedActivatedDrawDiscardProgram(ability) || plain.PlayerTargets is not [var recipient]
            || !state.Players.Any(player => player.Id == recipient.Value && !player.HasLost)) return false;
        // Reuse the canonical predicates, then bind the physical question options before allowing
        // the departed controller. Nothing is restored into or mutated on the destination here.
        var entry = ReadCommanderAbilityDrawEntry(snapshot, ability, plain);
        foreach (var saved in state.PendingDecisions.Where(request => request.Player == recipient && request.Id > 0))
        {
            if (!Enum.TryParse<DecisionKind>(saved.Kind, out var kind) || kind is not (DecisionKind.ChooseCard or DecisionKind.YesNo)) continue;
            var options = JsonSerializer.Deserialize<DecisionOption[]>(saved.OptionsJson, JsonSerializerOptions.Default);
            if (options is null || options.Any(option => option is null)) continue;
            var request = new DecisionRequest(new DecisionId(saved.Id), saved.Player, kind, saved.Prompt,
                options, saved.MinSelections, saved.MaxSelections, saved.AbilityId) {
                RequiresOrdering = saved.RequiresOrdering, MoveToZone = saved.MoveToZone, TapOnArrival = saved.TapOnArrival };
            if (IsCommanderDrawDiscardContinuation(entry, request)
                && HasTargetedDiscardSnapshotOptions(state, request, ((DiscardEffect)ability.Effects[1]).Count)) return true;
            if (kind == DecisionKind.YesNo && saved.Prompt == CommanderHandReplacementPrompt && saved.MinSelections == 1
                && saved.MaxSelections == 1 && !saved.RequiresOrdering && !saved.TapOnArrival && saved.MoveToZone is null
                && TryReadCommanderDrawReplacement(entry, request, out var card, out var move, out var owner, out _, out _)
                && owner.Value == sourceOwner && options.Length == 2
                && options.Select(option => option.Id).SequenceEqual(new[] { CommanderHandReplacementOption, DecisionOptions.Decline })
                && options.All(option => option.Enabled && option.Card == card && option.Amount == 0 && option.Group is null)
                && HasSavedCommanderDrawLibraryObject(state, recipient, card, move)) return true;
        }
        return false;
    }

    private static bool HasTargetedDiscardSnapshotOptions(MatchSnapshot.SnapshotState state, DecisionRequest request, int count)
    {
        var hands = state.Zones.Where(zone => zone.Kind == ZoneKind.Hand && zone.Owner == request.Player).Take(2).ToArray();
        if (hands.Length != 1) return false;
        var ids = hands[0].Order.ToHashSet();
        if (ids.Count != hands[0].Order.Count || request.MinSelections != Math.Min(count, ids.Count)
            || request.Options.Count != ids.Count || request.Options.Select(option => option.Card).Distinct().Count() != ids.Count) return false;
        return request.Options.All(option => option.Enabled && option.Amount == 0 && option.Group is null && option.Card is { } card
            && ids.Contains(card.Value) && option.Id == card.Value.ToString(CultureInfo.InvariantCulture)
            && state.Cards.Any(item => item.Id == card.Value && item.Owner == request.Player && item.Zone == ZoneId.Of(ZoneKind.Hand, request.Player)));
    }

    private static bool InvalidCommanderAbilityDrawSnapshot(out string? error)
    {
        error = "The snapshot contains invalid Commander activated draw source bindings.";
        return false;
    }
}
