// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using System.Globalization;
using System.Text.Json;
using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

public sealed partial class MagicRules
{
    private const string CastingSacrificeValuePrefix = "magic.casting-sacrifice-value:";
    private const string CastingSacrificeValueCount = "magic.casting-sacrifice-value.count";
    private static string CastingSacrificeValueKey(CastingSacrificeValue value) => FormattableString.Invariant(
        $"{CastingSacrificeValuePrefix}{value.Resolution}:{value.Source}:{value.Controller}:{value.SourceOwner}:{value.Victim}");

    private void CaptureCastingSacrificeValues(MatchState state, IDictionary<string, long> counters)
    {
        if (_castingSacrificeValues.Count == 0) return;
        var live = state.Stack.Where(entry => !entry.Countered).Select(entry => entry.Resolution.Id.Value).ToHashSet();
        foreach (var id in _castingSacrificeValues.Keys.Where(id => !live.Contains(id)).ToArray()) _castingSacrificeValues.Remove(id);
        if (_castingSacrificeValues.Count == 0) return;
        counters[CastingSacrificeValueCount] = _castingSacrificeValues.Count;
        foreach (var value in _castingSacrificeValues.Values) counters[CastingSacrificeValueKey(value)] = value.Amount;
    }
    private static bool TryReadCastingSacrificeValues(IReadOnlyDictionary<string, long> counters,
        out Dictionary<long, CastingSacrificeValue> values, out string? error)
    {
        values = new(); error = null; counters.TryGetValue(CastingSacrificeValueCount, out var count);
        if (count is < 0 or > int.MaxValue) return InvalidCastingSacrificeValueSnapshot(out error);
        foreach (var (key, amount) in counters)
        {
            if (!key.StartsWith(CastingSacrificeValuePrefix, StringComparison.Ordinal)) continue;
            var parts = key[CastingSacrificeValuePrefix.Length..].Split(':');
            if (parts.Length != 5 || amount is < 0 or > int.MaxValue
                || !long.TryParse(parts[0], NumberStyles.None, CultureInfo.InvariantCulture, out var resolution) || resolution <= 0
                || !long.TryParse(parts[1], NumberStyles.None, CultureInfo.InvariantCulture, out var source) || source <= 0
                || !int.TryParse(parts[2], NumberStyles.None, CultureInfo.InvariantCulture, out var controller) || controller < 0
                || !int.TryParse(parts[3], NumberStyles.None, CultureInfo.InvariantCulture, out var owner) || owner < 0
                || !long.TryParse(parts[4], NumberStyles.None, CultureInfo.InvariantCulture, out var victim) || victim <= 0 || victim == source)
                return InvalidCastingSacrificeValueSnapshot(out error);
            var value = new CastingSacrificeValue(resolution, source, controller, owner, victim, (int)amount);
            if (key != CastingSacrificeValueKey(value) || !values.TryAdd(resolution, value)) return InvalidCastingSacrificeValueSnapshot(out error);
        }
        return values.Count == count || InvalidCastingSacrificeValueSnapshot(out error);
    }
    private void RestoreCastingSacrificeValues(IReadOnlyDictionary<string, long> counters)
    {
        if (!TryReadCastingSacrificeValues(counters, out var values, out var error)) throw new ArgumentException(error, nameof(counters));
        _castingSacrificeValues.Clear(); foreach (var pair in values) _castingSacrificeValues.Add(pair.Key, pair.Value);
    }
    private bool TryValidateCastingSacrificeValueSnapshot(MatchSnapshot.SnapshotState state, out string? error)
    {
        if (!TryReadCastingSacrificeValues(state.ModuleCounters, out var values, out error)) return false;
        var expected = new HashSet<long>();
        try
        {
            foreach (var entry in state.Stack)
            {
                if (ParseCardAbility(entry.AbilityJson) is not ActivatedAbility ability) continue;
                var usesPower = ability.Effects is [CastingSacrificePowerDamageEffect]
                    || AdditionalSacrificeDamageRecipe.IsPowerDrawProgram(ability);
                if (!usesPower && !SacrificeManaValueDrawRecipe.IsProgram(ability)) continue;
                var definition = ability.Id.EndsWith(":spell", StringComparison.Ordinal) ? _pool.Find(ability.Id[..^6]) : null;
                if (definition is null || entry.Kind != StackItemKind.Spell
                    || !(usesPower ? AdditionalSacrificeDamageRecipe.Supports(definition, ability)
                        : SacrificeManaValueDrawRecipe.Supports(definition, ability) && !entry.Countered))
                    return InvalidCastingSacrificeValueSnapshot(out error);
                var source = state.Cards.FirstOrDefault(card => card.Id == entry.SourceCard);
                if (source is not null && (source.Zone != ZoneId.Stack || source.Controller != entry.Controller || source.DefinitionId != definition.Id))
                    return InvalidCastingSacrificeValueSnapshot(out error);
                if (entry.Countered || state.PendingPayments.Any(payment => payment.ResolutionId == entry.Ability))
                {
                    if (values.ContainsKey(entry.Ability)) return InvalidCastingSacrificeValueSnapshot(out error);
                    continue;
                }
                if (!expected.Add(entry.Ability) || !values.TryGetValue(entry.Ability, out var value)
                    || value.Source != entry.SourceCard || value.Controller != entry.Controller.Value
                    || !state.Players.Any(player => player.Id == value.Controller && !player.HasLost)
                    || !state.TurnOrder.Contains(value.Controller)
                    || !state.Players.Any(player => player.Id == value.SourceOwner)
                    || source is not null && source.Owner.Value != value.SourceOwner
                    || source is null && !state.Players.Any(player => player.Id == value.SourceOwner && player.HasLost))
                    return InvalidCastingSacrificeValueSnapshot(out error);
                var plain = ResolutionSerializer.DeserializeResolution(entry.ResolutionJson, JsonSerializerOptions.Default);
                if (plain is null || plain.Id.Value != entry.Ability || plain.Source.Value != value.Source || plain.Controller != entry.Controller
                    || !SpellRestrictionRecipe.HasPrintedTargets(ability, plain.Targets, plain.StackTargets, plain.PlayerTargets)
                    || plain.ChosenModes is not { Count: 0 } || plain.SuspendedDecisionId is not null)
                    return InvalidCastingSacrificeValueSnapshot(out error);
            }
        }
        catch (JsonException) { return InvalidCastingSacrificeValueSnapshot(out error); }
        return expected.SetEquals(values.Keys) || InvalidCastingSacrificeValueSnapshot(out error);
    }
    private static bool InvalidCastingSacrificeValueSnapshot(out string? error)
    {
        error = "The snapshot contains an invalid paid sacrifice value observation."; return false;
    }
}
