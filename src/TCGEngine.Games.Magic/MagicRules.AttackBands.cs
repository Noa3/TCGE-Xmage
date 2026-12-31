// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using System.Text.Json;
using System.Text.Json.Serialization;
using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

public sealed partial class MagicRules
{
    private static string? ValidateAttackBands(MatchState state, IReadOnlyList<IReadOnlyList<CardInstanceId>>? bands,
        HashSet<CardInstanceId> declared)
    {
        if (bands is not { Count: > 0 }) return null;
        var seen = new HashSet<CardInstanceId>();
        foreach (var band in bands)
        {
            if (band is not { Count: > 0 }) return "An attack band cannot be empty.";
            var withoutBanding = 0;
            foreach (var member in band)
            {
                if (!declared.Contains(member) || !seen.Add(member))
                    return "Each band member must be a distinct declared attacker in only one band.";
                if (!HasBlockingKeyword(state, state.Cards.Get(member), MagicKeywords.Banding)) withoutBanding++;
            }
            // CR 702.22c/d: at least one member has banding and no more than one lacks it.
            // The current declaration has exactly one defender, shared by all attackers.
            if (withoutBanding == band.Count || withoutBanding > 1)
                return "An attack band needs at least one attacker with banding and allows at most one without it.";
        }
        return null;
    }

    private static bool TryValidateAttackBandSnapshot(MatchSnapshot.SnapshotState state, out string? error)
    {
        error = null;
        if (string.IsNullOrEmpty(state.PhaseContextJson)) return true;
        JsonDocument document;
        try { document = JsonDocument.Parse(state.PhaseContextJson); }
        catch (JsonException) { return true; } // Leave legacy phase parsing behavior unchanged.
        using (document)
        {
            if (document.RootElement.ValueKind != JsonValueKind.Object) return true;
            var fields = document.RootElement.EnumerateObject().Select(property => property.Name)
                .ToHashSet(StringComparer.OrdinalIgnoreCase);
            var hasBands = fields.Contains(nameof(MagicCombatContext.AttackBands));
            var hasBlockerDamage = fields.Contains(nameof(MagicCombatContext.BlockerStrikeAssignments));
            var hasDefensiveDamage = HasStrikeAssignmentField(document.RootElement, nameof(StrikeCombatAssignment.DefensiveBandingChooser));
            var hasBatchedDamage = HasStrikeAssignmentField(document.RootElement, nameof(StrikeCombatAssignment.IsBatchAllocation));
            if (!hasBands && !hasBlockerDamage && !hasDefensiveDamage && !hasBatchedDamage) return true;
            error = "The snapshot contains invalid attack bands or combat damage assignments.";
            if (state.Phase != nameof(MagicPhase.Combat)) return false;
            MagicCombatContext? combat;
            try { combat = document.RootElement.Deserialize<MagicCombatContext>(PhaseContextJson); }
            catch (JsonException) { return false; }
            if (combat is null || hasBlockerDamage && !ValidateSavedBlockerDamage(state, combat)
                || hasDefensiveDamage && !ValidateSavedDefensiveBandingDamage(state, combat)
                || hasBatchedDamage && !ValidateSavedBatchedDamage(state, combat)) return false;
            if (!hasBands) { error = null; return true; }
            if (combat.AttackBands is not { Count: > 0 } bands || combat.Attackers is null || combat.NoAttackersDeclared
                || combat.Current is not (CombatStep.BeforeBlockersPriority or CombatStep.DeclareBlockers or
                    CombatStep.BeforeDamagePriority or CombatStep.AssignDamage or CombatStep.AfterDamagePriority
                    or CombatStep.EndOfCombatPriority)) return false;
            var active = combat.Attackers.ToHashSet();
            var cards = state.Cards.Where(card => card.Zone == ZoneId.Battlefield && card.IsAttacking
                && card.Controller == combat.AttackingPlayer && card.AttackingPlayer == combat.AttackingPlayer)
                .Select(card => new CardInstanceId(card.Id)).ToHashSet();
            var seen = new HashSet<CardInstanceId>();
            foreach (var band in bands)
                if (band is not { Count: > 0 } || band.Any(member =>
                    !member.IsValid || !active.Contains(member) || !cards.Contains(member) || !seen.Add(member))) return false;
            // Losing a keyword (or the last member with it) after declaration does not invalidate a live band.
            error = null;
            return true;
        }
    }

    private static bool HasStrikeAssignmentField(JsonElement root, string name) => root.EnumerateObject().Any(property =>
        property.Name.Equals(nameof(MagicCombatContext.StrikeAssignments), StringComparison.OrdinalIgnoreCase)
        && property.Value.ValueKind == JsonValueKind.Array
        && property.Value.EnumerateArray().Any(assignment => assignment.ValueKind == JsonValueKind.Object
            && assignment.EnumerateObject().Any(field => field.Name.Equals(name, StringComparison.OrdinalIgnoreCase))));
}

public sealed partial class MagicCombatContext
{
    /// <summary>Current members of declared bands; null in ordinary combat and older snapshots.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public List<List<CardInstanceId>>? AttackBands { get; set; }

    internal void PruneAttackBands()
    {
        if (AttackBands is not { } bands) return;
        foreach (var band in bands) band.RemoveAll(member => !Attackers.Contains(member));
        bands.RemoveAll(band => band.Count == 0);
        if (bands.Count == 0) AttackBands = null;
    }

    internal IEnumerable<CardInstanceId> BlockedBandMembers(CardInstanceId declared)
    {
        // CR 702.22h: expand after a legal direct block, without repeating its evasion check.
        yield return declared;
        if (AttackBands?.FirstOrDefault(band => band.Contains(declared)) is not { } members) yield break;
        foreach (var member in members)
            if (member != declared && Attackers.Contains(member)) yield return member;
    }
}
