// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using System.Globalization;
using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

public sealed partial class MagicRules
{
    private const string ExtraTurnAnchorKey = "magic.extra-turn-anchor";
    private const string ExtraTurnQueueCountKey = "magic.extra-turn-count";
    private const string ExtraTurnQueuePrefix = "magic.extra-turn-queue:";
    private readonly List<PlayerId> _extraTurns = new();
    private PlayerId? _extraTurnRotationAnchor;

    private static string ExtraTurnQueueKey(int slot) => FormattableString.Invariant($"{ExtraTurnQueuePrefix}{slot}");
    private static string ExtraTurnPaymentKey(long entry) => FormattableString.Invariant($"magic.self-extra-turn-payment:{entry}");

    private void ScheduleExtraTurn(EffectContext context)
    {
        if (context.State.Player(context.Controller).HasLost) return;
        _extraTurns.Add(context.Controller);
        context.Log($"{context.Controller} takes an extra turn after this one.");
    }

    private void ScheduleTargetPlayerExtraTurn(EffectContext context)
    {
        if (context.PlayerTargetOrNull(0) is not { HasLost: false } player) return;
        _extraTurns.Add(player.Id);
        context.Log($"{player.Id} takes an extra turn after this one.");
    }

    /// <summary>Turns a player will skip when their rotation seat comes up ("you skip your next turn").</summary>
    internal const string SkipTurnsKey = "magic.skip-turns";

    private static bool ExtraTurnReplacementSkips(MatchState state, PlayerId player) =>
        state.Battlefields.Any(card => !card.IsFaceDown
            && state.Cards.GetDefinition(card.Id).OracleText.Split('$').Any(field =>
                field.Trim() == "If a player would begin an extra turn, that player skips that turn instead."
                || field.Trim() == "If an opponent would begin an extra turn, that player skips that turn instead."
                    && card.Controller != player));

    private PlayerId TakeNextTurn(MatchState state, IEffectRuntime runtime)
    {
        // CR 500.7: newest insertion first. The last regular turn, not the last beneficiary,
        // determines where normal rotation resumes. CR 805.8: with shared team turns the player's
        // team takes the extra turn, and teams take the regular turns.
        while (_extraTurns.Count > 0)
        {
            var player = _extraTurns[^1];
            _extraTurns.RemoveAt(_extraTurns.Count - 1);
            if (state.Player(player).HasLost) continue;
            // Ugin's Nexus / Trouble in Pairs: the extra turn is skipped instead of taken.
            if (ExtraTurnReplacementSkips(state, player))
            {
                runtime.Log($"{player} skips the extra turn.");
                continue;
            }
            // A Time Vault skip chosen for this beginning consumes the extra turn unfilled.
            if (state.Player(player).Resources[TimeVaultSkip.SkipTurnKey] > 0)
            {
                state.Player(player).Resources.Add(TimeVaultSkip.SkipTurnKey, -1);
                runtime.Log($"{player} skips their turn.");
                continue;
            }
            _extraTurnRotationAnchor ??= state.ActivePlayer;
            _takenExtraTurn = (player, _extraTurns.Count(seat => seat == player));
            return TurnSeatOf(state, player);
        }
        _takenExtraTurn = null;
        var next = NextTurnSeat(state, _extraTurnRotationAnchor ?? state.ActivePlayer);
        _extraTurnRotationAnchor = null;
        // Skipped regular turns (Wormfang Manta, Eater of Days, a chosen Time Vault skip):
        // the seat's turn simply never happens.
        while (state.Player(next).Resources[SkipTurnsKey] > 0 || state.Player(next).Resources[TimeVaultSkip.SkipTurnKey] > 0)
        {
            if (state.Player(next).Resources[SkipTurnsKey] > 0) state.Player(next).Resources.Add(SkipTurnsKey, -1);
            else state.Player(next).Resources.Add(TimeVaultSkip.SkipTurnKey, -1);
            runtime.Log($"{next} skips their turn.");
            var following = NextTurnSeat(state, next);
            if (following == next) break;
            next = following;
        }
        return next;
    }

