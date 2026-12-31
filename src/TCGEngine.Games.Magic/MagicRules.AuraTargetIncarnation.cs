// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using System.Globalization;
using System.Text.Json;
using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

public sealed partial class MagicRules
{
    private const string AuraIncarnationSequenceCounter = "magic.aura.incarnation-sequence";
    private const string AuraIncarnationPrefix = "magic.aura.incarnation:";
    private const string AuraTargetLockPrefix = "magic.aura.target-lock:";

    private long _auraIncarnationSequence;
    private readonly Dictionary<CardInstanceId, long> _auraIncarnations = new();
    private readonly Dictionary<AbilityInstanceId, long[]> _auraTargetLocks = new();

    private static string AuraIncarnationKey(CardInstanceId card) =>
        FormattableString.Invariant($"{AuraIncarnationPrefix}{card.Value}");

    private static string AuraTargetLockKey(AbilityInstanceId id, int slot) =>
        FormattableString.Invariant($"{AuraTargetLockPrefix}{id.Value}:{slot}");

    /// <summary>
    /// Gives a card a new incarnation when it leaves the battlefield or a graveyard.
    /// </summary>
    /// <remarks>
    /// CR 400.7: an object that leaves the battlefield ceases to exist, and an object that
    /// later enters the battlefield is a new object - even when this engine reuses the physical
    /// card id. Nothing on the <see cref="CardInstance"/> records that, so the module records it
    /// here rather than letting an Aura on the stack enchant a permanent that is not the one its
    /// target was chosen from.
    /// </remarks>
    internal void TrackAuraBattlefieldIncarnation(CardInstanceId card, ZoneId from, ZoneId to)
    {
        // Preserve battlefield control changes; a graveyard departure also invalidates a chosen
        // graveyard object under CR 400.7, even if the physical card later returns to the same pile.
        var leftBattlefield = from.Kind == ZoneKind.Battlefield && to.Kind != ZoneKind.Battlefield;
        var leftGraveyard = from.Kind == ZoneKind.Graveyard && from != to;
        if (!leftBattlefield && !leftGraveyard)
            return;

        _auraIncarnations[card] = checked(++_auraIncarnationSequence);
    }

    private long IncarnationOf(CardInstanceId card) =>
        _auraIncarnations.TryGetValue(card, out var incarnation) ? incarnation : 0;

    /// <summary>
    /// Records chosen objects for supported Aura, single-card and whole paired-creature damage resolutions.
    /// </summary>
    /// <remarks>
    /// Fight and creature-power damage require both original objects; other non-Aura tracking stays bounded
    /// to one battlefield or chooser-dependent graveyard target.
    /// Historical serialized key names are preserved. Retired resolutions do not accumulate locks.
    /// </remarks>
    private void RecordBattlefieldTargetLock(MatchState state, AbilityResolution resolution, CardDefinition? definition,
        bool includeAuraTargets = false)
    {
        SweepRetiredAuraTargetLocks(state, resolution.Id);

        // Reuse the persisted battlefield incarnation map for ordinary single-card targets too.
        // General multi-target resolution needs per-slot legality. Whole fight and creature-power
        // damage are explicit exceptions: either illegal original object prevents all their damage.
        var chooserGraveyardTarget = resolution.Targets.Count == 1 && resolution.Ability.Targets.Count == 1
            && resolution.Ability.Targets[0] is TargetSpec { RequiresChooser: true }
            && state.Cards.TryGet(resolution.Targets[0])?.Zone.Kind == ZoneKind.Graveyard;
        var dividedDamage = resolution.Ability.Targets is [DividedDamageTargetSpec or DividedDamageAmongSpec];
        var pairedCreatureDamage = (resolution.Ability.Effects is [CreatureFightEffect] or [CreaturePowerDamageEffect])
            && resolution.Ability.Targets.Count == 2
            && resolution.Targets.Count == 2 && resolution.StackTargets.Count == 0 && resolution.PlayerTargets.Count == 0;
        if (!dividedDamage && !pairedCreatureDamage && !UpToTwoGraveyardReturnRecipe.IsProgram(resolution.Ability)
            && (!includeAuraTargets || definition is null || AuraAttachment.SupportedEnchantTarget(definition) is null)
            && (resolution.Targets.Count != 1 || resolution.StackTargets.Count != 0
                || !chooserGraveyardTarget && state.Cards.TryGet(resolution.Targets[0])?.Zone.Kind != ZoneKind.Battlefield))
            return;

        var targets = resolution.Targets;
        if (targets.Count == 0)
            return;

        var locks = new long[targets.Count];
        for (var slot = 0; slot < targets.Count; slot++)
            locks[slot] = IncarnationOf(targets[slot]);

        _auraTargetLocks[resolution.Id] = locks;
    }

