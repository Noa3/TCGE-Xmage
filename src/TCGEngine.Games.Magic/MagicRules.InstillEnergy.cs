// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using System.Text.Json;
using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

public sealed partial class MagicRules
{
    // CR 302.6: this exception is for declaring attackers, not for paying tap-symbol costs.
    private static bool SicknessPreventsAttack(MatchState state, CardInstance card) => card.HasSummoningSickness
        && !HasHaste(state, card) && !state.Battlefields.Any(aura => InstillEnergyRecipe.IsPrintingId(aura.DefinitionId)
            && !aura.IsFaceDown && aura.AttachedTo == card.Id && AuraAttachment.HasLegalHost(state, aura)
            && MagicCardPool.StaticEffectsOf(state.Cards.GetDefinition(aura.Id)) is [InstillEnergyRecipe.AttackPermission]);

    private sealed record InstillHost(long Id, long Incarnation, int Owner);
    private sealed record InstillUse(long Ability, long Source, long Incarnation, int Owner, int Activator, int Turn,
        InstillHost? LastHost = null);

    // The receipt is also the once-per-turn mark. Countering/resolving the ability does not erase it;
    // changing controller does not change the permanent, but leaving and returning does (CR 602.5b/c).
    private readonly Dictionary<long, InstillUse> _instillUses = new();

    private ActionResult ValidateInstillActivation(MatchState state, CardInstance aura, ActivatedAbility ability,
        ActivateAbilityAction action)
    {
        if (!InstillEnergyRecipe.Matches(state.Cards.GetDefinition(aura.Id))
            || InstillEnergyRecipe.ActivationSource(ability) != aura.DefinitionId
            || action.Targets is not { Count: 0 } || action.StackTargets is not { Count: 0 } || action.PlayerTargets is not { Count: 0 }
            || action.ChosenModes is not { Count: 0 } || action.ChosenCostCards is not { Count: 0 })
            return ActionResult.Rejected("Instill Energy's untap ability has no targets or choices.");
        if (aura.Controller != action.Player || !state.IsActivePlayer(action.Player))
            return ActionResult.Rejected("Activate Instill Energy only during its controller's turn.");
        if (_instillUses.Values.Any(use => use.Source == aura.Id.Value && use.Incarnation == IncarnationOf(aura.Id)))
            return ActionResult.Rejected("This Instill Energy has already been activated this turn.");
        return ActionResult.AcceptedResult;
    }

    private void RecordInstillActivation(MatchState state, CardInstance source, AbilityResolution resolution) =>
        _instillUses.Add(resolution.Id.Value, new(resolution.Id.Value, source.Id.Value, IncarnationOf(source.Id),
            source.Owner.Value, resolution.Controller.Value, state.TurnNumber));

    // Called before zone-change attachment cleanup, and before owned cards leave the game together.
    private void RememberDepartingInstillHost(MatchState state, CardInstanceId source)
    {
        if (_instillUses.Count == 0 || state.Cards.TryGet(source) is not { } aura || !InstillEnergyRecipe.IsPrintingId(aura.DefinitionId)
            || aura.AttachedTo is not { } host || state.Cards.TryGet(host) is not { Zone.Kind: ZoneKind.Battlefield } creature) return;
        var use = _instillUses.Values.FirstOrDefault(item => item.Source == source.Value && item.Incarnation == IncarnationOf(source));
        if (use is not null) _instillUses[use.Ability] = use with { LastHost = new(host.Value, IncarnationOf(host), creature.Owner.Value) };
    }

    private void UntapInstillHost(EffectContext context)
    {
        var resolution = context.Resolution;
        var use = _instillUses[resolution.Id.Value];
        // CR 608.2h: read the original Aura's current attachment, or its last attachment if gone.
        // Neither the host at announcement nor the new incarnation of a returned card is a target.
        var host = context.State.Cards.TryGet(resolution.Source) is { Zone.Kind: ZoneKind.Battlefield } aura
            && IncarnationOf(aura.Id) == use.Incarnation ? aura.AttachedTo
            : use.LastHost is { } last && IncarnationOf(new(last.Id)) == last.Incarnation ? new CardInstanceId(last.Id) : (CardInstanceId?)null;
        if (host is { } id && context.State.Cards.TryGet(id) is { Zone.Kind: ZoneKind.Battlefield }) context.Runtime.Untap(id);
    }

    // Optional, versioned module state: games without an activation retain their old snapshot shape.
    private const string InstillUsePrefix = "magic.instill-energy.v1.use:";
    private const string InstillUseCount = "magic.instill-energy.v1.count";
    private static string InstillUseKey(InstillUse use) => InstillUsePrefix + JsonSerializer.Serialize(use);

