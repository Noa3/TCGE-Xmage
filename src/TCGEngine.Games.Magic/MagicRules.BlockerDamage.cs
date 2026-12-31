// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using System.Text.Json.Serialization;
using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

public sealed partial class MagicRules
{
    private sealed record BlockerDamageChoice(CardInstanceId Source, PlayerId Player, List<CardInstanceId> Recipients, int Power);

    private static Dictionary<CardInstanceId, List<CardInstanceId>> StrikeBlockerRecipients(MatchState state, MagicCombatContext combat)
    {
        var receivers = new Dictionary<CardInstanceId, List<CardInstanceId>>();
        foreach (var id in combat.Attackers)
        {
            if (state.Cards.TryGet(id) is not { Zone.Kind: ZoneKind.Battlefield, IsAttacking: true } attacker) continue;
            foreach (var blocker in attacker.BlockedBy)
            {
                if (!receivers.TryGetValue(blocker, out var targets)) receivers.Add(blocker, targets = []);
                if (!targets.Contains(id)) targets.Add(id);
            }
        }
        return receivers;
    }

    private static IEnumerable<BlockerDamageChoice> WaitingBlockerDamageChoices(MatchState state, MagicCombatContext combat)
    {
        if (!combat.UsesStrikeDamage) yield break;
        foreach (var (id, recipients) in StrikeBlockerRecipients(state, combat))
        {
            if (recipients.Count < 2 || state.Cards.TryGet(id) is not { Zone.Kind: ZoneKind.Battlefield } blocker) continue;
            var power = CombatDamagePower(state, combat, blocker);
            if (power == 0 || SavedBlockerAllocation(combat, id, recipients, power) is not null) continue;
            // CR 702.22k: current recipients determine authority, even when they do not deal damage
            // this step. The historical band itself does not grant the active player the choice.
            var player = recipients.Any(target => HasBlockingKeyword(state, state.Cards.Get(target), MagicKeywords.Banding))
                ? combat.AttackingPlayer : blocker.Controller;
            yield return new(id, player, recipients, power);
        }
    }

    private static StrikeBlockerAllocation? SavedBlockerAllocation(MagicCombatContext combat, CardInstanceId source,
        List<CardInstanceId> recipients, int power) => combat.BlockerStrikeAssignments?.FirstOrDefault(saved =>
        saved.Source == source && HasExactBlockerAllocation(recipients, power, saved.Recipients, saved.Amounts));

    private static bool HasExactBlockerAllocation(IReadOnlyList<CardInstanceId> expected, int power,
        IReadOnlyList<CardInstanceId> recipients, IReadOnlyList<int> amounts) => expected.SequenceEqual(recipients)
        && amounts.Count == expected.Count && amounts.All(amount => amount >= 0) && amounts.Sum(amount => (long)amount) == power;

    private static ActionResult ValidateBlockerDamage(MatchState state, MagicCombatContext combat, AssignCombatDamageAction action)
    {
        if (action.DefensiveBanding is not null)
            return ActionResult.Rejected("A blocking source cannot use a defensive banding attacker's offer.");
        var next = NextDamageAssignmentTurn(state, combat).Blocker;
        if (next is null || next.Source != action.Attacker || next.Player != action.Player)
            return ActionResult.Rejected("This player or blocking creature does not have the next combat damage assignment.");
        if (action.BlockerAssignmentTime != state.LogicalTime)
            return ActionResult.Rejected("This blocking damage offer belongs to an earlier game state.");
        if (action.Defender.IsValid || action.DamageToPlayer != 0 || action.DamageToBlockers is not { } amounts
            || !HasExactBlockerAllocation(next.Recipients, next.Power, action.BlockerRecipients!, amounts))
            return ActionResult.Rejected("Assign the blocker's full power only to its current attacking recipients.");
        return ActionResult.AcceptedResult;
    }

    private void RecordBlockerDamage(MatchState state, MagicCombatContext combat, AssignCombatDamageAction action, IEffectRuntime runtime)
    {
        var assignments = combat.BlockerStrikeAssignments ??= [];
        assignments.RemoveAll(saved => saved.Source == action.Attacker);
        assignments.Add(new StrikeBlockerAllocation
        {
            Source = action.Attacker, Recipients = action.BlockerRecipients!.ToList(), Amounts = action.DamageToBlockers.ToList(),
        });
        TryFinishStrikeDamagePass(state, combat, runtime);
    }

