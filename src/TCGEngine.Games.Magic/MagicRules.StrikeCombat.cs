// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

public sealed partial class MagicRules
{
    private static void BeginStrikeDamageStep(MatchState state, MagicCombatContext combat)
    {
        if (!combat.UsesStrikeDamage)
        {
            var participants = combat.Attackers.SelectMany(id => state.Cards.Get(id).BlockedBy.Prepend(id)).Distinct();
            var strikers = participants.Where(id => HasCombatStrike(state, id, MagicKeywords.FirstStrike)
                || HasCombatStrike(state, id, MagicKeywords.DoubleStrike)).ToList();
            // CR 510.2: the regular damage step also waits for every assignment.
            // With no initial strikers there is just the regular pass.
            combat.UsesStrikeDamage = true;
            combat.InitialStrikeParticipants = strikers;
            combat.FirstStrikePassCompleted = strikers.Count == 0;
        }
        combat.DamageStepEntered = true;
        combat.StrikeAssignments.Clear();
        combat.BlockerStrikeAssignments = null;
    }

    private static bool HasCombatStrike(MatchState state, CardInstanceId id, string keyword) =>
        state.Cards.TryGet(id) is { Zone.Kind: ZoneKind.Battlefield } card && HasBlockingKeyword(state, card, keyword);

    private static bool CanDealInStrikePass(MatchState state, MagicCombatContext combat, CardInstanceId id) =>
        combat.FirstStrikePassCompleted
            // CR510.4/702.7c: losing First Strike cannot create a second hit; gaining it cannot erase one.
            ? !combat.InitialStrikeParticipants.Contains(id) || HasCombatStrike(state, id, MagicKeywords.DoubleStrike)
            : combat.InitialStrikeParticipants.Contains(id);

    private static int CombatDamagePower(MatchState state, MagicCombatContext combat, CardInstance attacker) =>
        // "Assigns no combat damage this turn" (Ophidian): the assignment is empty, power or no power.
        NoCombatDamageAssignment.Has(attacker) ? 0
        : combat.UsesStrikeDamage && !CanDealInStrikePass(state, combat, attacker.Id) ? 0
        : Math.Max(0, CombatDamageStatics.UsesToughness(state, attacker) ? ToughnessOf(state, attacker) : PowerOf(state, attacker));

    private void RecordStrikeDamageAssignment(MatchState state, AssignCombatDamageAction action, IEffectRuntime runtime)
    {
        var combat = (MagicCombatContext)state.PhaseContext!;
        var attacker = state.Cards.Get(action.Attacker);
        // Copy all caller-owned collections. No damage happens until this pass's choices are complete.
        combat.StrikeAssignments.Add(new StrikeCombatAssignment {
            Attacker = attacker.Id, Blockers = attacker.BlockedBy.ToList(),
            DamageToBlockers = action.DamageToBlockers.ToList(), DamageToPlayer = action.DamageToPlayer,
            DefensiveBandingChooser = action.DefensiveBanding is null ? null : action.Player,
        });
        TryFinishStrikeDamagePass(state, combat, runtime);
    }

