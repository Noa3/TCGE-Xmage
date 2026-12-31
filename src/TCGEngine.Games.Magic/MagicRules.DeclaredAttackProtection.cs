// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using System.Text.Json;
using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

public sealed partial class MagicRules
{
    private AngelicGuardianRecipe.ProtectDeclaredAttackersEffect BindDeclaredAttackProtection(EffectContext context)
    {
        if (context.State.PhaseContext is not MagicCombatContext
            { Current: CombatStep.BeforeBlockersPriority } combat
            || combat.AttackingPlayer != context.Controller
            || !_counterSources.TryGetValue(CounterSourceStackKey(context.Resolution.Id), out var binding)
            || binding.Source != context.Resolution.Source.Value
            || binding.AttackDeclaration is not { Count: > 0 } declared)
            throw new InvalidOperationException("Attack protection requires the bound declaration.");

        // CR 400.7, 508.4 and 611.2c: the same object need not still be attacking or controlled
        // by the declaring player, but a card that left and returned is not that object.
        var recipients = declared.Keys.Select(id => new CardInstanceId(id))
            .Where(id => IncarnationOf(id) == declared[id.Value]).OrderBy(id => id.Value).ToArray();
        return new(recipients);
    }

    private bool TryValidateDeclaredAttackProtection(MatchSnapshot.SnapshotState state, out string? error)
    {
        error = null;
        if (!TryReadEntryTriggerCounters(state.ModuleCounters, out _, out var waiting, out error)
            || !TryReadCounterSources(state.ModuleCounters, out var bindings, out error)) return false;
        var sources = new HashSet<long>();
        var combat = ParsePhaseContext(state.PhaseContextJson ?? string.Empty) as MagicCombatContext;
        // Check the group captured by each trigger against the declaration. A bare card's
        // attack flags cannot establish membership: they can be default or from an old combat.
        bool HasDeclaration(string key) => bindings.TryGetValue(key, out var binding)
            && binding.AttackDeclaration is { Count: > 0 } captured
            && combat?.DeclaredAttackIncarnations is { } declared && declared.Count == captured.Count
            && captured.All(pair => declared.TryGetValue(pair.Key, out var incarnation) && incarnation == pair.Value);
        foreach (var pending in waiting)
        {
            if (AngelicGuardianRecipe.TriggerSource(pending.Ability) is null) continue;
            if (pending.Controller != combat?.AttackingPlayer || pending.TargetDecisionId is not null
                || !sources.Add(pending.Source.Value) || !HasDeclaration(CounterSourcePendingKey(pending.Id)))
                return InvalidAttackProtection(out error);
        }
        try
        {
            foreach (var entry in state.Stack)
            {
                if (ParseCardAbility(entry.AbilityJson) is not { } ability
                    || AngelicGuardianRecipe.TriggerSource(ability) is null) continue;
                var resolution = ResolutionSerializer.DeserializeResolution(entry.ResolutionJson, JsonSerializerOptions.Default);
                if (entry.Controller != combat?.AttackingPlayer || entry.Kind != StackItemKind.TriggeredAbility
                    || !sources.Add(entry.SourceCard) || resolution is not { SuspendedDecisionId: null }
                    || !HasDeclaration(CounterSourceStackKey(new AbilityInstanceId(entry.Ability)))
                    || state.PendingPayments.Any(payment => payment.ResolutionId == entry.Ability))
                    return InvalidAttackProtection(out error);
                // The counter-source preflight also checks the registered definition and resolution envelope.
            }
        }
        catch (Exception ex) when (ex is JsonException or ArgumentException)
        {
            return InvalidAttackProtection(out error);
        }
        if (sources.Count == 0) return true;
        if (state.Phase != nameof(MagicPhase.Combat)
            || combat is not { Current: CombatStep.BeforeBlockersPriority, NoAttackersDeclared: false,
                DeclaredAttackIncarnations: { Count: > 0 } declared, Attackers: { } attackers }
            || !combat.AttackingPlayer.IsValid || attackers.Distinct().Count() != attackers.Count)
            return InvalidAttackProtection(out error);

        var live = attackers.Select(id => id.Value).ToHashSet();
        // Require the original declaration to match living combat membership plus the explicit
        // removals observed in this combat. Card flags can be default or stale from an earlier combat.
        var removed = (combat.RemovedDeclaredAttackers ?? []).ToHashSet();
        if (combat.RemovedDeclaredAttackers is { Count: var count } && count != removed.Count)
            return InvalidAttackProtection(out error);
        var cards = state.Cards.Where(card => declared.ContainsKey(card.Id)).ToLookup(card => card.Id);
        var sequence = state.ModuleCounters.GetValueOrDefault(AuraIncarnationSequenceCounter);
        foreach (var (id, incarnation) in declared)
        {
            var current = state.ModuleCounters.GetValueOrDefault(AuraIncarnationKey(new CardInstanceId(id)));
            if (id <= 0 || id >= state.NextCardId || incarnation < 0 || incarnation > sequence || incarnation > current)
                return InvalidAttackProtection(out error);
            var isAttacking = live.Remove(id);
            if (isAttacking == removed.Remove(id)) return InvalidAttackProtection(out error);
            var matches = cards[id].Take(2).ToArray();
            if (matches is [{ } card])
            {
                if (current == incarnation && (card.Zone.Kind != ZoneKind.Battlefield
                    || card.AttackingPlayer != combat.AttackingPlayer || card.IsAttacking != isAttacking)
                    || isAttacking && current != incarnation)
                    return InvalidAttackProtection(out error);
            }
            else if (matches.Length != 0 || isAttacking || current == incarnation && !state.Players.Any(player => player.HasLost))
                return InvalidAttackProtection(out error);
        }
        return live.Count == 0 && removed.Count == 0 || InvalidAttackProtection(out error);
    }

    private static bool InvalidAttackProtection(out string? error)
    {
        error = "The Magic snapshot contains invalid attack protection state.";
        return false;
    }
}