    private void TryFinishStrikeDamagePass(MatchState state, MagicCombatContext combat, IEffectRuntime runtime)
    {
        ReconcileBatchedDamage(state, combat);
        // A concession/removal can retire a source or recipient during a paused choice. Never
        // apply or save a stale vector; request a new split only if a choice still exists.
        if (combat.BlockerStrikeAssignments is { } saved)
        {
            var recipients = StrikeBlockerRecipients(state, combat);
            saved.RemoveAll(allocation => !recipients.TryGetValue(allocation.Source, out var current) || current.Count < 2
                || state.Cards.TryGet(allocation.Source) is not { Zone.Kind: ZoneKind.Battlefield } blocker
                || !HasExactBlockerAllocation(current, CombatDamagePower(state, combat, blocker), allocation.Recipients, allocation.Amounts));
            if (saved.Count == 0) combat.BlockerStrikeAssignments = null;
        }
        if (combat.Attackers.Count > 0 && combat.Attackers.Count == combat.StrikeAssignments.Count
            && state.PendingDecisions.Count == 0 && state.Stack.Count == 0
            && !WaitingBlockerDamageChoices(state, combat).Any())
            ApplyStrikeDamagePass(state, combat, runtime);
    }

    private static IEnumerable<LegalAction> BlockerDamageOffers(MatchState state, BlockerDamageChoice choice)
    {
        // Bounded suggestions, not the legality boundary: clients may submit any exact split.
        var sourceName = state.Cards.GetDefinition(choice.Source).Name;
        for (var i = 0; i < Math.Min(choice.Recipients.Count, 8); i++)
        {
            var amounts = new int[choice.Recipients.Count];
            amounts[i] = choice.Power;
            yield return Offer(amounts);
        }
        if (choice.Power >= 2)
        {
            var even = Enumerable.Repeat(choice.Power / choice.Recipients.Count, choice.Recipients.Count).ToArray();
            for (var i = 0; i < choice.Power % even.Length; i++) even[i]++;
            yield return Offer(even);
        }

        LegalAction Offer(int[] amounts) => new(new AssignCombatDamageAction
        {
            Player = choice.Player, Attacker = choice.Source, BlockerRecipients = choice.Recipients.ToArray(),
            BlockerAssignmentTime = state.LogicalTime, DamageToBlockers = amounts,
        }, $"Assign blocking damage: {string.Join(" / ", amounts)}", sourceName);
    }

    private static bool ValidateSavedBlockerDamage(MatchSnapshot.SnapshotState state, MagicCombatContext combat)
    {
        if (combat.Current != CombatStep.AssignDamage || !combat.UsesStrikeDamage || !combat.DamageStepEntered
            || combat.Attackers is not { Count: > 0 } attackers || combat.StrikeAssignments is not { } attackerChoices
            || !HasValidSavedStrikeAssignments(attackers, attackerChoices)
            || combat.BlockerStrikeAssignments is not { Count: > 0 } blockers || combat.BlockingCreatures is not { } declared)
            return false;
        var seen = new HashSet<CardInstanceId>();
        foreach (var saved in blockers)
        {
            if (saved is null || !saved.Source.IsValid || !declared.Contains(saved.Source) || !seen.Add(saved.Source)
                || saved.Recipients is not { Count: >= 2 } recipients || saved.Amounts is not { } amounts
                || amounts.Count != recipients.Count || amounts.Any(amount => amount < 0)
                || amounts.Sum(amount => (long)amount) is <= 0 or > int.MaxValue) return false;
            var source = state.Cards.FirstOrDefault(card => card.Id == saved.Source.Value);
            if (source is not { Zone.Kind: ZoneKind.Battlefield, IsAttacking: false, BlockedBy: { } targets }
                || !combat.OnDefendingSide(source.Controller))
                return false;
            var expected = attackers.Where(id => targets.Contains(id.Value) && state.Cards.Any(card => card.Id == id.Value
                && card.Zone == ZoneId.Battlefield && card.IsAttacking && card.BlockedBy?.Contains(saved.Source.Value) == true));
            if (!expected.SequenceEqual(recipients)) return false;
        }
        return true;
    }
}

public sealed partial class MagicCombatContext
{
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public List<StrikeBlockerAllocation>? BlockerStrikeAssignments { get; set; }
}

public sealed class StrikeBlockerAllocation
{
    public CardInstanceId Source { get; set; }
    public List<CardInstanceId> Recipients { get; set; } = [];
    public List<int> Amounts { get; set; } = [];
}
