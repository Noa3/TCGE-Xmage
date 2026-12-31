// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using System.Text.Json;
using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

public sealed partial class MagicRules
{
    private bool TryValidateSpellRestrictions(MatchSnapshot.SnapshotState state, out string? error)
    {
        error = null;
        var fixedSweepSources = new HashSet<long>();
        var fixedSweepPaymentKeys = new HashSet<string>(StringComparer.Ordinal);
        var landDamageSources = new HashSet<long>();
        var landDamagePaymentKeys = new HashSet<string>(StringComparer.Ordinal);
        var lavaDamageSources = new HashSet<long>();
        var lavaDamagePaymentKeys = new HashSet<string>(StringComparer.Ordinal);
        var tacticalSources = new HashSet<long>();
        var tacticalPaymentKeys = new HashSet<string>(StringComparer.Ordinal);
        var goblinGatheringSources = new HashSet<long>();
        var goblinGatheringPaymentKeys = new HashSet<string>(StringComparer.Ordinal);
        var confrontSources = new HashSet<long>();
        var confrontPaymentKeys = new HashSet<string>(StringComparer.Ordinal);
        var flurrySources = new HashSet<long>();
        var flurryPaymentKeys = new HashSet<string>(StringComparer.Ordinal);
        var summerBloomSources = new HashSet<long>();
        var summerBloomPaymentKeys = new HashSet<string>(StringComparer.Ordinal);
        var exploreSources = new HashSet<long>();
        var explorePaymentKeys = new HashSet<string>(StringComparer.Ordinal);
        var explorePhaseKeys = new HashSet<string>(StringComparer.Ordinal);
        var counterUntapKeys = state.PendingDecisions.Where(question => IsCounterUntapQuestion(question.AbilityId))
            .Select(question => question.AbilityId!).ToHashSet(StringComparer.Ordinal);
        foreach (var entry in state.Stack)
        {
            var saved = state.Cards.FirstOrDefault(card => card.Id == entry.SourceCard);
            var source = saved is null ? null : _pool.Find(saved.DefinitionId);
            var ability = ParseCardAbility(entry.AbilityJson);
            var registeredSource = ability is not null && ability.Id.EndsWith(":spell", StringComparison.Ordinal)
                ? _pool.Find(ability.Id[..^6]) : null;
            if (LavaDamageRecipe.Knows(source?.Name) || LavaDamageRecipe.Knows(registeredSource?.Name))
            {
                var paymentKey = LavaDamagePaymentKey(entry.Id);
                if (source is not null && saved is { IsFaceDown: false } && saved.Controller == entry.Controller
                    && state.Players.Any(player => player.Id == saved.Owner.Value && !player.HasLost)
                    && state.Players.Any(player => player.Id == entry.Controller.Value && !player.HasLost)
                    && ability is not null && LavaDamageRecipe.Accept(_pool, source) && ReferenceEquals(_pool.SpellEntryOf(source.Id), ability)
                    && state.Cards.Count(card => card.Id == entry.SourceCard) == 1 && SavedPhysicalSpellPlacementMatches(state, saved)
                    && entry.Id > 0 && state.Stack.Count(item => item.Id == entry.Id) == 1
                    && state.Stack.Count(item => item.Ability == entry.Ability) == 1
                    && HasValidLavaDamageTargets(state, entry, ability)
                    && HasValidFixedSpellPayment(state, entry, source, paymentKey) && lavaDamageSources.Add(entry.SourceCard))
                {
                    lavaDamagePaymentKeys.Add(paymentKey);
                    continue;
                }
                return InvalidLavaDamageSnapshot(out error);
            }
            if (source?.Name == SpellRestrictionRecipe.TacticalAdvantage
                || registeredSource?.Name == SpellRestrictionRecipe.TacticalAdvantage)
            {
                var id = new AbilityInstanceId(entry.Ability);
                var paymentKey = TacticalAdvantagePaymentKey(entry.Id);
                if (source is not null && saved is { IsFaceDown: false } && saved.Controller == entry.Controller
                    && state.Players.Any(player => player.Id == saved.Owner.Value && !player.HasLost)
                    && state.Players.Any(player => player.Id == entry.Controller.Value && !player.HasLost)
                    && ability is not null && SpellRestrictionRecipe.IsTacticalAdvantageProgram(ability)
                    && SpellRestrictionRecipe.Accept(_pool, source) && ReferenceEquals(_pool.SpellEntryOf(source.Id), ability)
                    && HasUniqueSavedPhysicalSpell(state, entry, saved)
                    && HasSingleLockedCardTarget(entry, id, StackItemKind.Spell, requireSourceBinding: true, allowSuspension: false)
                    && state.ModuleCounters.ContainsKey(AuraTargetLockKey(id, 0))
                    && !state.ModuleCounters.ContainsKey(AuraTargetLockKey(id, 1))
                    && HasValidFixedSpellPayment(state, entry, source, paymentKey)
                    && tacticalSources.Add(entry.SourceCard))
                {
                    tacticalPaymentKeys.Add(paymentKey);
                    continue;
                }
                return InvalidTacticalAdvantageSnapshot(out error);
            }
            // Counter-source preflight validates these triggers and their source bindings.
            if (HangarbackWalkerRecipe.DeathSource(ability) is not null || ChasmSkulkerTriggers.DeathSource(ability) is not null || PrimordialHydraRecipe.UpkeepSource(ability) is not null
                || InfiniteHourglassRecipe.UpkeepSource(ability) is not null
                || ArmageddonClockRecipe.UpkeepSource(ability) is not null || ArmageddonClockRecipe.DrawSource(ability) is not null
                || HowlingMineRecipe.IsTrigger(ability)
                || ColoredUpkeepFor(ability) is not null
                || FungusaurRecipe.TriggerSource(ability) is not null
                || MagaRecipe.TriggerSource(ability) is not null
                || LifebloodHydraRecipe.DeathSource(ability) is not null || HydroidKrasisRecipe.CastSource(ability) is not null
                || VariableEntryCreatureFollowups.GoldveinSource(ability) is not null
                || DeathCounterDrawRecipe.DrawSource(ability) is not null) continue;
            if (VariableEntryCreatureFollowups.PterafractylSource(ability) is { } entrySource)
            {
                if (ability is TriggeredAbility trigger && _pool.Find(entrySource) is { } definition
                    && (saved is null ? state.Players.Any(player => player.HasLost) : saved.DefinitionId == entrySource)
                    && VariableEntryCreatureFollowups.SupportsPterafractyl(definition, trigger)
                    && HasValidPterafractylTrigger(state, entry)) continue;
                error = "The Magic snapshot contains an inconsistent Pterafractyl entry trigger.";
                return false;
            }
            if (VariableEntryCreatureActivations.DefinitionId(ability) is { } activationSource)
            {
                if (ability is not null && _pool.Find(activationSource) is { } program
                    && (saved is null ? state.Players.Any(player => player.HasLost) : saved.DefinitionId == activationSource)
                    && VariableEntryCreatureActivations.AcceptSource(_pool, program, ability)
                    && _pool.GetAbilities(program).Contains(ability, ReferenceEqualityComparer.Instance)
                    && HasValidVariableCreatureActivation(state, entry, ability)) continue;
                error = "The Magic snapshot contains an inconsistent creature activation.";
                return false;
            }
            if (FixedDamageSweepRecipe.Knows(source?.Name) || FixedDamageSweepRecipe.Knows(registeredSource?.Name))
            {
                var paymentKey = FixedDamageSweepPaymentKey(entry.Id);
                if (source is not null && saved is { IsFaceDown: false }
                    && saved.Controller == entry.Controller && entry.Kind == StackItemKind.Spell && ability is not null
                    && state.Players.Any(player => player.Id == saved.Owner.Value && !player.HasLost)
                    && state.Players.Any(player => player.Id == entry.Controller.Value && !player.HasLost)
                    && FixedDamageSweepRecipe.Accept(_pool, source) && ReferenceEquals(_pool.SpellEntryOf(source.Id), ability)
                    && HasUniqueSavedPhysicalSpell(state, entry, saved)
                    && HasValidFixedUntargetedSpellResolution(state, entry, source, paymentKey)
                    && fixedSweepSources.Add(entry.SourceCard))
                {
                    fixedSweepPaymentKeys.Add(paymentKey);
                    continue;
                }
                return InvalidFixedDamageSweepSnapshot(out error);
            }
            var isConfront = source?.Name == ConfrontTheAssaultRecipe.Name || registeredSource?.Name == ConfrontTheAssaultRecipe.Name;
            if (isConfront || source?.Name == GoblinGatheringRecipe.Name || registeredSource?.Name == GoblinGatheringRecipe.Name)
            {
                var paymentKey = isConfront ? ConfrontPaymentKey(entry.Id) : GoblinGatheringPaymentKey(entry.Id);
                var sources = isConfront ? confrontSources : goblinGatheringSources;
                if (source is not null && saved is { IsFaceDown: false }
                    && saved.Controller == entry.Controller && entry.Kind == StackItemKind.Spell && ability is not null
                    && state.Players.Any(player => player.Id == saved.Owner.Value && !player.HasLost)
                    && state.Players.Any(player => player.Id == entry.Controller.Value && !player.HasLost)
                    && (isConfront ? ConfrontTheAssaultRecipe.Accept(_pool, source) : GoblinGatheringRecipe.Accept(_pool, source))
                    && ReferenceEquals(_pool.SpellEntryOf(source.Id), ability)
                    && HasUniqueSavedPhysicalSpell(state, entry, saved)
                    && HasValidFixedUntargetedSpellResolution(state, entry, source, paymentKey)
                    && sources.Add(entry.SourceCard))
                {
                    (isConfront ? confrontPaymentKeys : goblinGatheringPaymentKeys).Add(paymentKey);
                    continue;
                }
                return isConfront ? InvalidConfrontSnapshot(out error) : InvalidGoblinGatheringSnapshot(out error);
            }
            if (source?.Name == FlurryOfWingsRecipe.Name || registeredSource?.Name == FlurryOfWingsRecipe.Name)
            {
                var paymentKey = FlurryPaymentKey(entry.Id);
                if (source is not null && saved is { IsFaceDown: false }
                    && saved.Controller == entry.Controller && entry.Kind == StackItemKind.Spell && ability is not null
                    && state.Players.Any(player => player.Id == saved.Owner.Value && !player.HasLost)
                    && state.Players.Any(player => player.Id == entry.Controller.Value && !player.HasLost)
                    && FlurryOfWingsRecipe.Accept(_pool, source) && ReferenceEquals(_pool.SpellEntryOf(source.Id), ability)
                    && HasUniqueSavedPhysicalSpell(state, entry, saved)
                    && HasValidFixedUntargetedSpellResolution(state, entry, source, paymentKey)
                    && flurrySources.Add(entry.SourceCard))
                {
                    flurryPaymentKeys.Add(paymentKey);
                    continue;
                }
                return InvalidFlurrySnapshot(out error);
            }
            if (AttackingCreatureBoostRecipe.Knows(source?.Name) || AttackingCreatureBoostRecipe.Knows(registeredSource?.Name))
            {
                if (source is not null && saved is { Zone.Kind: ZoneKind.Stack, IsFaceDown: false }
                    && saved.Controller == entry.Controller && entry.Kind == StackItemKind.Spell && ability is not null
                    && AttackingCreatureBoostRecipe.Accept(_pool, source) && ReferenceEquals(_pool.SpellEntryOf(source.Id), ability)
                    && HasValidFixedUntargetedSpellResolution(state, entry, source, AttackingCreatureBoostPaymentKey(entry.Id))) continue;
                error = "The Magic snapshot contains an inconsistent attacking-creature boost announcement.";
                return false;
            }
            if (SelfExtraTurnRecipe.Knows(source?.Name) || SelfExtraTurnRecipe.Knows(registeredSource?.Name))
            {
                if (source is not null && saved is { Zone.Kind: ZoneKind.Stack, IsFaceDown: false }
                    && saved.Controller == entry.Controller && entry.Kind == StackItemKind.Spell && ability is not null
                    && SelfExtraTurnRecipe.Accept(_pool, source) && ReferenceEquals(_pool.SpellEntryOf(source.Id), ability)
                    && HasValidFixedUntargetedSpellResolution(state, entry, source, ExtraTurnPaymentKey(entry.Id))) continue;
                error = "The Magic snapshot contains an inconsistent extra-turn spell announcement.";
                return false;
            }
            if (source?.Name == SummerBloomRecipe.Name || registeredSource?.Name == SummerBloomRecipe.Name)
            {
                var paymentKey = SummerBloomPaymentKey(entry.Id);
                if (source is not null && saved is { IsFaceDown: false } && saved.Controller == entry.Controller
                    && entry.Kind == StackItemKind.Spell && ability is not null && SummerBloomRecipe.Accept(_pool, source)
                    && ReferenceEquals(_pool.SpellEntryOf(source.Id), ability) && HasUniqueSavedPhysicalSpell(state, entry, saved)
                    && state.Players.Any(player => player.Id == saved.Owner.Value && !player.HasLost)
                    && state.Players.Any(player => player.Id == entry.Controller.Value && !player.HasLost)
                    && HasValidFixedUntargetedSpellResolution(state, entry, source, paymentKey)
                    && summerBloomSources.Add(entry.SourceCard))
                {
                    summerBloomPaymentKeys.Add(paymentKey);
                    continue;
                }
                return InvalidSummerBloomSnapshot(out error);
            }
            if (source?.Name == ExploreSpellRecipe.Name || registeredSource?.Name == ExploreSpellRecipe.Name)
            {
                if (ValidExploreSpellSnapshot(state, entry, saved, source, ability) && exploreSources.Add(entry.SourceCard))
                {
                    explorePaymentKeys.Add(ExploreSpellPaymentKey(entry.Id));
                    explorePhaseKeys.Add(ExploreSpellPhaseKey(entry.Ability));
                    continue;
                }
                return InvalidExploreSpellSnapshot(out error);
            }
            if (ControlledLandCountDamageRecipe.Knows(source?.Name) || ControlledLandCountDamageRecipe.Knows(registeredSource?.Name))
            {
                var id = new AbilityInstanceId(entry.Ability);
                var paymentKey = ControlledLandCountDamagePaymentKey(entry.Id);
                if (source is not null && saved is { IsFaceDown: false }
                    && saved.Controller == entry.Controller && ability is not null
                    && ControlledLandCountDamageRecipe.Accept(_pool, source) && ReferenceEquals(_pool.SpellEntryOf(source.Id), ability)
                    && HasUniqueSavedPhysicalSpell(state, entry, saved)
                    && HasSingleLockedCardTarget(entry, id, StackItemKind.Spell, requireSourceBinding: true, allowSuspension: false)
                    && state.ModuleCounters.ContainsKey(AuraTargetLockKey(id, 0))
                    && !state.ModuleCounters.ContainsKey(AuraTargetLockKey(id, 1))
                    && HasValidFixedSpellPayment(state, entry, source, paymentKey)
                    && landDamageSources.Add(entry.SourceCard))
                {
                    landDamagePaymentKeys.Add(paymentKey);
                    continue;
                }
                return InvalidControlledLandCountDamageSnapshot(out error);
            }
            var xCreature = VariableEntryCreatureRecipe.Knows(source?.Name) || VariableEntryCreatureRecipe.Knows(registeredSource?.Name);
            if (xCreature || VariableDamageSpellRecipe.Knows(source?.Name) || VariableDamageSpellRecipe.Knows(registeredSource?.Name))
            {
                if (source is not null && saved is { Zone.Kind: ZoneKind.Stack, IsFaceDown: false }
                    && saved.Controller == entry.Controller && (xCreature
                        ? VariableEntryCreatureRecipe.Accept(_pool, source) : VariableDamageSpellRecipe.Accept(_pool, source))
                    && ReferenceEquals(_pool.SpellEntryOf(source.Id), ability)
                    && HasValidVariableSpellResolution(state, entry, source, ability, xCreature)) continue;
                error = xCreature ? "The Magic snapshot contains an inconsistent X creature spell announcement."
                    : "The Magic snapshot contains an inconsistent X damage spell announcement.";
                return false;
            }
            if (ArtifactReanimationRecipe.Knows(source?.Name) || ArtifactReanimationRecipe.Knows(registeredSource?.Name))
            {
                if (source is not null && saved is { Zone.Kind: ZoneKind.Stack, IsFaceDown: false }
                    && saved.Controller == entry.Controller && entry.Kind == StackItemKind.Spell && ability is not null
                    && ArtifactReanimationRecipe.Accept(_pool, source) && ReferenceEquals(_pool.SpellEntryOf(source.Id), ability)
                    && HasValidArtifactReanimationResolution(state, entry, source, ability))
                    continue;
                error = "The Magic snapshot contains an inconsistent artifact reanimation spell announcement.";
                return false;
            }
            // These preflights bind suspended virtual resolutions whose source left.
            if (saved is null && SpellRestrictionRecipe.RestrictedCounterTaxOf(ability) is not null) continue;
            if (saved is null && CounterDestinationOf(ability) is not null) continue;
            var sacrificeDamage = source is not null && AdditionalSacrificeDamageRecipe.Knows(source.Name);
            if (!sacrificeDamage && !(source is not null && (SpellRestrictionRecipe.Knows(source.Name) || RemovalTokenSpellRecipe.Knows(source.Name)))
                && !(registeredSource is not null && (SpellRestrictionRecipe.IsRegisteredProgram(registeredSource, ability)
                    || RemovalTokenSpellRecipe.IsRegisteredProgram(registeredSource, ability)
                    || AdditionalSacrificeDamageRecipe.Supports(registeredSource, ability))))
                continue;

            if (entry.Kind == StackItemKind.Spell
                && saved is { Zone.Kind: ZoneKind.Stack, IsFaceDown: false }
                && source is not null && ability is not null
                && (SpellRestrictionRecipe.Accept(_pool, source) || RemovalTokenSpellRecipe.Accept(_pool, source)
                    || sacrificeDamage && saved.Controller == entry.Controller && AdditionalSacrificeDamageRecipe.Accept(_pool, source))
                && (!entry.Countered || !SpellRestrictionRecipe.IsUncounterableProgram(source, ability))
                && ReferenceEquals(_pool.SpellEntryOf(source.Id), ability)
                && HasValidRestrictedSpellResolution(state, entry, ability,
                    requireTargetLock: sacrificeDamage || SpellRestrictionRecipe.RequiresTargetLock(ability)))
            {
                if (SpellRestrictionRecipe.CounterUntapOf(ability) is { } untap) counterUntapKeys.Remove(untap.Key(entry.Ability));
                continue;
            }

            error = "The Magic snapshot contains an inconsistent restricted spell.";
            return false;
        }
        if (counterUntapKeys.Count != 0)
        {
            error = "The Magic snapshot contains an unbound counterspell untap choice.";
            return false;
        }
        if (!TryReadSpellPaymentCounters(state.ModuleCounters, out var spells, out error)) return false;
        var physicalStack = state.Zones.Where(zone => zone.Kind == ZoneKind.Stack).SelectMany(zone => zone.Order).ToHashSet();
        var payingSources = spells.Values.Select(spell => spell.Card.Value).ToHashSet();
        if (HasOrphanedSavedSpell(state, physicalStack, payingSources, lavaDamageSources, lavaDamagePaymentKeys,
                LavaDamagePaymentPrefix, LavaDamageRecipe.Knows))
            return InvalidLavaDamageSnapshot(out error);
        if (HasOrphanedSavedSpell(state, physicalStack, payingSources, fixedSweepSources, fixedSweepPaymentKeys,
                FixedDamageSweepPaymentPrefix, FixedDamageSweepRecipe.Knows))
            return InvalidFixedDamageSweepSnapshot(out error);
        if (HasOrphanedSavedSpell(state, physicalStack, payingSources, landDamageSources, landDamagePaymentKeys,
                ControlledLandCountDamagePaymentPrefix, ControlledLandCountDamageRecipe.Knows))
            return InvalidControlledLandCountDamageSnapshot(out error);
        if (HasOrphanedSavedSpell(state, physicalStack, payingSources, tacticalSources, tacticalPaymentKeys,
                TacticalAdvantagePaymentPrefix, name => name == SpellRestrictionRecipe.TacticalAdvantage))
            return InvalidTacticalAdvantageSnapshot(out error);
        if (HasOrphanedSavedSpell(state, physicalStack, payingSources, goblinGatheringSources, goblinGatheringPaymentKeys,
                GoblinGatheringPaymentPrefix, name => name == GoblinGatheringRecipe.Name))
            return InvalidGoblinGatheringSnapshot(out error);
        if (HasOrphanedSavedSpell(state, physicalStack, payingSources, confrontSources, confrontPaymentKeys,
                ConfrontPaymentPrefix, name => name == ConfrontTheAssaultRecipe.Name))
            return InvalidConfrontSnapshot(out error);
        if (HasOrphanedSavedSpell(state, physicalStack, payingSources, flurrySources, flurryPaymentKeys,
                FlurryPaymentPrefix, name => name == FlurryOfWingsRecipe.Name))
            return InvalidFlurrySnapshot(out error);
        if (HasOrphanedSavedSpell(state, physicalStack, payingSources, summerBloomSources, summerBloomPaymentKeys,
                SummerBloomPaymentPrefix, name => name == SummerBloomRecipe.Name))
            return InvalidSummerBloomSnapshot(out error);
        if (HasOrphanedSavedSpell(state, physicalStack, payingSources, exploreSources, explorePaymentKeys,
                ExploreSpellPaymentPrefix, name => name == ExploreSpellRecipe.Name)
            || state.ModuleCounters.Keys.Any(key => key.StartsWith(ExploreSpellPhasePrefix, StringComparison.Ordinal)
                && !explorePhaseKeys.Contains(key))) return InvalidExploreSpellSnapshot(out error);
        return true;
    }