    private void CaptureInstillUses(MatchState state, IDictionary<string, long> counters)
    {
        if (_instillUses.Count == 0) return;
        counters[InstillUseCount] = _instillUses.Count;
        foreach (var use in _instillUses.Values.OrderBy(use => use.Ability))
            counters[InstillUseKey(use)] = state.Stack.Any(entry => entry.Resolution.Id.Value == use.Ability) ? 1 : 0;
    }

    private static bool TryReadInstillUses(IReadOnlyDictionary<string, long> counters,
        out Dictionary<long, (InstillUse Use, bool Queued)> uses)
    {
        uses = new();
        var objects = new HashSet<(long, long)>();
        foreach (var (key, queued) in counters)
        {
            if (!key.StartsWith(InstillUsePrefix, StringComparison.Ordinal)) continue;
            InstillUse? use;
            try { use = JsonSerializer.Deserialize<InstillUse>(key[InstillUsePrefix.Length..]); }
            catch (JsonException) { return false; }
            if (use is null || use.Ability <= 0 || use.Ability >= counters.GetValueOrDefault(AbilityCounter)
                || use.Source <= 0 || use.Incarnation < 0 || use.Turn <= 0 || use.Owner < 0 || use.Activator < 0
                || use.LastHost is { } host && (host.Id <= 0 || host.Id == use.Source || host.Incarnation < 0 || host.Owner < 0)
                || queued is not (0 or 1) || key != InstillUseKey(use) || !objects.Add((use.Source, use.Incarnation))
                || !uses.TryAdd(use.Ability, (use, queued == 1))) return false;
        }
        return counters.TryGetValue(InstillUseCount, out var count) ? count == uses.Count && count > 0 : uses.Count == 0;
    }

    private void RestoreInstillUses(IReadOnlyDictionary<string, long> counters)
    {
        if (!TryReadInstillUses(counters, out var uses)) throw new ArgumentException("Invalid Instill Energy activation data.", nameof(counters));
        _instillUses.Clear();
        foreach (var (id, binding) in uses) _instillUses.Add(id, binding.Use);
    }

    private bool TryValidateInstillSnapshot(MatchSnapshot.SnapshotState state, out string? error)
    {
        error = "The Magic snapshot contains an invalid Instill Energy activation binding.";
        if (!TryReadInstillUses(state.ModuleCounters, out var uses)) return false;
        foreach (var (use, queued) in uses.Values)
        {
            if (use.Turn != state.TurnNumber || !IsSavedActivePlayer(state, use.Activator) || use.Source >= state.NextCardId
                || !state.Players.Any(p => p.Id == use.Owner) || !SavedTriggerSourcePlacementMatches(state, use.Source)) return false;
            var current = state.ModuleCounters.GetValueOrDefault(AuraIncarnationKey(new(use.Source)));
            var source = state.Cards.FirstOrDefault(c => c.Id == use.Source);
            if (use.Incarnation > current || (source is null ? !state.Players.Any(p => p.Id == use.Owner && p.HasLost)
                : !InstillEnergyRecipe.IsPrintingId(source.DefinitionId) || source.Owner.Value != use.Owner
                    || current == use.Incarnation && (source.Zone != ZoneId.Battlefield || use.LastHost is not null))) return false;
            if (use.LastHost is { } host)
            {
                var incarnation = state.ModuleCounters.GetValueOrDefault(AuraIncarnationKey(new(host.Id)));
                var physical = state.Cards.FirstOrDefault(c => c.Id == host.Id);
                if (host.Id >= state.NextCardId || host.Incarnation > incarnation || !SavedTriggerSourcePlacementMatches(state, host.Id)
                    || (physical is null ? incarnation == host.Incarnation && !state.Players.Any(p => p.Id == host.Owner && p.HasLost)
                        : physical.Owner.Value != host.Owner || incarnation == host.Incarnation && physical.Zone != ZoneId.Battlefield)) return false;
            }
            var entries = state.Stack.Where(entry => entry.Ability == use.Ability).Take(2).ToArray();
            if (queued ? entries is not [var entry] || entry.SourceCard != use.Source || entry.Controller.Value != use.Activator
                    || !IsValidCapturedTargetlessActivation(entry)
                    || InstillEnergyRecipe.ActivationSource(ParseCardAbility(entry.AbilityJson)) is not { } printing
                    || source is not null && source.DefinitionId != printing
                    || state.PendingPayments.Any(payment => payment.ResolutionId == use.Ability)
                : entries.Length != 0) return false;
        }
        foreach (var entry in state.Stack)
            if (InstillEnergyRecipe.IsActivation(ParseCardAbility(entry.AbilityJson))
                && (!uses.TryGetValue(entry.Ability, out var binding) || !binding.Queued)) return false;
        error = null;
        return true;
    }
}
