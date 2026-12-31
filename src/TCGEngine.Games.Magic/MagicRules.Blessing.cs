// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using System.Globalization;
using System.Text.Json;
using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

public sealed partial class MagicRules
{
    private const string BlessingPumpPrefix = "magic.blessing.pump:";
    private readonly Dictionary<AbilityInstanceId, BlessingPumpBinding> _blessingPumps = new();

    private sealed record BlessingPumpBinding(CardInstanceId Source, PlayerId Owner, PlayerId Controller,
        long SourceVersion, bool Departed = false, ObjectIncarnation? LastHost = null)
    {
        internal string Key(AbilityInstanceId id) => FormattableString.Invariant(
            $"{BlessingPumpPrefix}{id.Value}:{Source.Value}:{Owner.Value}:{Controller.Value}:{SourceVersion}:{(Departed ? 1 : 0)}:{LastHost?.Card.Value ?? 0}:{LastHost?.Version ?? 0}");
    }

    private void CaptureBlessingPump(AbilityResolution resolution, CardInstance source) =>
        _blessingPumps.Add(resolution.Id, new(source.Id, source.Owner, resolution.Controller, IncarnationOf(source.Id)));

    private void ObserveBlessingDeparture(MatchState state, CardInstanceId source)
    {
        if (_blessingPumps.Count == 0 || state.Cards.TryGet(source) is not { Zone.Kind: ZoneKind.Battlefield } aura) return;
        foreach (var (id, binding) in _blessingPumps.Where(pair => pair.Value.Source == source && !pair.Value.Departed
                     && pair.Value.SourceVersion == IncarnationOf(source)).ToArray())
            _blessingPumps[id] = binding with { Departed = true, LastHost = BlessingHost(state, aura) };
    }

    private ObjectIncarnation? BlessingHost(MatchState state, CardInstance aura) => aura.AttachedTo is { } host
        && state.Cards.TryGet(host) is { Zone.Kind: ZoneKind.Battlefield } ? new(host, IncarnationOf(host)) : null;

    private void ResolveBlessingPump(EffectContext context)
    {
        if (!_blessingPumps.Remove(context.Resolution.Id, out var binding) || binding.Source != context.Resolution.Source)
            throw new InvalidOperationException("Blessing's activation has no bound source.");

        // CR 303.4m / 608.2h: use the current attachment of this Aura, or its last known
        // attachment if it left. Neither the ability nor this lookup targets a permanent.
        var recipient = binding.Departed ? binding.LastHost
            : context.State.Cards.TryGet(binding.Source) is { Zone.Kind: ZoneKind.Battlefield } aura
              && IncarnationOf(binding.Source) == binding.SourceVersion ? BlessingHost(context.State, aura) : null;
        if (recipient is { } host && IncarnationOf(host.Card) == host.Version
            && context.State.Cards.TryGet(host.Card) is { Zone.Kind: ZoneKind.Battlefield } live)
        {
            var source = binding.Source.ToString();
            var expires = context.State.TurnNumber;
            context.Runtime.AddCounterModifier(live.Id, new StatModifier("power", 1, source, expires));
            context.Runtime.AddCounterModifier(live.Id, new StatModifier("toughness", 1, source, expires));
            context.Log($"{MagicCardNames.Name(context, live)} gets +1/+1 until end of turn.");
        }
    }

    private void SweepBlessingPumps(MatchState state)
    {
        if (_blessingPumps.Count == 0) return;
        var live = state.Stack.Select(entry => entry.Resolution.Id).ToHashSet();
        foreach (var id in _blessingPumps.Keys.Where(id => !live.Contains(id)).ToArray()) _blessingPumps.Remove(id);
    }

    private void CaptureBlessingPumps(MatchState state, IDictionary<string, long> counters)
    {
        SweepBlessingPumps(state);
        foreach (var (id, binding) in _blessingPumps.OrderBy(pair => pair.Key.Value)) counters.Add(binding.Key(id), 1);
    }

    private static bool TryReadBlessingPumps(IReadOnlyDictionary<string, long> counters,
        out Dictionary<AbilityInstanceId, BlessingPumpBinding> bindings, out string? error)
    {
        static bool ReadNatural(string text, out long number) =>
            long.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out number);