    // Validate the reverse links too: no physical source or payment may outlive its logical stack entry.
    private bool HasOrphanedSavedSpell(MatchSnapshot.SnapshotState state, HashSet<long> physicalStack, HashSet<long> payingSources,
        HashSet<long> sources, HashSet<string> paymentKeys, string paymentPrefix, Func<string?, bool> knows)
        => state.Cards.Any(card => !sources.Contains(card.Id)
            && (card.Zone.Kind == ZoneKind.Stack || physicalStack.Contains(card.Id) || payingSources.Contains(card.Id))
            && knows(_pool.Find(card.DefinitionId)?.Name))
        || state.ModuleCounters.Keys.Any(key => key.StartsWith(paymentPrefix, StringComparison.Ordinal) && !paymentKeys.Contains(key));

    private static bool InvalidSummerBloomSnapshot(out string? error)
    {
        error = "The Magic snapshot contains an inconsistent Summer Bloom announcement.";
        return false;
    }

    private static bool InvalidExploreSpellSnapshot(out string? error)
    {
        error = "The Magic snapshot contains an inconsistent Explore announcement or draw continuation.";
        return false;
    }

    private static bool InvalidFixedDamageSweepSnapshot(out string? error)
    {
        error = "The Magic snapshot contains an inconsistent fixed damage sweep announcement.";
        return false;
    }

