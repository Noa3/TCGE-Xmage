// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

public sealed partial class MagicRules
{
    // Synchronous execution bookkeeping only: a batch never spans an action, choice or snapshot.
    private DamageLifelinkBatch? _damageLifelinkBatch;

    private DamageLifelinkBatch BeginDamageLifelinkBatch(MatchState state, IEffectRuntime runtime,
        (CardInstanceId Source, PlayerId? Recipient)? sourceOverride = null)
    {
        var batch = new DamageLifelinkBatch(this, state, runtime, _damageLifelinkBatch) { SourceOverride = sourceOverride };
        _damageLifelinkBatch = batch;
        return batch;
    }

    private void RecordDamageLife(MatchState state, IEffectRuntime runtime,
        CardInstanceId source, PlayerId? recipient, int dealt)
    {
        if (_damageLifelinkBatch is { } batch) batch.Record(source, recipient, dealt);
        else GainDamageLife(state, runtime, recipient, dealt);
    }

    private int DealCombatDamageToPermanent(MatchState state, IEffectRuntime runtime,
        CardInstanceId source, CardInstanceId target, int amount, string description)
        => DealPermanentDamagePacket(state, runtime, source, target, amount, description, combat: true);

    private int DealPermanentDamagePacket(MatchState state, IEffectRuntime runtime,
        CardInstanceId source, CardInstanceId target, int amount, string description, bool combat = false)
    {
        var recipient = LifelinkRecipient(state, source);
        var dealt = DealSourceDamageToPermanent(state, runtime, source, target, amount, description, gainLife: false, combat: combat);
        RecordDamageLife(state, runtime, source, recipient, dealt);
        return dealt;
    }

    private sealed class DamageLifelinkBatch : IDisposable
    {
        private readonly MagicRules _owner;
        private readonly MatchState _state;
        private readonly IEffectRuntime _runtime;
        private readonly DamageLifelinkBatch? _previous;
        private readonly Dictionary<(CardInstanceId Source, PlayerId Recipient), long> _totals = new();
        private HashSet<(CardInstanceId Target, long Incarnation)>? _damageTriggerRecipients;

        public bool FirstDamageTo(CardInstanceId target, long incarnation) =>
            (_damageTriggerRecipients ??= new()).Add((target, incarnation));

        public (CardInstanceId Source, PlayerId? Recipient)? SourceOverride { get; init; }

        public DamageLifelinkBatch(MagicRules owner, MatchState state, IEffectRuntime runtime, DamageLifelinkBatch? previous)
        {
            _owner = owner; _state = state; _runtime = runtime; _previous = previous;
        }

        public void Record(CardInstanceId source, PlayerId? recipient, int dealt)
        {
            if (recipient is not { } player || dealt <= 0) return;
            var key = (source, player);
            _totals[key] = _totals.GetValueOrDefault(key) + dealt;
        }

        public void Flush()
        {
            _owner._damageLifelinkBatch = _previous;
            // One source's simultaneous damage to several recipients causes one life-gain event.
            // Different sources remain distinct even when their controller is the same player.
            foreach (var (key, amount) in _totals)
                GainDamageLife(_state, _runtime, key.Recipient, amount);
            _totals.Clear();
        }

        public void Dispose()
        {
            _owner._damageLifelinkBatch = _previous;
            // An exception must not turn an incomplete damage pass into an extra life-gain event.
            _totals.Clear();
        }
    }
}