    /// <summary>
    /// Whether a tracked resolution still points at the incarnation it locked at cast/activation (or at the
    /// last legal retarget).
    /// </summary>
    /// <remarks>
    /// A resolution with no recorded lock is treated as unchanged, so a spell this module never
    /// tracked keeps the pre-existing target-legality behaviour instead of starting to fizzle.
    /// </remarks>
    private bool AuraTargetsHoldTheirIncarnation(AbilityResolution resolution)
    {
        if (!_auraTargetLocks.TryGetValue(resolution.Id, out var locks))
            return true;

        var targets = resolution.Targets;
        for (var slot = 0; slot < targets.Count && slot < locks.Length; slot++)
            if (locks[slot] != IncarnationOf(targets[slot]))
                return false;

        return true;
    }

    /// <summary>
    /// Re-locks the slots a resolved retargeting spell changed, to the incarnation its chosen
    /// target has now.
    /// </summary>
    /// <remarks>
    /// Read off the actual <see cref="RetargetStackEffect"/> choices that resolved rather than from
    /// a before/after comparison of the target list. "You may choose new targets" (CR 115.7d) can
    /// re-choose the very card that left and returned, in which case the target id is unchanged and
    /// only the recorded incarnation can tell the new object from the old one. An Aura whose last
    /// legal target has been retargeted onto a new object therefore resolves onto that object, and
    /// the old target leaving afterwards is not a reason to fizzle.
    /// </remarks>
    private void ApplyRetargetedAuraLocks(
        MatchState state, StackEntry entry, RetargetStackEffect retarget)
    {
        if (entry.Resolution.StackTargets.Count == 0)
            return;

        // The retargeting text targets "target spell or ability": its first stack target is the
        // resolution whose slots change (CR 115.7d).
        var targetEntry = state.Stack.FirstOrDefault(candidate =>
            candidate.Id == entry.Resolution.StackTargets[0]);

        if (targetEntry is null || !_auraTargetLocks.TryGetValue(targetEntry.Resolution.Id, out var locks))
            return;

        var targets = targetEntry.Resolution.Targets;

        for (var slot = 0; slot < retarget.NewTargets.Count && slot < locks.Length; slot++)
        {
            var replacement = retarget.NewTargets[slot];
            if (replacement.Count > 0 && slot < targets.Count)
            {
                locks[slot] = IncarnationOf(targets[slot]);
                if (slot == 0 && GaeasLiegeRecipe.IsActivation(targetEntry.Resolution.Ability))
                    RelockLiegeTarget(targetEntry.Resolution.Id, targets[slot], locks[slot]);
            }
        }
    }

    /// <summary>Drops locks for resolutions that are no longer on the stack.</summary>
    private void SweepRetiredAuraTargetLocks(MatchState state, AbilityInstanceId keep)
    {
        if (_auraTargetLocks.Count == 0)
            return;

        var live = new HashSet<AbilityInstanceId>(state.Stack.Select(candidate => candidate.Resolution.Id));
        live.Add(keep);

        foreach (var stale in _auraTargetLocks.Keys.Where(key => !live.Contains(key)).ToArray())
            _auraTargetLocks.Remove(stale);
    }