    private static bool InvalidControlledLandCountDamageSnapshot(out string? error)
    {
        error = "The Magic snapshot contains an inconsistent land-count damage spell announcement.";
        return false;
    }

    private static bool InvalidLavaDamageSnapshot(out string? error)
    {
        error = "The Magic snapshot contains an inconsistent Lava Axe or Lava Spike target or payment binding.";
        return false;
    }

    private static bool InvalidTacticalAdvantageSnapshot(out string? error)
    {
        error = "The Magic snapshot contains an inconsistent Tactical Advantage announcement.";
        return false;
    }

    private static bool InvalidGoblinGatheringSnapshot(out string? error)
    {
        error = "The Magic snapshot contains an inconsistent Goblin Gathering announcement.";
        return false;
    }

    private static bool InvalidConfrontSnapshot(out string? error)
    {
        error = "The Magic snapshot contains an inconsistent Confront the Assault announcement.";
        return false;
    }

    private static bool InvalidFlurrySnapshot(out string? error)
    {
        error = "The Magic snapshot contains an inconsistent Flurry of Wings announcement.";
        return false;
    }

    private static bool HasValidLavaDamageTargets(MatchSnapshot.SnapshotState state, MatchSnapshot.SnapshotStackEntry entry, ICardAbility ability)
    {
        try
        {
            var resolution = ResolutionSerializer.DeserializeResolution(entry.ResolutionJson, JsonSerializerOptions.Default);
            if (entry.Kind != StackItemKind.Spell
                || resolution is not { Id.Value: > 0, Source.Value: > 0, SuspendedDecisionId: null, ChosenModes.Count: 0 }
                || resolution.Id.Value != entry.Ability || resolution.Source.Value != entry.SourceCard || resolution.Controller != entry.Controller
                || !SpellRestrictionRecipe.HasPrintedTargets(ability, resolution.Targets, resolution.StackTargets, resolution.PlayerTargets))
                return false;

            var hasLock = state.ModuleCounters.ContainsKey(AuraTargetLockKey(resolution.Id, 0));
            // Check shape, not current legality: a returned or departed target must restore and fizzle normally.
            return !state.ModuleCounters.ContainsKey(AuraTargetLockKey(resolution.Id, 1))
                && (resolution.Targets is [var card] ? hasLock && card.IsValid && card.Value < state.NextCardId
                    : !hasLock && state.Players.Any(player => player.Id == resolution.PlayerTargets[0].Value));
        }
        catch (JsonException) { return false; }
    }

