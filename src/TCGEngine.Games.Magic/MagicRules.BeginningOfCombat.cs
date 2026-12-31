// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using System.Text.Json;
using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

public sealed partial class MagicRules
{
    // Every snapshot of the CR 507 combat sequence carries this module counter (CounterValues), and a snapshot without it
    // - one of the former default sequence, which had no beginning of combat step - is refused. The match option of the
    // same name that once opted into this sequence is gone: a config that still carries it (an old replay) is not read.
    private const string CombatOpeningMarker = "magic.combat-opening";
    private const string DefenderChoice = "magic.combat-opening.defender";
    private const string DefenderPrompt = "Choose the defending player for this combat.";
    private bool _beginningOfCombat;

    private static bool IsDefenderChoice(DecisionRequest request) => request.AbilityId == DefenderChoice;

    private static DecisionOption DefenderOption(PlayerId id, string name) => new(id.ToString(), name);

    private PlayerId[] CombatOpeningDefenders(MatchState state, PlayerId attacker) =>
        DefendingPlayers(state, attacker).OrderBy(id => id.Value).ToArray();

    private static DecisionOption[] DefenderOptions(MatchState state, PlayerId[] defenders) => defenders
        .Select(id => DefenderOption(id, state.Player(id).DisplayName)).ToArray();

    private static DecisionRequest DefenderRequest(DecisionId id, PlayerId attacker, DecisionOption[] options) =>
        new(id, attacker, DecisionKind.ChooseOne, DefenderPrompt, options, abilityId: DefenderChoice);

    private void BeginCombat(MatchState state, IEffectRuntime runtime)
    {
        var combat = new MagicCombatContext
        {
            Current = CombatStep.BeginningOfCombatPriority,
            AttackingPlayer = state.ActivePlayer,
            DefendingPlayer = PlayerId.None,
        };
        state.PhaseContext = combat;
        // CR 805.10a: a team combat has a defending team, not a chosen defending player.
        if (OpenTeamCombat(state, combat))
        {
            OpenTeamBeginningOfCombat(state, combat, runtime);
            return;
        }
        var attackerLeft = state.Player(state.ActivePlayer).HasLost;
        var defenders = CombatOpeningDefenders(state, state.ActivePlayer);
        if (attackerLeft || defenders.Length <= 1)
        {
            OpenBeginningCombatPriority(state, combat, attackerLeft ? PlayerId.None : defenders.SingleOrDefault(PlayerId.None), runtime);
            return;
        }
        // CR 802.2: every opponent is a defending player, so none is chosen; the declaration names each creature's.
        if (OpensWithoutChosenDefender(state, defenders.Length))
        {
            OpenBeginningCombatPriority(state, combat, PlayerId.None, runtime);
            return;
        }

        // CR 507.1: choose the single defending opponent before either side receives priority.
        combat.Current = CombatStep.ChooseDefendingPlayer;
        state.PriorityPlayer = state.PriorityChainStart = PlayerId.None;
        state.PriorityPassedTwice = false;
        runtime.CreateDecision(DefenderRequest(runtime.NewDecisionId(), state.ActivePlayer, DefenderOptions(state, defenders)));
    }

    private static void OpenBeginningCombatPriority(MatchState state, MagicCombatContext combat, PlayerId defender, IEffectRuntime runtime)
    {
        combat.DefendingPlayer = defender;
        combat.Current = CombatStep.BeginningOfCombatPriority;
        if (defender.IsValid && state.Players.Count > 2)
            runtime.Log($"{defender} is the defending player for this combat.");
        var recipient = AttackDeclarationPlayer(state, combat);
        state.PriorityPlayer = state.PriorityChainStart = recipient;
        state.PriorityPassedTwice = false;
        if (recipient.IsValid) runtime.Emit(new PhasePriorityStartsEvent(recipient));
    }

    private PlayerId ChosenCombatDefender(MatchState state, DecisionRequest request, DecisionAnswer answer)
    {
        if (!_beginningOfCombat || state.PhaseContext is not MagicCombatContext { Current: CombatStep.ChooseDefendingPlayer } combat
            || combat.AttackingPlayer != request.Player || request.Player != state.ActivePlayer
            || state.Player(request.Player).HasLost || answer.SelectedOptionIds is not [var selected]) return PlayerId.None;
        return DefendingPlayers(state, request.Player).FirstOrDefault(id => id.ToString() == selected, PlayerId.None);
    }

    private DecisionValidation ApplyCombatDefender(MatchState state, DecisionRequest request, DecisionAnswer answer, IEffectRuntime runtime)
    {
        var defender = ChosenCombatDefender(state, request, answer);
        if (!defender.IsValid) return DecisionValidation.Fail("That defending player is no longer available.");
        state.RemovePendingDecision(request.Id);
        runtime.Emit(new DecisionMadeEvent(request.Id, request.Player, request.Kind.ToString()));
        OpenBeginningCombatPriority(state, (MagicCombatContext)state.PhaseContext!, defender, runtime);
        return DecisionValidation.Ok;
    }