    private void ForgetAuraTargetLock(AbilityInstanceId id) => _auraTargetLocks.Remove(id);

    private void CaptureAuraTargetIncarnationCounters(IDictionary<string, long> counters)
    {
        counters[AuraIncarnationSequenceCounter] = _auraIncarnationSequence;

        // Enumeration order is not game state; keep serialized snapshots reproducible.
        foreach (var (card, incarnation) in _auraIncarnations.OrderBy(item => item.Key.Value))
            counters[AuraIncarnationKey(card)] = incarnation;

        foreach (var (id, locks) in _auraTargetLocks.OrderBy(item => item.Key.Value))
            for (var slot = 0; slot < locks.Length; slot++)
                counters[AuraTargetLockKey(id, slot)] = locks[slot];
    }

    private bool TryValidateRequiredTargetLocks(MatchSnapshot.SnapshotState state, out string? error)
    {
        error = null;
        foreach (var entry in state.Stack)
        {
            var program = ParseCardAbility(entry.AbilityJson);
            var ward = WardRecipe.ForSpell(program?.Id);
            var blaze = BlazeOfGloryRecipe.SpellSource(program);
            if (ward is not null || blaze is not null)
            {
                var (printing, name) = ward is not null ? (ward.Printing, ward.Name) : (blaze!, BlazeOfGloryRecipe.Name);
                var id = new AbilityInstanceId(entry.Ability);
                if (!HasSavedEntrySource(state, entry.SourceCard, printing)
                    || !HasSingleLockedCardTarget(entry, id, StackItemKind.Spell, requireSourceBinding: true, allowSuspension: false)
                    || !state.ModuleCounters.ContainsKey(AuraTargetLockKey(id, 0))
                    || state.ModuleCounters.ContainsKey(AuraTargetLockKey(id, 1)))
                {
                    error = $"The Magic snapshot contains an invalid {name} announcement or target lock.";
                    return false;
                }
                continue;
            }
            if (program?.Id.EndsWith(BestowRecipe.AbilitySuffix, StringComparison.Ordinal) == true)
            {
                if (_pool.Find(program.Id[..^BestowRecipe.AbilitySuffix.Length]) is not { } bestow
                    || !TryValidateSavedBestow(state, entry, bestow))
                {
                    error = "The Magic snapshot contains an invalid bestow announcement, source, or target lock.";
                    return false;
                }
                continue;
            }
            var tunnelSource = AlphaWallRemovalRecipe.TunnelSpellSource(program);
            var tunnel = tunnelSource is not null;
            var burrowingSource = BurrowingRecipe.SpellSource(program);
            var burrowing = burrowingSource is not null;
            var animateArtifactSource = AnimateArtifactRecipe.SpellSource(program);
            var animateArtifact = animateArtifactSource is not null;
            var blessing = program?.Id == BlessingRecipe.SpellId;
            var activated = IsTargetedGraveyardExileDraw(program) || CrookOfCondemnationRecipe.IsTargeted(program);
            var grange = program is TriggeredAbility candidate && IdyllicGrangeRecipe.IsTrigger(candidate);
            var libraryTopSource = program is TriggeredAbility top ? UntappedGraveyardTopLandRecipe.SourceDefinitionId(top) : null;
            if (!tunnel && !burrowing && !animateArtifact && !blessing && !activated && !grange && libraryTopSource is null && (program is not TriggeredAbility trigger
                || TargetedEntryPrograms.For(trigger) != TargetedEntryPrograms.GraveyardCardExile))
                continue;

            // These programs have always recorded exactly one slot at placement. Zero is a
            // valid saved incarnation; a missing slot is not. Do not match against the current
            // card here: a legitimate old incarnation must survive restore and fizzle later.
            var ability = new AbilityInstanceId(entry.Ability);
            var kind = tunnel || burrowing || animateArtifact || blessing ? StackItemKind.Spell : activated ? StackItemKind.ActivatedAbility : StackItemKind.TriggeredAbility;
            if (!HasSingleLockedCardTarget(entry, ability, kind,
                    requireSourceBinding: tunnel || burrowing || animateArtifact || blessing || grange || libraryTopSource is not null,
                    allowSuspension: libraryTopSource is not null && ReferenceEquals(entry, state.Stack.LastOrDefault()))
                || tunnelSource is not null && !HasSavedEntrySource(state, entry.SourceCard, tunnelSource)
                || burrowingSource is not null && !HasSavedEntrySource(state, entry.SourceCard, burrowingSource)
                || animateArtifactSource is not null && !HasSavedEntrySource(state, entry.SourceCard, animateArtifactSource)
                || blessing && !HasSavedEntrySource(state, entry.SourceCard, BlessingRecipe.Printing)
                || grange && (!HasGrangeSource(state, entry.SourceCard)
                    || _pool.Find(IdyllicGrangeRecipe.Printing) is not { } source
                    || !IdyllicGrangeRecipe.Supports(source, (TriggeredAbility)program!))
                || libraryTopSource is not null && (!HasSavedEntrySource(state, entry.SourceCard, libraryTopSource)
                    || _pool.Find(libraryTopSource) is not { } land || !UntappedGraveyardTopLandRecipe.Supports(land, (TriggeredAbility)program!))
                || !state.ModuleCounters.ContainsKey(AuraTargetLockKey(ability, 0))
                // Generic counter preflight already requires dense slots, so slot 1 detects any surplus.
                || state.ModuleCounters.ContainsKey(AuraTargetLockKey(ability, 1)))
            {
                error = libraryTopSource is not null ? "The Magic snapshot contains an invalid graveyard library-top target lock or source binding."
                    : ward is not null ? $"The Magic snapshot contains an invalid {ward.Name} announcement or target lock."
                    : tunnel ? "The Magic snapshot contains an invalid Tunnel target lock or source binding."
                    : blessing ? "The Magic snapshot contains an invalid Blessing announcement or target lock."
                    : burrowing ? "The Magic snapshot contains an invalid Burrowing announcement or target lock."
                    : animateArtifact ? "The Magic snapshot contains an invalid Animate Artifact announcement or target lock."
                    : grange ? "The Magic snapshot contains an invalid Idyllic Grange target lock or source binding."
                    : activated ? "The Magic snapshot contains an invalid graveyard activation target lock."
                    : "The Magic snapshot contains an invalid graveyard entry target lock.";
                return false;
            }
        }
        return true;
    }