    // Keep the original serialized key for Lava Axe saves; both spells share the binding format.
    private const string LavaDamagePaymentPrefix = "magic.lava-axe-payment:";

    private static string LavaDamagePaymentKey(long entry) => FormattableString.Invariant($"{LavaDamagePaymentPrefix}{entry}");

    private void CaptureLavaDamagePayments(MatchState state, IDictionary<string, long> counters)
    {
        foreach (var entry in state.Stack.Where(entry => LavaDamageRecipe.IsProgram(entry.Resolution.Ability)))
            CaptureFixedSpellPayment(entry, counters, LavaDamagePaymentKey(entry.Id.Value));
    }

    private const string TacticalAdvantagePaymentPrefix = "magic.tactical-advantage-payment:";

    private static string TacticalAdvantagePaymentKey(long entry) =>
        FormattableString.Invariant($"{TacticalAdvantagePaymentPrefix}{entry}");

    private void CaptureTacticalAdvantagePayments(MatchState state, IDictionary<string, long> counters)
    {
        foreach (var entry in state.Stack.Where(entry => SpellRestrictionRecipe.IsTacticalAdvantageProgram(entry.Resolution.Ability)))
            CaptureFixedSpellPayment(entry, counters, TacticalAdvantagePaymentKey(entry.Id.Value));
    }