    private void ReconcileCombatDefenderChoice(MatchState state, IEffectRuntime runtime)
    {
        if (state.PhaseContext is not MagicCombatContext { Current: CombatStep.ChooseDefendingPlayer } combat) return;
        var request = state.PendingDecisions.FirstOrDefault(IsDefenderChoice);
        var attackerLeft = state.Player(combat.AttackingPlayer).HasLost;
        var remaining = CombatOpeningDefenders(state, combat.AttackingPlayer);
        if (attackerLeft || remaining.Length <= 1)
        {
            if (request is not null) state.RemovePendingDecision(request.Id);
            OpenBeginningCombatPriority(state, combat, attackerLeft ? PlayerId.None : remaining.SingleOrDefault(PlayerId.None), runtime);
        }
        else if (request is not null)
        {
            var options = DefenderOptions(state, remaining);
            if (!request.Options.SequenceEqual(options))
                state.ReplacePendingDecisions(state.PendingDecisions.Select(other => other.Id == request.Id
                    ? DefenderRequest(request.Id, request.Player, options) : other).ToArray());
        }
    }

    private PlayerId DeclaredDefender(MatchState state, MagicCombatContext combat, DeclareAttackersAction action) =>
        _beginningOfCombat && combat.DefendingTeam is null && !OpenedWithoutDefender(state, combat) ? combat.DefendingPlayer
            : action.Defender.IsValid ? action.Defender : VerteidigerOhneNennung(state, action.Player);

    private bool TryValidateCombatOpeningSnapshot(MatchSnapshot.SnapshotState saved, out string? error)
    {
        error = "The snapshot contains invalid beginning of combat data or uses a different combat opening mode.";
        var marked = saved.ModuleCounters.TryGetValue(CombatOpeningMarker, out var marker);
        if (marked != _beginningOfCombat || marked && marker != 1) return false;

        var questions = saved.PendingDecisions.Where(d => d.AbilityId == DefenderChoice).ToArray();
        var combat = ParsePhaseContext(saved.PhaseContextJson ?? "") as MagicCombatContext;
        var opening = combat?.Current is CombatStep.BeginningOfCombatPriority or CombatStep.ChooseDefendingPlayer;
        if (opening && (!_beginningOfCombat || saved.Phase != nameof(MagicPhase.Combat))) return false;
        if (_beginningOfCombat && saved.Phase == nameof(MagicPhase.Combat) && (combat is null || !Enum.IsDefined(combat.Current) || combat.Current == CombatStep.None)) return false;
        if (opening || _beginningOfCombat && combat?.Current == CombatStep.DeclareAttackers)
        {
            if (combat is null || combat.AttackingPlayer != saved.ActivePlayer
                || combat.Attackers is not { Count: 0 } || combat.BlockingCreatures is not { Count: 0 }
                || combat.AttackBands is { Count: > 0 } || combat.NoAttackersDeclared || combat.DamageStepEntered
                || combat.UsesStrikeDamage || saved.Cards.Any(card => card.IsAttacking)) return false;
            var attacker = saved.Players.FirstOrDefault(player => player.Id == saved.ActivePlayer.Value);
            if (attacker is null) return false;
            var teammates = Teams.FirstOrDefault(team => team.Contains(saved.ActivePlayer));
            var opponents = saved.Players.Where(player => player.Id != attacker.Id && teammates?.Contains(new PlayerId(player.Id)) != true).ToArray();
            var live = opponents.Where(player => !player.HasLost).OrderBy(player => player.Id).ToArray();
            // CR 802.2: a multiplayer combat without shared team turns never chooses a defending player.
            var multipleDefenders = saved.TurnTeams is null && saved.Players.Count > 2;
            if (combat.Current == CombatStep.ChooseDefendingPlayer)
            {
                if (multipleDefenders || questions is not [var question] || saved.PendingDecisions.Count != 1 || saved.Stack.Count != 0
                    || combat.DefendingPlayer != PlayerId.None || saved.PriorityPlayer != PlayerId.None || saved.PriorityChainStart != PlayerId.None
                    || saved.PriorityPassedTwice || attacker.HasLost || live.Length < 2 || question.Id <= 0
                    || question.Player != saved.ActivePlayer || question.Kind != nameof(DecisionKind.ChooseOne) || question.Prompt != DefenderPrompt
                    || question.MinSelections != 1 || question.MaxSelections != 1 || question.RequiresOrdering
                    || question.MoveToZone is not null || question.TapOnArrival) return false;
                try
                {
                    var options = JsonSerializer.Deserialize<DecisionOption[]>(question.OptionsJson, PhaseContextJson);
                    if (options is null || !options.SequenceEqual(live.Select(player => DefenderOption(new PlayerId(player.Id), player.DisplayName)))) return false;
                }
                catch (JsonException) { return false; }
                error = null;
                return true;
            }
            if (!(multipleDefenders && combat.DefendingPlayer == PlayerId.None)
                && (combat.DefendingPlayer == PlayerId.None ? !attacker.HasLost && live.Length > 0
                    : !opponents.Any(player => player.Id == combat.DefendingPlayer.Value))) return false;
        }
        if (questions.Length != 0) return false;
        error = null;
        return true;
    }
}