    private static bool HasGrangeSource(MatchSnapshot.SnapshotState state, long source) =>
        HasSavedEntrySource(state, source, IdyllicGrangeRecipe.Printing);

    private static bool HasSavedEntrySource(MatchSnapshot.SnapshotState state, long source, string definitionId) => source > 0
        && state.Cards.Where(card => card.Id == source).ToArray() is [var card] && card.DefinitionId == definitionId;

    private static bool HasSingleLockedCardTarget(MatchSnapshot.SnapshotStackEntry entry, AbilityInstanceId ability, StackItemKind kind,
        bool requireSourceBinding, bool allowSuspension)
    {
        try
        {
            var plain = ResolutionSerializer.DeserializeResolution(entry.ResolutionJson, JsonSerializerOptions.Default);
            return entry.Kind == kind && ability.Value > 0
                && plain is { Targets: [{ Value: > 0 }], StackTargets: { Count: 0 }, PlayerTargets: { Count: 0 } }
                && plain.Id == ability && (!requireSourceBinding || plain.Source.Value == entry.SourceCard
                    && plain.Controller == entry.Controller && plain.ChosenModes is { Count: 0 }
                    && (allowSuspension || plain.SuspendedDecisionId is null));
        }
        catch (JsonException)
        {
            return false;
        }
    }