    private const string GoblinGatheringPaymentPrefix = "magic.goblin-gathering-payment:";
    private const string ConfrontPaymentPrefix = "magic.confront-the-assault-payment:";
    private const string FlurryPaymentPrefix = "magic.flurry-of-wings-payment:";

    private static string GoblinGatheringPaymentKey(long entry) =>
        FormattableString.Invariant($"{GoblinGatheringPaymentPrefix}{entry}");

    private static string ConfrontPaymentKey(long entry) =>
        FormattableString.Invariant($"{ConfrontPaymentPrefix}{entry}");

    private static string FlurryPaymentKey(long entry) =>
        FormattableString.Invariant($"{FlurryPaymentPrefix}{entry}");

    private void CaptureTokenSpellPayments(MatchState state, IDictionary<string, long> counters)
    {
        foreach (var entry in state.Stack)
        {
            if (GoblinGatheringRecipe.IsProgram(entry.Resolution.Ability))
                CaptureFixedSpellPayment(entry, counters, GoblinGatheringPaymentKey(entry.Id.Value));
            else if (ConfrontTheAssaultRecipe.IsProgram(entry.Resolution.Ability))
                CaptureFixedSpellPayment(entry, counters, ConfrontPaymentKey(entry.Id.Value));
            else if (FlurryOfWingsRecipe.IsProgram(entry.Resolution.Ability))
                CaptureFixedSpellPayment(entry, counters, FlurryPaymentKey(entry.Id.Value));
        }
    }

    private const string FixedDamageSweepPaymentPrefix = "magic.fixed-damage-sweep-payment:";

    private static string FixedDamageSweepPaymentKey(long entry) =>
        FormattableString.Invariant($"{FixedDamageSweepPaymentPrefix}{entry}");

    private static string AttackingCreatureBoostPaymentKey(long entry) =>
        FormattableString.Invariant($"magic.attacking-creature-boost-payment:{entry}");

    private const string ControlledLandCountDamagePaymentPrefix = "magic.land-count-damage-payment:";

    private static string ControlledLandCountDamagePaymentKey(long entry) =>
        FormattableString.Invariant($"{ControlledLandCountDamagePaymentPrefix}{entry}");

    private static bool HasUniqueSavedPhysicalSpell(MatchSnapshot.SnapshotState state,
        MatchSnapshot.SnapshotStackEntry entry, MatchSnapshot.SnapshotCard card)
        => state.Cards.Count(candidate => candidate.Id == entry.SourceCard) == 1
        && SavedPhysicalSpellPlacementMatches(state, card)
        && entry.Id > 0 && state.Stack.Count(item => item.Id == entry.Id) == 1
        && state.Stack.Count(item => item.Ability == entry.Ability) == 1;

