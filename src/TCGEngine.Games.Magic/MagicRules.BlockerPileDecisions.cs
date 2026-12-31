// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using System.Text.Json;
using System.Text.Json.Serialization;
using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

public sealed partial class MagicRules
{
    private const string BlockerPileAbility = "magic.camouflage.piles";
    private const string BlockerPilePrompt = "Camouflage: divide your creatures into piles.";

    private static bool IsBlockerPileDecision(DecisionRequest request) =>
        request.Kind == DecisionKind.ChooseBlockerPiles || request.AbilityId == BlockerPileAbility;

    private static DecisionOption EndBlockerPile(int count) => new(BlockerPileChoice.EndPile, "Finish pile", Amount: count);

    private static int MaximumPileSelections(int pileCount, IEnumerable<DecisionOption> creatures) =>
        (int)Math.Min(int.MaxValue, pileCount + creatures.Sum(option => option.Group == BlockerPileChoice.AdditionalPiles ? (long)pileCount : 1));

    private static DecisionRequest BlockerPileRequest(MatchState state, MagicCombatContext combat, DecisionId id)
    {
        var creatures = BlockerPileCreatures(state, combat.DefendingPlayer).OrderBy(card => card.Id.Value)
            .Select(card => new DecisionOption(card.Id.ToString(), MagicCardNames.Name(state, card), card.Id,
                Group: BlockingRequirementCount(state, card) > 0 ? BlockerPileChoice.AdditionalPiles : null)).ToArray();
        var count = combat.Attackers.Count;
        return new(id, combat.DefendingPlayer, DecisionKind.ChooseBlockerPiles, BlockerPilePrompt,
            [EndBlockerPile(count), .. creatures], count, MaximumPileSelections(count, creatures), BlockerPileAbility);
    }

    // Called by the replacement at the start of declare blockers, not when the spell resolves.
    // The exact printed spell remains outside production admission.
    internal bool OpenBlockerPileDecision(MatchState state, IEffectRuntime runtime)
    {
        if (state.PhaseContext is not MagicCombatContext { Current: CombatStep.DeclareBlockers, Attackers.Count: > 0 } combat
            || combat.HasBlockerPileChoice || state.PendingDecisions.Count != 0 || state.Stack.Count != 0
            || !state.TryGetPlayer(combat.DefendingPlayer, out var defender) || defender.HasLost
            || !state.TryGetPlayer(combat.AttackingPlayer, out var attacker) || attacker.HasLost) return false;

        var request = BlockerPileRequest(state, combat, runtime.NewDecisionId());
        combat.BlockerPileQuestion = request.Id.Value;
        runtime.CreateDecision(request);
        runtime.Emit(new DecisionRequestedEvent(request.Id, request.Player, request.Kind.ToString()));
        return true;
    }

    private static ActionResult ValidateBlockerPileAnswer(MatchState state, DecisionRequest request, DecisionAnswer answer,
        out IReadOnlyList<IReadOnlyList<CardInstanceId>> piles)
    {
        piles = [];
        if (state.PhaseContext is not MagicCombatContext { Current: CombatStep.DeclareBlockers, CommittedBlockerPiles: null } combat
            || combat.BlockerPileQuestion != request.Id.Value || request.AbilityId != BlockerPileAbility
            || request.Player != combat.DefendingPlayer || state.PendingDecisions.Count != 1 || state.Stack.Count != 0
            || !BlockerPileChoice.TryRead(request, answer, out piles))
            return ActionResult.Rejected("Submit every current blocker pile, including empty piles, using the offered creatures.");
        return ValidateRandomBlockerPartition(state, request.Player, piles);
    }

    private DecisionValidation ApplyBlockerPileAnswer(MatchState state, DecisionRequest request, DecisionAnswer answer, IEffectRuntime runtime)
    {
        var validation = ValidateBlockerPileAnswer(state, request, answer, out var piles);
        if (!validation.Accepted) return DecisionValidation.Fail(validation.Error!);
        var matched = AssignRandomBlockerPiles(state, request.Player, piles, runtime.Rng, out var groups);
        if (!matched.Accepted) return DecisionValidation.Fail(matched.Error!);

        var combat = (MagicCombatContext)state.PhaseContext!;
        combat.BlockerPileQuestion = null;
        state.RemovePendingDecision(request.Id);
        runtime.Emit(new DecisionMadeEvent(request.Id, request.Player, request.Kind.ToString()));
        if (!TryApplyAssignedBlockerPiles(state, request.Player, groups, runtime, out _))
        {
            combat.CommittedBlockerPiles = groups.Select(group => new CommittedBlockerPile(
                group.Attacker, group.Candidates.ToArray(), group.Minimum, group.Maximum)).ToArray();
            if (NextCappedPile(combat.CommittedBlockerPiles) is not null)
                ContinueCommittedBlockerPiles(state, combat, runtime);
        }
        return DecisionValidation.Ok;
    }

