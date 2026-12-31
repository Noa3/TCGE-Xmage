// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using System.Globalization;
using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>
/// "Whenever you draw your second card each turn, ..." (CR 603.2): the cards each player drew this turn are module state
/// (snapshotted like Raid), counted in OnCardDrawn and cleared when the next turn begins.
/// </summary>
public sealed partial class MagicRules
{
    private const string DrawsThisTurnPrefix = "magic.draws-this-turn:";
    private readonly Dictionary<PlayerId, int> _drawsThisTurn = new();

    /// <summary>Counts the draw and collects the second-draw triggers when it was the player's second this turn.</summary>
    private void CollectSecondDrawTriggers(MatchState state, PlayerId player, CardInstanceId drawn, IEffectRuntime runtime)
    {
        // Opening hands and other draws outside a turn's steps (the untap step included) are not draws of a turn.
        if (state.Phase is not (nameof(MagicPhase.Upkeep) or nameof(MagicPhase.Draw) or nameof(MagicPhase.PrecombatMain)
                or nameof(MagicPhase.Combat) or nameof(MagicPhase.PostcombatMain) or nameof(MagicPhase.End) or nameof(MagicPhase.Cleanup)))
            return;
        var count = _drawsThisTurn[player] = _drawsThisTurn.GetValueOrDefault(player) + 1;
        state.Player(player).Resources.Set(InterveningIfGate.CardsDrawnTurnKey, count);
        // Sylvan Library: stamp the drawn card itself for this turn (turn-suffixed kind).
        if (state.Cards.TryGet(drawn) is { } drawnCard)
        {
            var stamp = new TurnBoundEffect(SylvanLibrary.DrawnKind(state.TurnNumber), null, state.TurnNumber);
            if (!drawnCard.TurnBound.Contains(stamp)) drawnCard.TurnBound.Add(stamp);
        }
        if (count != 2) return;
        foreach (var pending in _triggers.Collect(state, runtime, TriggerType.OnCardDrawn, $"{player} drew their second card this turn.",
                     controller: player, include: ExactTriggerFallback.SupportsSecondDrawTrigger))
        {
            _waitingTriggers.Add(pending);
            runtime.Log($"{pending.Controller} has a waiting trigger: {pending.Ability.Name}");
        }
        foreach (var opponent in state.OpponentsOf(player))
            foreach (var pending in _triggers.Collect(state, runtime, TriggerType.OnCardDrawn, $"{player} drew their second card this turn.",
                         controller: opponent.Id, include: ExactTriggerFallback.SupportsOpponentSecondDrawTrigger))
            {
                _waitingTriggers.Add(pending with { EventController = new EventController(player, CardInstanceId.None) });
                runtime.Log($"{pending.Controller} has a waiting trigger: {pending.Ability.Name}");
            }
    }

    private static string DrawsThisTurnKey(PlayerId player) => FormattableString.Invariant($"{DrawsThisTurnPrefix}{player.Value}");

    private void CaptureDrawsThisTurn(IDictionary<string, long> counters)
    {
        foreach (var (player, count) in _drawsThisTurn) counters.Add(DrawsThisTurnKey(player), count);
    }

    private void RestoreDrawsThisTurn(IReadOnlyDictionary<string, long> counters)
    {
        _drawsThisTurn.Clear();
        foreach (var pair in counters)
            if (pair.Key.StartsWith(DrawsThisTurnPrefix, StringComparison.Ordinal) && pair.Value is > 0 and < int.MaxValue
                && int.TryParse(pair.Key.AsSpan(DrawsThisTurnPrefix.Length), NumberStyles.None, CultureInfo.InvariantCulture, out var id))
                _drawsThisTurn[new PlayerId(id)] = (int)pair.Value;
    }
}