    private static bool SavedPhysicalSpellPlacementMatches(MatchSnapshot.SnapshotState state, MatchSnapshot.SnapshotCard card)
    {
        // The card record and the ordered zones are hydrated independently during restore.
        return card.Zone == ZoneId.Stack
            && state.Zones.Where(zone => zone is { Kind: ZoneKind.Stack, Owner: null, Slot: 0 }).ToArray() is [var stack]
            && stack.Order.Count(id => id == card.Id) == 1
            && !state.Zones.Any(zone => !ReferenceEquals(zone, stack) && zone.Order.Contains(card.Id));
    }

    private void CaptureControlledLandCountDamagePayments(MatchState state, IDictionary<string, long> counters)
    {
        foreach (var entry in state.Stack.Where(entry => ControlledLandCountDamageRecipe.IsProgram(entry.Resolution.Ability)))
            CaptureFixedSpellPayment(entry, counters, ControlledLandCountDamagePaymentKey(entry.Id.Value));
    }

    private void CaptureAttackingCreatureBoostPayments(MatchState state, IDictionary<string, long> counters)
    {
        foreach (var entry in state.Stack.Where(entry => AttackingCreatureBoostRecipe.IsProgram(entry.Resolution.Ability)))
            CaptureFixedSpellPayment(entry, counters, AttackingCreatureBoostPaymentKey(entry.Id.Value));
    }

    private void CaptureFixedDamageSweepPayments(MatchState state, IDictionary<string, long> counters)
    {
        // Only the cards this recipe owns carry its payment key; other programs reuse the instruction under their own validation.
        foreach (var entry in state.Stack.Where(entry => entry.Resolution.Ability.Effects is [FixedDamageSweepInstruction]
                     && state.Cards.TryGet(entry.SourceCard) is { } source && FixedDamageSweepRecipe.Knows(state.Cards.GetDefinition(source.Id).Name)))
            CaptureFixedSpellPayment(entry, counters, FixedDamageSweepPaymentKey(entry.Id.Value));
    }

    private void CaptureFixedSpellPayment(StackEntry entry, IDictionary<string, long> counters, string key)
    {
        // A paid spell has an explicit zero; absent payment rows cannot silently imply payment.
        var questions = _unpaidSpells.Where(pair => pair.Value.Entry == entry.Id).Select(pair => pair.Key.Value).ToArray();
        counters[key] = questions.Length == 0 ? 0 : questions is [var question] ? question : -1;
    }

    private bool HasValidFixedUntargetedSpellResolution(MatchSnapshot.SnapshotState state,
        MatchSnapshot.SnapshotStackEntry entry, CardDefinition source, string paymentKey, long? suspendedDecision = null)
    {
        try
        {
            var r = ResolutionSerializer.DeserializeResolution(entry.ResolutionJson, JsonSerializerOptions.Default);
            return r is { Id.Value: > 0, Source.Value: > 0, ChosenModes.Count: 0 } && r.SuspendedDecisionId == suspendedDecision
                && r.Id.Value == entry.Ability && r.Source.Value == entry.SourceCard && r.Controller == entry.Controller
                && VariableEntryCreatureRecipe.HasNoTargets(r.Targets, r.StackTargets, r.PlayerTargets)
                && HasValidFixedSpellPayment(state, entry, source, paymentKey);
        }
        catch (JsonException) { return false; }
    }

    private bool HasValidFixedSpellPayment(MatchSnapshot.SnapshotState state,
        MatchSnapshot.SnapshotStackEntry entry, CardDefinition source, string key, int? lockedGeneric = null)
    {
        if (!state.ModuleCounters.TryGetValue(key, out var question) || question < 0
            || !TryReadSpellPaymentCounters(state.ModuleCounters, out var spells, out _)) return false;

        var bindings = spells.Where(pair => pair.Value.Entry.Value == entry.Id || pair.Value.Card.Value == entry.SourceCard
            || pair.Key.Value == question).ToArray();
        var payments = state.PendingPayments.Where(payment => payment.ResolutionId == entry.Ability || payment.DecisionId == question).ToArray();
        if (question == 0) return lockedGeneric is null or -1 && bindings.Length == 0 && payments.Length == 0;
        if (bindings is not [var bound] || payments is not [var payment]) return false;
        var printed = _pool.GetManaCost(source);
        var cost = FlurryOfWingsRecipe.InPrintedPaymentOrder(source, bound.Value.Cost);
        return question < state.NextDecisionId && !entry.Countered && ReferenceEquals(entry, state.Stack.LastOrDefault())
            && bound.Key.Value == question
            && bound.Value is { DiscardCard: null, SacrificeCard: null } && bound.Value.Entry.Value == entry.Id
            && bound.Value.Card.Value == entry.SourceCard && bound.Value.Payer == entry.Controller
            && bound.Value.Origin == ZoneId.Of(ZoneKind.Hand, entry.Controller)
            // Generic reductions are locked when the spell was announced; the printed symbols cannot change.
            && (lockedGeneric is { } generic ? cost.Value == generic : cost.Value <= printed.Value)
            && cost.Colors.SequenceEqual(printed.Colors)
            && payment.ResolutionId == entry.Ability && payment.DecisionId == question && payment.Player == entry.Controller.Value
            && payment.Amount == cost.TotalRequired && payment.Description == $"Pay {cost.Describe()} for {source.Name}"
            && state.PendingDecisions.Where(decision => decision.Id == question).ToArray() is [var request]
            && request.Player == entry.Controller && request.Prompt == payment.Description
            && HasValidFixedSpellPaymentOptions(state, request, cost);
    }