        bindings = new();
        error = "The snapshot contains an invalid Blessing pump binding.";
        foreach (var (key, value) in counters)
        {
            if (!key.StartsWith(BlessingPumpPrefix, StringComparison.Ordinal)) continue;
            var parts = key[BlessingPumpPrefix.Length..].Split(':');
            if (parts.Length != 8 || value != 1 || !ReadNatural(parts[0], out var id) || id == 0
                || !ReadNatural(parts[1], out var source) || source == 0
                || !ReadNatural(parts[2], out var owner) || owner > int.MaxValue
                || !ReadNatural(parts[3], out var controller) || controller > int.MaxValue
                || !ReadNatural(parts[4], out var version) || parts[5] is not ("0" or "1")
                || !ReadNatural(parts[6], out var host) || host == source || !ReadNatural(parts[7], out var hostVersion)
                || host == 0 && hostVersion != 0 || host != 0 && parts[5] != "1") return false;
            var binding = new BlessingPumpBinding(new(source), new((int)owner), new((int)controller), version, parts[5] == "1",
                host == 0 ? null : new ObjectIncarnation(new(host), hostVersion));
            if (binding.Key(new(id)) != key || !bindings.TryAdd(new(id), binding)) return false;
        }
        error = null;
        return true;
    }

    private void RestoreBlessingPumps(IReadOnlyDictionary<string, long> counters)
    {
        if (!TryReadBlessingPumps(counters, out var bindings, out var error)) throw new ArgumentException(error, nameof(counters));
        _blessingPumps.Clear();
        foreach (var (id, binding) in bindings) _blessingPumps.Add(id, binding);
    }

    private bool TryValidateBlessingPumps(MatchSnapshot.SnapshotState state, out string? error)
    {
        if (!TryReadBlessingPumps(state.ModuleCounters, out var bindings, out error)) return false;
        error = "The snapshot contains an invalid Blessing pump binding.";
        try
        {
            foreach (var entry in state.Stack)
            {
                using var template = JsonDocument.Parse(entry.AbilityJson);
                if (template.RootElement.ValueKind != JsonValueKind.Object
                    || !template.RootElement.TryGetProperty("Id", out var templateId)
                    || templateId.ValueKind != JsonValueKind.String || !templateId.ValueEquals(BlessingRecipe.PumpId)) continue;
                var id = new AbilityInstanceId(entry.Ability);
                // Magic assigns its stack ability IDs independently of the core allocator.
                if (!BlessingRecipe.IsPump(ParseCardAbility(entry.AbilityJson))
                    || !bindings.Remove(id, out var binding) || id.Value <= 0
                    || id.Value >= state.ModuleCounters.GetValueOrDefault(AbilityCounter)
                    || entry.Kind != StackItemKind.ActivatedAbility || entry.SourceCard != binding.Source.Value
                    || entry.Controller != binding.Controller || !state.TurnOrder.Contains(binding.Controller.Value)
                    || state.Players.Count(player => player.Id == binding.Controller.Value && !player.HasLost) != 1
                    || ResolutionSerializer.DeserializeResolution(entry.ResolutionJson, JsonSerializerOptions.Default) is not
                        { Targets.Count: 0, PlayerTargets.Count: 0, StackTargets.Count: 0, ChosenModes.Count: 0,
                          EventController: null, TriggerObject: null, SuspendedDecisionId: null } run
                    || run.Id != id || run.Source != binding.Source || run.Controller != binding.Controller
                    || !ValidSavedBlessingSource(state, binding)) return false;
            }
        }
        catch (JsonException) { return false; }
        if (bindings.Count != 0) return false;
        error = null;
        return true;
    }

    private bool ValidSavedBlessingSource(MatchSnapshot.SnapshotState state, BlessingPumpBinding binding)
    {
        if (binding.Source.Value >= state.NextCardId || _pool.Find(BlessingRecipe.Printing) is not { } definition
            || !BlessingRecipe.Accept(_pool, definition)
            || state.Players.Where(player => player.Id == binding.Owner.Value).ToArray() is not [var owner]
            || !TryReadAuraTargetIncarnationCounters(state.ModuleCounters, out _, out var versions, out _, out _)) return false;

        if (binding.LastHost is { } host && (host.Card.Value >= state.NextCardId || host.Version > versions.GetValueOrDefault(host.Card)))
            return false;
        var sources = state.Cards.Where(card => card.Id == binding.Source.Value).ToArray();
        if (sources.Length == 0)
            return owner.HasLost && binding.Departed && binding.SourceVersion <= versions.GetValueOrDefault(binding.Source)
                && !state.Zones.Any(zone => zone.Order.Contains(binding.Source.Value));
        if (sources is not [var source] || owner.HasLost || source.Owner != binding.Owner || source.IsToken
            || source.DefinitionId != definition.Id || state.Zones.Where(zone => zone.Order.Contains(source.Id)).ToArray() is not [var pile])
            return false;
        var currentVersion = versions.GetValueOrDefault(binding.Source);
        return binding.Departed ? binding.SourceVersion < currentVersion
            : pile.Kind == ZoneKind.Battlefield && binding.SourceVersion == currentVersion;
    }
}