    private void ApplyStrikeDamagePass(MatchState state, MagicCombatContext combat, IEffectRuntime runtime)
    {
        using var lifelink = BeginDamageLifelinkBatch(state, runtime);
        // Capture both sides before any damage, prevention, life gain, death or triggered response.
        var packets = new List<StrikeDamagePacket>();
        var blockingRecipients = StrikeBlockerRecipients(state, combat);
        var assignedBlockers = new HashSet<CardInstanceId>();
        foreach (var assignment in combat.StrikeAssignments)
        {
            if (state.Cards.TryGet(assignment.Attacker) is not { Zone.Kind: ZoneKind.Battlefield, IsAttacking: true } attacker)
                continue;
            if (CanDealInStrikePass(state, combat, attacker.Id))
            {
                for (var index = 0; index < assignment.Blockers.Count; index++)
                    if (assignment.DamageToBlockers[index] > 0
                        && state.Cards.TryGet(assignment.Blockers[index]) is { Zone.Kind: ZoneKind.Battlefield })
                        packets.Add(new(attacker.Id, attacker.Controller, assignment.Blockers[index], PlayerId.None, assignment.DamageToBlockers[index]));
                if (assignment.DamageToPlayer > 0 && AttackedPlaneswalker(state, combat, attacker.Id) is { } walker)
                {
                    if (walker.IsValid)
                        packets.Add(new(attacker.Id, attacker.Controller, walker, PlayerId.None, assignment.DamageToPlayer));
                }
                else if (assignment.DamageToPlayer > 0 && !state.Player(combat.DefenderOf(attacker.Id)).HasLost)
                    packets.Add(new(attacker.Id, attacker.Controller, default, combat.DefenderOf(attacker.Id), assignment.DamageToPlayer));
            }
            foreach (var blockerId in attacker.BlockedBy)
                if (assignedBlockers.Add(blockerId) && blockingRecipients.TryGetValue(blockerId, out var recipients)
                    && state.Cards.TryGet(blockerId) is { Zone.Kind: ZoneKind.Battlefield } blocker)
                {
                    var power = CombatDamagePower(state, combat, blocker);
                    if (power == 0) continue;
                    // Keep ordinary single-blocker packet order; a shared blocker contributes only once.
                    if (recipients.Count == 1)
                        packets.Add(new(blocker.Id, blocker.Controller, recipients[0], PlayerId.None, power));
                    else
                    {
                        var saved = SavedBlockerAllocation(combat, blockerId, recipients, power)!;
                        for (var i = 0; i < recipients.Count; i++)
                            if (saved.Amounts[i] > 0)
                                packets.Add(new(blocker.Id, blocker.Controller, recipients[i], PlayerId.None, saved.Amounts[i]));
                    }
                }
        }
        combat.StrikeAssignments.Clear();
        combat.BlockerStrikeAssignments = null;
        var initiativeHits = new HashSet<PlayerId>();
        var playerHits = new List<CardInstanceId>();
        var playerHitsByPlayer = new Dictionary<PlayerId, List<CardInstanceId>>();
        foreach (var packet in packets)
        {
            if (packet.Player.IsValid)
            {
                var dealt = runtime.DealDamageToPlayer(new PlayerDamage(packet.Source, packet.Controller, packet.Player, packet.Amount, IsCombat: true));
                if (dealt > 0)
                {
                    CollectRoyalHit(state, packet.Source, packet.Controller, packet.Player, initiativeHits);
                    CollectOwnCombatHit(state, runtime, packet.Source, packet.Player, dealt);
                    if (!playerHits.Contains(packet.Source)) playerHits.Add(packet.Source);
                    if (!playerHitsByPlayer.TryGetValue(packet.Player, out var hitsOfPlayer)) playerHitsByPlayer[packet.Player] = hitsOfPlayer = [];
                    if (!hitsOfPlayer.Contains(packet.Source)) hitsOfPlayer.Add(packet.Source);
                    runtime.Emit(new CombatDamageAssignedEvent(packet.Controller, packet.Source, dealt));
                }
            }
            else if (!DamageCantBePreventedThisTurnEffect.Applies(state)
                && (PreventAllCombatDamageUntilEndOfTurnEffect.Applies(state)
                || PreventCombatDamageByTargetEffect.Applies(state, packet.Source)
                || PreventCombatDamageByCreaturesWithoutPlusOneCounterThisTurnEffect.Prevents(state, packet.Source)
                || PreventCombatDamageByGroupThisTurnEffect.Prevents(state, packet.Source)
                || PreventCombatDamageByCreaturesOtherThanTargetThisTurnEffect.Prevents(state, packet.Source)
                || PreventCombatDamageToAndByTargetEffect.Applies(state, packet.Source)
                || PreventCombatDamageToAndByTargetEffect.Applies(state, packet.Target)))
                runtime.Emit(new DamagePreventedEvent(packet.Target, packet.Amount, "combat"));
            else
            {
                var dealt = DealCombatDamageToPermanent(state, runtime, packet.Source, packet.Target, packet.Amount, "combat");
                if (dealt > 0)
                {
                    runtime.Emit(new CombatDamageAssignedEvent(packet.Controller, packet.Source, dealt));
                    if (HasCurrentType(state, packet.Target, MagicCardTypes.Planeswalker))
                        CollectOwnCombatHitToPlaneswalker(state, runtime, packet.Source, packet.Controller, dealt);
                }
            }
        }
        // "Whenever one or more creatures you control deal combat damage to a player": once per damage step (CombatBatchTriggers).
        if (playerHits.Count > 0)
            foreach (var pending in _triggers.Collect(state, runtime, TriggerType.OnDealtDamageToPlayer,
                         "one or more creatures dealt combat damage to a player", playerHits,
                         (definition, ability) => CombatBatchTriggers.Supports(definition, ability) && !CombatBatchTriggers.PerPlayer(ability)))
            {
                _waitingTriggers.Add(pending);
                runtime.Log($"{pending.Controller} has a waiting trigger: {pending.Ability.Name}");
            }
        // A body about "that player" triggers once for each player dealt combat damage, with that player's attackers (CR 603.2c).
        foreach (var (damaged, hits) in playerHitsByPlayer.OrderBy(pair => pair.Key.Value))
            foreach (var pending in _triggers.Collect(state, runtime, TriggerType.OnDealtDamageToPlayer,
                         "one or more creatures dealt combat damage to a player", hits,
                         (definition, ability) => CombatBatchTriggers.Supports(definition, ability) && CombatBatchTriggers.PerPlayer(ability)))
            {
                _waitingTriggers.Add(pending with { EventController = new EventController(damaged, CardInstanceId.None) });
                runtime.Log($"{pending.Controller} has a waiting trigger: {pending.Ability.Name}");
            }
        lifelink.Flush();
        // CR 510.3: the active player gets priority in this combat damage step, the first-strike one (CR 510.4) included; the
        // second step or the end of combat step follows (MagicRules.CombatStepPriority.cs).
        FinishDamageWithRoyalTriggers(state, combat, runtime);
    }

    private readonly record struct StrikeDamagePacket(CardInstanceId Source, PlayerId Controller, CardInstanceId Target, PlayerId Player, int Amount);
}

public sealed partial class MagicCombatContext
{
    public bool UsesStrikeDamage { get; set; }
    public bool FirstStrikePassCompleted { get; set; }
    public List<CardInstanceId> InitialStrikeParticipants { get; set; } = new();
    public List<StrikeCombatAssignment> StrikeAssignments { get; set; } = new();
}

/// <summary>Snapshot-safe copied choices for one attacker in the current coordinated damage pass.</summary>
public sealed class StrikeCombatAssignment
{
    public CardInstanceId Attacker { get; set; }
    public List<CardInstanceId> Blockers { get; set; } = new();
    public List<int> DamageToBlockers { get; set; } = new();
    public int DamageToPlayer { get; set; }
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public PlayerId? DefensiveBandingChooser { get; set; }
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingDefault)]
    public bool IsBatchAllocation { get; set; }
}