    private void CaptureExtraTurnCounters(IDictionary<string, long> counters)
    {
        if (_extraTurnRotationAnchor is { } anchor) counters[ExtraTurnAnchorKey] = anchor.Value;
        if (_extraTurns.Count != 0) counters[ExtraTurnQueueCountKey] = _extraTurns.Count;
        for (var i = 0; i < _extraTurns.Count; i++) counters[ExtraTurnQueueKey(i)] = _extraTurns[i].Value;
    }

    private void CaptureExtraTurnPayments(MatchState state, IDictionary<string, long> counters)
    {
        foreach (var entry in state.Stack.Where(entry => SelfExtraTurnRecipe.IsProgram(entry.Resolution.Ability)))
            CaptureFixedSpellPayment(entry, counters, ExtraTurnPaymentKey(entry.Id.Value));
    }

    private static bool TryReadExtraTurnCounters(IReadOnlyDictionary<string, long> counters, out PlayerId? anchor, out PlayerId[] queued)
    {
        anchor = null;
        queued = [];
        if (counters.TryGetValue(ExtraTurnAnchorKey, out var rotationAnchor))
        {
            if (rotationAnchor is < 0 or > int.MaxValue) return false;
            anchor = new PlayerId((int)rotationAnchor);
        }
        var slots = counters.Where(pair => pair.Key.StartsWith(ExtraTurnQueuePrefix, StringComparison.Ordinal)).ToArray();
        // Ordinary snapshots do not carry extra-turn fields. Once a queue exists, a missing
        // final slot must not be mistaken for a legitimately shorter sequence of turns.
        if (counters.GetValueOrDefault(ExtraTurnQueueCountKey) != slots.Length) return false;
        var result = new PlayerId[slots.Length];
        foreach (var (key, value) in slots)
        {
            if (value is < 0 or > int.MaxValue
                || !int.TryParse(key.AsSpan(ExtraTurnQueuePrefix.Length), NumberStyles.None, CultureInfo.InvariantCulture, out var slot)
                || slot < 0 || slot >= slots.Length || key != ExtraTurnQueueKey(slot)) return false;
            result[slot] = new PlayerId((int)value);
        }
        queued = result;
        return true;
    }

    private static bool ValidateExtraTurnSnapshot(MatchSnapshot.SnapshotState state, out string? error)
    {
        if (TryReadExtraTurnCounters(state.ModuleCounters, out var anchor, out var queued)
            && (anchor is null || state.Players.Any(player => player.Id == anchor.Value.Value))
            && queued.All(id => state.Players.Any(player => player.Id == id.Value && !player.HasLost)))
        {
            error = null;
            return true;
        }
        error = "The Magic snapshot contains an invalid extra-turn sequence.";
        return false;
    }

    private void RestoreExtraTurnCounters(IReadOnlyDictionary<string, long> counters)
    {
        _extraTurns.Clear();
        _extraTurnRotationAnchor = null;
        if (!TryReadExtraTurnCounters(counters, out var anchor, out var queued)) return;
        _extraTurnRotationAnchor = anchor;
        _extraTurns.AddRange(queued);
    }
}

/// <summary>"Target player takes an extra turn after this one." (CR 500.7): scheduled by MagicRules for the targeted player.</summary>
internal sealed class TargetPlayerExtraTurnInstruction : EffectComponent
{
    public override string Id => "magic:target-player-extra-turn";
    public override string Describe() => "target player takes an extra turn after this one";
    public override void Resolve(EffectContext context) =>
        throw new InvalidOperationException("Extra turns must be scheduled by the Magic turn sequence.");
}

/// <summary>"You skip your next turn" / "you skip your next two turns" (CR 500.13): the controller's
/// next turns in the rotation are skipped when their seat comes up (MagicRules.TakeNextTurn).</summary>
internal sealed class SkipNextTurnsEffect(int count) : EffectComponent
{
    internal int Count { get; } = count;
    public override string Id => $"magic:skip-next-turns:{Count}";
    public override string Describe() => Count == 1 ? "you skip your next turn" : $"you skip your next {Count} turns";

    public override void Resolve(EffectContext ctx)
    {
        ctx.State.Player(ctx.Controller).Resources.Add(MagicRules.SkipTurnsKey, Count);
        ctx.Log($"{ctx.Controller} skips their next {Count} turn{(Count == 1 ? "" : "s")}.");
    }
}