    private void ReconcileBlockerPileDecision(MatchState state, IEffectRuntime runtime)
    {
        if (state.PhaseContext is not MagicCombatContext { HasBlockerPileChoice: true } combat) return;
        if (state.Player(combat.DefendingPlayer).HasLost || state.Player(combat.AttackingPlayer).HasLost || combat.Attackers.Count == 0)
        {
            if (combat.BlockerPileQuestion is { } id) state.RemovePendingDecision(new DecisionId(id));
            combat.BlockerPileQuestion = null;
            combat.CommittedBlockerPiles = null;
            if (state.Players.Count(seat => !seat.HasLost) > 1)
                DeclareBlockersDone(state, runtime);
            return;
        }

        if (combat.CommittedBlockerPiles is null && combat.BlockerPileQuestion is { } pending
            && state.FindPendingDecision(new DecisionId(pending)) is { } question)
        {
            var current = BlockerPileRequest(state, combat, question.Id);
            if (!current.Options.SequenceEqual(question.Options))
            {
                // Changed participants invalidate the previous draft, not just its labels.
                state.RemovePendingDecision(question.Id);
                combat.BlockerPileQuestion = null;
                OpenBlockerPileDecision(state, runtime);
            }
        }
    }

    private bool TryValidateBlockerPileSnapshot(MatchSnapshot.SnapshotState state, out string? error)
    {
        error = null;
        var questions = state.PendingDecisions.Where(q => q.AbilityId is BlockerPileAbility or BlockerPileCapAbility
            || q.Kind == nameof(DecisionKind.ChooseBlockerPiles)).ToArray();
        var combat = ParsePhaseContext(state.PhaseContextJson ?? "") as MagicCombatContext;
        if (questions.Length == 0 && combat is not { HasBlockerPileChoice: true }) return true;

        error = "The Magic snapshot contains an invalid blocker pile decision or commitment.";
        if (combat is not { Current: CombatStep.DeclareBlockers, HasBlockerPileChoice: true, Attackers.Count: > 0, BlockingCreatures.Count: 0 }
            || state.Phase != nameof(MagicPhase.Combat) || state.Stack.Count != 0 || state.PendingPayments.Count != 0
            || !state.Players.Any(seat => seat.Id == combat.DefendingPlayer.Value && !seat.HasLost)
            || !state.Players.Any(seat => seat.Id == combat.AttackingPlayer.Value && !seat.HasLost)
            || combat.DefendingPlayer == combat.AttackingPlayer) return false;

        var battlefield = state.Zones.Where(zone => zone is { Kind: ZoneKind.Battlefield, Owner: null, Slot: 0 })
            .SelectMany(zone => zone.Order).ToHashSet();
        var cards = state.Cards.Where(card => card.Zone == ZoneId.Battlefield && battlefield.Contains(card.Id)).ToLookup(card => card.Id);
        var attackIds = combat.Attackers.ToHashSet();
        if (attackIds.Count != combat.Attackers.Count || !attackIds.All(id => cards[id.Value].ToArray() is
            [{ IsAttacking: true, HasBeenBlocked: false, BlockedBy.Count: 0 } card] && card.Controller == combat.AttackingPlayer)) return false;

        bool IsDefenderCard(CardInstanceId id) => cards[id.Value].ToArray() is [var card] && card.Controller == combat.DefendingPlayer;
        if (combat.CommittedBlockerPiles is { } groups)
        {
            if (groups.Length != attackIds.Count
                || groups.Any(group => group is null || !attackIds.Remove(group.Attacker)
                    || group.Minimum is not (1 or 2) || group.Maximum is < 0 || group.Candidates is null
                    || !group.Candidates.SequenceEqual(group.Candidates.Distinct().OrderBy(id => id.Value))
                    || group.Candidates.Any(id => !IsDefenderCard(id))
                    || group.Selected is { } selected && (!IsCappedPile(group) || selected.Length != group.Maximum
                        || !selected.SequenceEqual(group.Candidates.Where(selected.Contains))))
                || !groups.Any(IsCappedPile)
                || !IsValidBlockerPileCapQuestion(state, combat, groups, questions, id => cards[id.Value].Single())) return false;
            error = null;
            return true;
        }

        if (questions is not [var q] || state.PendingDecisions.Count != 1 || combat.BlockerPileQuestion != q.Id
            || q.Id <= 0 || q.Id >= state.NextDecisionId || q.Player != combat.DefendingPlayer || q.AbilityId != BlockerPileAbility
            || q.Kind != nameof(DecisionKind.ChooseBlockerPiles) || q.Prompt != BlockerPilePrompt || q.RequiresOrdering
            || q.TapOnArrival || q.MoveToZone is not null || q.MinSelections != attackIds.Count || q.OptionsJson is null) return false;
        try
        {
            if (JsonSerializer.Deserialize<DecisionOption[]>(q.OptionsJson, PhaseContextJson) is not [var end, .. var options]
                || end != EndBlockerPile(attackIds.Count) || options.Any(option => option is not
                    { Enabled: true, Amount: 0, Card: { IsValid: true } id, Group: null or BlockerPileChoice.AdditionalPiles }
                    || option.Id != id.ToString() || !IsDefenderCard(id))
                || !options.Select(option => option.Card!.Value).SequenceEqual(options.Select(option => option.Card!.Value)
                    .Distinct().OrderBy(id => id.Value)) || q.MaxSelections != MaximumPileSelections(attackIds.Count, options)) return false;
        }
        catch (JsonException) { return false; }
        error = null;
        return true;
    }
}

public sealed record CommittedBlockerPile(CardInstanceId Attacker, CardInstanceId[] Candidates, int Minimum, int? Maximum)
{
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public CardInstanceId[]? Selected { get; init; }
}

public sealed partial class MagicCombatContext
{
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public long? BlockerPileQuestion { get; set; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public CommittedBlockerPile[]? CommittedBlockerPiles { get; set; }

    internal bool HasBlockerPileChoice => BlockerPileQuestion.HasValue || CommittedBlockerPiles is not null;
}
