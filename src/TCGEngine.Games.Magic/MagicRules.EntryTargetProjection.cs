// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

public sealed partial class MagicRules
{
    /// <summary>Detached characteristic state used only to recompute saved target choices, never to execute effects.</summary>
    private MatchState? EntryTargetProjection(MatchSnapshot.SnapshotState snapshot)
    {
        if (snapshot.Cards.Select(card => card.Id).Distinct().Count() != snapshot.Cards.Count
            || snapshot.Players.Select(player => player.Id).Distinct().Count() != snapshot.Players.Count) return null;
        var state = new MatchState { TurnNumber = snapshot.TurnNumber, ActivePlayer = snapshot.ActivePlayer,
            PriorityPlayer = snapshot.PriorityPlayer, Phase = snapshot.Phase, PhaseContext = ParsePhaseContext(snapshot.PhaseContextJson ?? "") };
        foreach (var player in snapshot.Players)
            state.RegisterPlayer(new PlayerId(player.Id), player.DisplayName, player.StartingLife).HasLost = player.HasLost;
        // Shared team turns decide who is an active player (CR 805.4a), which target legality may read.
        if (snapshot.TurnTeams is { } teams)
            state.SetTurnTeams(teams.Select(team => team.Select(id => new PlayerId(id))));
        // Use the same merged definitions/keywords/abilities as a real match, not raw catalogue definitions.
        _pool.LoadInto(state.Cards);
        foreach (var card in snapshot.Cards)
        {
            if (card.Id <= 0 || string.IsNullOrEmpty(card.DefinitionId) || !state.Cards.TryGetDefinition(card.DefinitionId, out _)
                || card.Counters is null || card.StatModifiers is null || card.TurnBound is null || card.BlockedBy is null) return null;
            var instance = new CardInstance(new CardInstanceId(card.Id), card.DefinitionId, card.Zone, card.Owner, card.Controller)
            {
                IsFaceDown = card.IsFaceDown, IsTapped = card.IsTapped, IsToken = card.IsToken,
                HasSummoningSickness = card.HasSummoningSickness, TurnEnteredPlay = card.TurnEnteredPlay,
                Damage = card.Damage, PreventedDamage = card.PreventedDamage, AttackingPlayer = card.AttackingPlayer,
                IsAttacking = card.IsAttacking, HasBeenBlocked = card.HasBeenBlocked,
                AttachedTo = card.AttachedTo is { } host ? new CardInstanceId(host) : null,
            };
            instance.BlockedBy.AddRange(card.BlockedBy.Select(id => new CardInstanceId(id)));
            instance.Counters.AddRange(card.Counters.Select(counter => new Counter(counter.Type, counter.Amount)));
            instance.StatModifiers.AddRange(card.StatModifiers.Select(value => new StatModifier(value.Stat, value.Delta, value.Source, value.DurationTurns)));
            instance.TurnBound.AddRange(card.TurnBound.Select(value => value.ToEffect()));
            state.Cards.Add(instance);
        }
        return state;
    }
}