    /// <summary>
    /// Reads the Aura incarnation and target-lock counters, or says which entry is malformed.
    /// </summary>
    /// <remarks>
    /// Validation is a pure read: it is called before <c>RestoreState</c> so a corrupt snapshot is
    /// refused before it clears a live engine. An absent sequence key is the empty map, because a
    /// snapshot written before this module state existed has neither incarnation nor lock to carry.
    /// </remarks>
    private bool TryReadAuraTargetIncarnationCounters(
        IReadOnlyDictionary<string, long> counters,
        out long sequence,
        out Dictionary<CardInstanceId, long> incarnations,
        out Dictionary<AbilityInstanceId, long[]> locks,
        out string? error)
    {
        sequence = 0;
        incarnations = new();
        locks = new();
        error = null;

        if (counters.TryGetValue(AuraIncarnationSequenceCounter, out var stored))
        {
            if (stored < 0)
            {
                error = "The snapshot contains an invalid Aura battlefield incarnation sequence.";
                return false;
            }

            sequence = stored;
        }

        var lockSlots = new Dictionary<AbilityInstanceId, SortedDictionary<int, long>>();

        foreach (var (key, value) in counters)
        {
            if (key.StartsWith(AuraIncarnationPrefix, StringComparison.Ordinal))
            {
                if (!long.TryParse(key[AuraIncarnationPrefix.Length..], NumberStyles.None,
                        CultureInfo.InvariantCulture, out var card)
                    || card <= 0 || key != AuraIncarnationKey(new CardInstanceId(card))
                    || value <= 0 || value > sequence)
                {
                    error = "The snapshot contains an invalid Aura battlefield incarnation counter.";
                    return false;
                }

                incarnations[new CardInstanceId(card)] = value;
                continue;
            }

            if (!key.StartsWith(AuraTargetLockPrefix, StringComparison.Ordinal))
                continue;

            var parts = key[AuraTargetLockPrefix.Length..].Split(':');

            if (parts.Length != 2
                || !long.TryParse(parts[0], NumberStyles.None, CultureInfo.InvariantCulture, out var ability)
                || ability <= 0
                || !int.TryParse(parts[1], NumberStyles.None, CultureInfo.InvariantCulture, out var slot)
                || slot < 0
                || key != AuraTargetLockKey(new AbilityInstanceId(ability), slot)
                || value < 0 || value > sequence)
            {
                error = "The snapshot contains an invalid Aura target lock counter.";
                return false;
            }

            var id = new AbilityInstanceId(ability);

            if (!lockSlots.TryGetValue(id, out var slots))
                lockSlots[id] = slots = new SortedDictionary<int, long>();

            slots[slot] = value;
        }

        foreach (var (id, slots) in lockSlots)
        {
            // A lock is one array indexed by slot. A gap would build an array whose indices do not
            // line up with the resolution's target slots, so the slots must be a dense 0..n-1 run.
            if (slots.Keys.Where((slot, index) => slot != index).Any())
            {
                error = "The snapshot contains a discontinuous Aura target lock.";
                return false;
            }

            locks[id] = slots.Values.ToArray();
        }

        return true;
    }

    private void RestoreAuraTargetIncarnationCounters(IReadOnlyDictionary<string, long> counters)
    {
        if (!TryReadAuraTargetIncarnationCounters(
                counters, out var sequence, out var incarnations, out var locks, out var error))
            throw new ArgumentException(error, nameof(counters));

        // Replace, do not merge: an incarnation or lock created after this snapshot belongs to an
        // abandoned future and must not survive the rollback.
        _auraIncarnationSequence = sequence;
        _auraIncarnations.Clear();
        foreach (var (card, incarnation) in incarnations)
            _auraIncarnations.Add(card, incarnation);

        _auraTargetLocks.Clear();
        foreach (var (id, slots) in locks)
            _auraTargetLocks.Add(id, slots);
    }
}