    private static bool HasValidFixedSpellPaymentOptions(MatchSnapshot.SnapshotState state,
        MatchSnapshot.SnapshotDecision request, MagicMana.ManaCost cost, string? abilityId = null)
    {
        if (request.AbilityId != abilityId || request is not { Kind: nameof(DecisionKind.PayMana), MinSelections: 1, MaxSelections: 1,
                RequiresOrdering: false, MoveToZone: null, TapOnArrival: false, OptionsJson: not null }
            || state.PaymentAnswers.Any(answer => answer.DecisionId == request.Id)
            || state.Players.Where(player => player.Id == request.Player.Value && !player.HasLost).ToArray()
                is not [{ Resources: { } resources } savedPayer]) return false;

        var projected = new MatchState();
        var payer = projected.RegisterPlayer(request.Player, savedPayer.DisplayName, savedPayer.StartingLife);
        foreach (var color in SpellPaymentManaTypes)
        {
            var key = color.ResourceKey();
            var amount = resources.GetValueOrDefault(key);
            if (amount < 0) return false;
            payer.Resources.Set(key, amount);
        }
        var payments = MagicMana.PaymentOptions(projected, request.Player, cost);
        // Mana abilities can leave the caster temporarily unable to pay; declining is still legal.
        try
        {
            return JsonSerializer.Deserialize<DecisionOption[]>(request.OptionsJson) is { } choices
                && choices.SequenceEqual(MagicPayment.Options(payments));
        }
        catch (JsonException) { return false; }
    }

    private static bool HasValidVariableCreatureActivation(MatchSnapshot.SnapshotState state, MatchSnapshot.SnapshotStackEntry entry,
        ICardAbility ability)
    {
        try
        {
            var r = ResolutionSerializer.DeserializeResolution(entry.ResolutionJson, JsonSerializerOptions.Default);
            return entry.Kind == StackItemKind.ActivatedAbility && r is { Id.Value: > 0, Source.Value: > 0, SuspendedDecisionId: null }
                && r.Id.Value == entry.Ability && r.Source.Value == entry.SourceCard && r.Controller == entry.Controller
                && state.Players.Any(player => player.Id == entry.Controller.Value && !player.HasLost)
                && VariableEntryCreatureActivations.HasPrintedChoices(ability, r.Targets, r.StackTargets, r.PlayerTargets, r.ChosenModes)
                && (r.Targets.Count == 1) == state.ModuleCounters.ContainsKey(AuraTargetLockKey(r.Id, 0))
                && !state.ModuleCounters.ContainsKey(AuraTargetLockKey(r.Id, 1));
        }
        catch (JsonException) { return false; }
    }

    private static bool HasValidPterafractylTrigger(MatchSnapshot.SnapshotState state, MatchSnapshot.SnapshotStackEntry entry)
    {
        try
        {
            var resolution = ResolutionSerializer.DeserializeResolution(entry.ResolutionJson, JsonSerializerOptions.Default);
            return entry.Kind == StackItemKind.TriggeredAbility && !state.PendingPayments.Any(payment => payment.ResolutionId == entry.Ability)
                && resolution is { Id.Value: > 0, Source.Value: > 0, SuspendedDecisionId: null, ChosenModes.Count: 0 }
                && resolution.Id.Value == entry.Ability && resolution.Source.Value == entry.SourceCard && resolution.Controller == entry.Controller
                && VariableEntryCreatureRecipe.HasNoTargets(resolution.Targets, resolution.StackTargets, resolution.PlayerTargets);
        }
        catch (JsonException) { return false; }
    }

    private bool HasValidVariableSpellResolution(MatchSnapshot.SnapshotState state, MatchSnapshot.SnapshotStackEntry entry,
        CardDefinition source, ICardAbility? ability, bool xCreature)
    {
        try
        {
            var r = ResolutionSerializer.DeserializeResolution(entry.ResolutionJson, JsonSerializerOptions.Default);
            if (entry.Kind != StackItemKind.Spell || r is not { Id.Value: > 0, Source.Value: > 0, SuspendedDecisionId: null }
                || r.Id.Value != entry.Ability || r.Source.Value != entry.SourceCard || r.Controller != entry.Controller
                || !XValue.TryRead(r.ChosenModes, out var x) || entry.Description != XValue.StackLabel(source.Name, x)
                || entry.Countered && (xCreature ? VariableEntryCreatureRecipe.PreventsCounter(source, ability)
                    : VariableDamageSpellRecipe.PreventsCounter(source, ability, r.ChosenModes))
                || !(xCreature ? VariableEntryCreatureRecipe.HasNoTargets(r.Targets, r.StackTargets, r.PlayerTargets)
                    : VariableDamageSpellRecipe.HasPrintedTargets(source, r.Targets, r.StackTargets, r.PlayerTargets))
                || r.Targets.Count == 1 && (!state.ModuleCounters.ContainsKey(AuraTargetLockKey(r.Id, 0))
                    || state.ModuleCounters.ContainsKey(AuraTargetLockKey(r.Id, 1)))) return false;

            if (!TryReadSpellPaymentCounters(state.ModuleCounters, out var spells, out _)) return false;
            var pending = spells.Where(pair => pair.Value.Entry.Value == entry.Id || pair.Value.Card == r.Source).ToArray();
            var payments = state.PendingPayments.Where(payment => payment.ResolutionId == entry.Ability).ToArray();
            if (pending.Length == 0) return payments.Length == 0;
            return pending is [var bound] && payments is [var payment] && !entry.Countered
                && bound.Value.Entry.Value == entry.Id && bound.Value.Card == r.Source && bound.Value.Payer == entry.Controller
                && bound.Value.Cost.Colors.SequenceEqual(_pool.GetManaCost(source).Colors.Order()) && payment.DecisionId == bound.Key.Value
                && payment.Player == entry.Controller.Value && payment.Amount == bound.Value.Cost.TotalRequired
                && payment.Description == $"Pay {bound.Value.Cost.Describe()} for {source.Name}";
        }
        catch (JsonException) { return false; }
    }

