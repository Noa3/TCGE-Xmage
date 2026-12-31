// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using System.Globalization;
using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

public sealed partial class MagicRules
{
    private const string CommanderEnabledCounter = "magic.commander.enabled";
    private const string CommanderDamageCounterPrefix = "magic.commander.damage:";
    private const string CommanderSourceCounterPrefix = "magic.commander.source:";
    private static string CommanderSourceCounterKey(CardInstanceId source) =>
        FormattableString.Invariant($"{CommanderSourceCounterPrefix}{source.Value}");

    private static string CommanderDamageCounterKey(PlayerId victim, CardInstanceId source) =>
        FormattableString.Invariant($"{CommanderDamageCounterPrefix}{victim.Value}:{source.Value}");

    private void CaptureCommanderDamageCounters(IDictionary<string, long> counters)
    {
        counters[CommanderEnabledCounter] = Commander is null ? 0 : 1;
        if (Commander is null)
            return;

        // Enumeration order is not game state; keep serialized snapshots reproducible.
        foreach (var source in Commander.DesignatedCommanders.OrderBy(source=>source.Value))
            counters[CommanderSourceCounterKey(source)]=1;
        foreach (var (victim, source, amount) in Commander.CommanderDamage
                     .OrderBy(entry => entry.Opfer.Value).ThenBy(entry => entry.Commander.Value))
            counters[CommanderDamageCounterKey(victim, source)] = amount;
    }

    public bool TryValidateCounters(IReadOnlyDictionary<string, long> counters, out string? error) =>
        TryValidateResolutionCounters(counters, out error)
        && TryReadCommanderDamageCounters(counters, out _, out _, out error)
        && TryReadSpellPaymentCounters(counters,out _,out error)
        && TryReadCommanderReturnCounters(counters,out _,out _,out _,out error)
        && TryReadAuraTargetIncarnationCounters(counters,out _,out _,out _,out error)
        && TryReadEquipmentTargetCounters(counters,out _,out error)
        && TryReadEntryTriggerCounters(counters,out _,out _,out error)
        && TryReadCounterSources(counters,out _,out error)
        && TryReadCommanderAbilityDrawSources(counters,out _,out error)
        && TryReadCleanupCounters(counters,out _,out error)
        && TryReadLegendCounters(counters,out _,out error)
        && TryReadSignatureSpellCounters(counters,out _,out error)
        && TryReadOathbreakerReturnCounters(counters,out _,out _,out error)
        && TryReadCommanderMoveCounters(counters,out _,out error);

    private bool TryReadCommanderDamageCounters(IReadOnlyDictionary<string, long> counters,
        out List<(PlayerId Victim, CardInstanceId Source, int Amount)> damage,
        out List<CardInstanceId> designations, out string? error)
    {
        damage = new();
        designations = new();
        error = null;
        if (!counters.TryGetValue(CommanderEnabledCounter, out var enabled)
            || enabled != (Commander is null ? 0 : 1))
        {
            error = "The snapshot Commander mode does not match this rules instance.";
            return false;
        }

        foreach (var (key, amount) in counters)
        {
            if (key.StartsWith(CommanderSourceCounterPrefix,StringComparison.Ordinal))
            {
                if (Commander is null || amount!=1
                    || !long.TryParse(key[CommanderSourceCounterPrefix.Length..],NumberStyles.None,CultureInfo.InvariantCulture,out var id)
                    || id<=0 || key!=CommanderSourceCounterKey(new CardInstanceId(id)))
                {
                    error="The snapshot contains an invalid Commander designation counter.";
                    return false;
                }
                designations.Add(new CardInstanceId(id));
                continue;
            }
            if (!key.StartsWith(CommanderDamageCounterPrefix, StringComparison.Ordinal))
                continue;

            var parts = key[CommanderDamageCounterPrefix.Length..].Split(':');
            if (Commander is null || parts.Length != 2
                || !int.TryParse(parts[0], NumberStyles.None, CultureInfo.InvariantCulture, out var victim)
                || !long.TryParse(parts[1], NumberStyles.None, CultureInfo.InvariantCulture, out var source)
                || victim < 0 || source <= 0 || amount <= 0 || amount > int.MaxValue
                || key != CommanderDamageCounterKey(new PlayerId(victim), new CardInstanceId(source)))
            {
                error = "The snapshot contains an invalid Commander damage counter.";
                return false;
            }

            damage.Add((new PlayerId(victim), new CardInstanceId(source), (int)amount));
        }
        return true;
    }

    private void RestoreCommanderDamageCounters(IReadOnlyDictionary<string, long> counters)
    {
        if (!TryReadCommanderDamageCounters(counters, out var damage, out var designations, out var error))
            throw new ArgumentException(error, nameof(counters));

        // Replace, do not merge: entries created after this snapshot belong to an abandoned future.
        Commander?.RestoreDesignations(designations);
        Commander?.RestoreDamageTracking(damage);
    }
}
