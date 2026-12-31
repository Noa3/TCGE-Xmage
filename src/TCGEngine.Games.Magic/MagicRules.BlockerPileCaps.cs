// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using System.Text.Json;
using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

public sealed partial class MagicRules
{
    private const string BlockerPileCapAbility = "magic.camouflage.pile-cap";

    // Provisional interpretation for modeled per-attacker caps: enforce the restriction, then
    // let the defending declarer choose which eligible members of that fixed pile can block.
    private static bool IsCappedPile(CommittedBlockerPile pile) =>
        pile.Maximum >= pile.Minimum && pile.Candidates.Length > pile.Maximum;

    private static CommittedBlockerPile? NextCappedPile(IEnumerable<CommittedBlockerPile> piles) =>
        piles.FirstOrDefault(pile => IsCappedPile(pile) && pile.Selected is null);

    private static string BlockerPileCapPrompt(CommittedBlockerPile pile, string attackerName) =>
        $"Camouflage: choose {pile.Maximum} blocker(s) for {attackerName} ({pile.Attacker}).";

    private static DecisionRequest BlockerPileCapRequest(MatchState state, MagicCombatContext combat,
        CommittedBlockerPile pile, DecisionId id)
    {
        var options = pile.Candidates.Select(card => new DecisionOption(card.ToString(),
            MagicCardNames.Name(state, state.Cards.Get(card)), card)).ToArray();
        return new(id, combat.DefendingPlayer, DecisionKind.ChooseCard,
            BlockerPileCapPrompt(pile, MagicCardNames.Name(state, state.Cards.Get(pile.Attacker))), options,
            pile.Maximum!.Value, pile.Maximum.Value, BlockerPileCapAbility);
    }

    private static (CardInstanceId Attacker, IReadOnlyList<CardInstanceId> Candidates, int Minimum, int? Maximum)[]
        SelectedBlockerPileGroups(IEnumerable<CommittedBlockerPile> piles) =>
        piles.Select(p => (p.Attacker, (IReadOnlyList<CardInstanceId>)(p.Selected ?? p.Candidates), p.Minimum, p.Maximum)).ToArray();

    private void ContinueCommittedBlockerPiles(MatchState state, MagicCombatContext combat, IEffectRuntime runtime)
    {
        var piles = combat.CommittedBlockerPiles!;
        if (NextCappedPile(piles) is { } pile)
        {
            var request = BlockerPileCapRequest(state, combat, pile, runtime.NewDecisionId());
            combat.BlockerPileQuestion = request.Id.Value;
            runtime.CreateDecision(request);
            runtime.Emit(new DecisionRequestedEvent(request.Id, request.Player, request.Kind.ToString()));
            return;
        }

        combat.CommittedBlockerPiles = null;
        if (!TryApplyAssignedBlockerPiles(state, combat.DefendingPlayer, SelectedBlockerPileGroups(piles), runtime, out _))
            combat.CommittedBlockerPiles = piles;
    }

    private ActionResult ValidateBlockerPileCapAnswer(MatchState state, DecisionRequest request, DecisionAnswer answer,
        out CommittedBlockerPile[] resolved)
    {
        resolved = [];
        if (state.PhaseContext is not MagicCombatContext { Current: CombatStep.DeclareBlockers, CommittedBlockerPiles: { } piles } combat
            || combat.BlockerPileQuestion != request.Id.Value || request.Player != combat.DefendingPlayer
            || state.PendingDecisions.Count != 1 || state.Stack.Count != 0 || state.Player(request.Player).HasLost
            || NextCappedPile(piles) is not { } pile)
            return ActionResult.Rejected("This Camouflage blocker choice is no longer open.");

        var current = BlockerPileCapRequest(state, combat, pile, request.Id);
        var validation = DecisionValidator.Validate(current, answer);
        if (!validation.Success) return ActionResult.Rejected(validation.Error!);
        var selected = current.Options.Where(o => answer.SelectedOptionIds.Contains(o.Id, StringComparer.Ordinal))
            .Select(o => o.Card!.Value).ToArray();
        resolved = piles.Select(p => p == pile ? p with { Selected = selected } : p).ToArray();

        // Validate the complete declaration before accepting the final choice. The ordinary
        // requirement optimizer never runs here; every blocker stays in its assigned pile.
        if (NextCappedPile(resolved) is not null) return ActionResult.AcceptedResult;
        return TryPlanAssignedBlockerPiles(state, request.Player, SelectedBlockerPileGroups(resolved), out _, out _)
            ? ActionResult.AcceptedResult : ActionResult.Rejected("The matched Camouflage piles no longer form legal blocks.");
    }

    private DecisionValidation ApplyBlockerPileCapAnswer(MatchState state, DecisionRequest request, DecisionAnswer answer,
        IEffectRuntime runtime)
    {
        var validation = ValidateBlockerPileCapAnswer(state, request, answer, out var piles);
        if (!validation.Accepted) return DecisionValidation.Fail(validation.Error!);
        var combat = (MagicCombatContext)state.PhaseContext!;
        combat.BlockerPileQuestion = null;
        combat.CommittedBlockerPiles = piles;
        state.RemovePendingDecision(request.Id);
        runtime.Emit(new DecisionMadeEvent(request.Id, request.Player, request.Kind.ToString()));
        ContinueCommittedBlockerPiles(state, combat, runtime);
        return DecisionValidation.Ok;
    }

    private bool IsValidBlockerPileCapQuestion(MatchSnapshot.SnapshotState state, MagicCombatContext combat,
        CommittedBlockerPile[] groups, MatchSnapshot.SnapshotDecision[] questions,
        Func<CardInstanceId, MatchSnapshot.SnapshotCard> card)
    {
        // Previous experimental saves did not have a continuation. Do not silently replace
        // their logged decisions or invent a choice during snapshot restoration.
        if (combat.BlockerPileQuestion is null)
            return state.PendingDecisions.Count == 0 && groups.All(pile => pile.Selected is null);
        if (questions is not [var q] || state.PendingDecisions.Count != 1 || q.Id != combat.BlockerPileQuestion
            || q.Id <= 0 || q.Id >= state.NextDecisionId || q.Player != combat.DefendingPlayer
            || q.AbilityId != BlockerPileCapAbility || q.Kind != nameof(DecisionKind.ChooseCard)
            || q.RequiresOrdering || q.MoveToZone is not null || q.TapOnArrival || q.OptionsJson is null
            || NextCappedPile(groups) is not { } pile || q.MinSelections != pile.Maximum || q.MaxSelections != pile.Maximum)
            return false;

        // Answers are taken in shuffled pile order. A later pile cannot already have an answer.
        if (groups.SkipWhile(group => group != pile).Any(group => group.Selected is not null)) return false;
        string Name(CardInstanceId id)
        {
            var saved = card(id);
            return saved.IsFaceDown ? "a face-down card" : _pool.Find(saved.DefinitionId)?.Name ?? saved.DefinitionId;
        }
        if (q.Prompt != BlockerPileCapPrompt(pile, Name(pile.Attacker))) return false;
        try
        {
            return JsonSerializer.Deserialize<DecisionOption[]>(q.OptionsJson, PhaseContextJson) is { } options
                && options.SequenceEqual(pile.Candidates.Select(id => new DecisionOption(id.ToString(), Name(id), id)));
        }
        catch (JsonException) { return false; }
    }
}