    private bool HasValidRestrictedSpellResolution(MatchSnapshot.SnapshotState state,
        MatchSnapshot.SnapshotStackEntry entry, ICardAbility ability, bool requireTargetLock)
    {
        try
        {
            var resolution = ResolutionSerializer.DeserializeResolution(entry.ResolutionJson, JsonSerializerOptions.Default);
            var scry = SpellRestrictionRecipe.CounterScryCount(ability);
            return resolution is { Id.Value: > 0, Source.Value: > 0, ChosenModes.Count: 0 }
                && resolution.Id.Value == entry.Ability && resolution.Source.Value == entry.SourceCard && resolution.Controller == entry.Controller
                && SpellRestrictionRecipe.HasPrintedTargets(ability, resolution.Targets, resolution.StackTargets, resolution.PlayerTargets)
                && (ability.Effects is not [SleepEffect] || resolution.SuspendedDecisionId is null
                    && state.Players.Any(player => player.Id == resolution.PlayerTargets[0].Value))
                && (!IsTargetedMassDestructionProgram(ability) || HasValidTargetedMassDestructionPhase(state, resolution))
                && (scry == 0 || HasValidCounterScryContinuation(state, entry, ability, resolution, scry))
                && (SpellRestrictionRecipe.CounterUntapOf(ability) is not { } untap
                    || HasValidCounterUntapContinuation(state, entry, ability, resolution, untap))
                // The lock identifies the original object; a departed target may still be restored as illegal.
                && (!requireTargetLock || (resolution.Targets.Count == 1) == state.ModuleCounters.ContainsKey(AuraTargetLockKey(resolution.Id, 0))
                    && !state.ModuleCounters.ContainsKey(AuraTargetLockKey(resolution.Id, 1)));
        }
        catch (JsonException) { return false; }
    }

    private bool HasValidCounterScryContinuation(MatchSnapshot.SnapshotState state, MatchSnapshot.SnapshotStackEntry entry,
        ICardAbility ability, ResolutionSerializer.PlainResolution resolution, int count)
    {
        if (resolution.StackTargets is not [{ Value: > 0 } target] || target.Value == entry.Id
            || resolution.Log is null || state.Cards.Where(card => card.Id == entry.SourceCard).ToArray() is not [{ IsFaceDown: false } source]
            || source.Controller != entry.Controller || !HasUniqueSavedPhysicalSpell(state, entry, source)) return false;
        var key = $"magic.scry-{(count == 1 ? "one" : "two")}:{entry.Ability}";
        var decisions = state.PendingDecisions.Where(question => question.AbilityId == key).ToArray();
        if (resolution.SuspendedDecisionId is not { } decision)
            // This recipe never logs an effect while queued. The saved log also distinguishes a
            // stripped continuation from a cast that has not performed either instruction yet.
            return decisions.Length == 0 && resolution.Log.Count == 0;

        if (entry.Countered || !ReferenceEquals(entry, state.Stack.LastOrDefault()) || decision <= 0 || decision >= state.NextDecisionId
            || resolution.Log.LastOrDefault() != $"{entry.Controller} scries {count}."
            || !state.Players.Any(player => player.Id == entry.Controller.Value && !player.HasLost)
            || state.PendingDecisions.Count != 1 || decisions is not [var question] || question.Id != decision
            || question.Player != entry.Controller || question.Kind != nameof(DecisionKind.ChooseOne)
            || question.MinSelections != 1 || question.MaxSelections != 1 || question.RequiresOrdering
            || question.MoveToZone is not null || question.TapOnArrival || question.OptionsJson is null
            || state.PendingPayments.Count != 0 || !HasValidSurvivingCounterTarget(state, target, ability, entry.Controller)) return false;

        var library = ZoneId.Of(ZoneKind.Library, question.Player);
        if (state.Zones.Where(zone => zone.Kind == library.Kind && zone.Owner == library.Owner && zone.Slot == library.Slot)
            .ToArray() is not [var zone]) return false;
        var looked = new List<CardInstanceId>(count);
        var names = new List<string>(count);
        var cards = state.Cards.ToLookup(card => card.Id);
        foreach (var id in zone.Order)
        {
            if (cards[id].ToArray() is not [var card] || card.Zone != library || card.Owner != question.Player) return false;
            if (count == 1 && card.IsToken) continue;
            if (card.IsToken || _pool.Find(card.DefinitionId) is not { } definition) return false;
            looked.Add(new CardInstanceId(id));
            names.Add(definition.Name);
            if (looked.Count == count) break;
        }
        if (looked.Count == 0 || looked.Distinct().Count() != looked.Count) return false;
        return question.Prompt == (count == 1 ? "Scry 1: " + names[0] : "Scry 2: " + ScryTwoEffect.FormatCards(names))
            && JsonSerializer.Deserialize<DecisionOption[]>(question.OptionsJson) is { } options
            && options.SequenceEqual(count == 1 ? ScryOneEffect.Options(looked[0]) : ScryTwoEffect.Options(looked.ToArray()));
    }

    private bool HasValidSurvivingCounterTarget(MatchSnapshot.SnapshotState state, StackItemId target, ICardAbility counter, PlayerId caster)
    {
        var matches = state.Stack.Where(item => item.Id == target.Value).ToArray();
        if (matches.Length == 0) return true;
        // A legal target remains on the stack only if the first instruction could not counter it.
        if (matches is not [{ Kind: StackItemKind.Spell, Countered: false } spell]
            || state.Cards.Where(card => card.Id == spell.SourceCard).ToArray() is not [{ IsFaceDown: false } source]
            || !HasUniqueSavedPhysicalSpell(state, spell, source)
            || ParseCardAbility(spell.AbilityJson) is not { } ability
            || ResolutionSerializer.DeserializeResolution(spell.ResolutionJson, JsonSerializerOptions.Default) is not { } saved
            || saved.Source.Value != spell.SourceCard || saved.Id.Value != spell.Ability || saved.Controller != spell.Controller
            || counter.Targets is not [StackTargetSpec spec] || EntryTargetProjection(state) is not { } projected) return false;

        var resolution = new AbilityResolution(saved.Id, ability, saved.Source, saved.Controller,
            saved.Targets, saved.ChosenModes, saved.StackTargets, saved.PlayerTargets);
        var entry = new StackEntry(target, saved.Source, saved.Id, spell.Description, spell.Controller, resolution);
        projected.PushStack(entry);
        return spec.GetLegalStackTargets(projected, caster).Contains(target) && SpellRestrictionRecipe.PreventsCounter(projected, entry);
    }
}
