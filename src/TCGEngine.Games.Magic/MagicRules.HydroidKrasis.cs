// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using System.Text.Json;
using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

public sealed partial class MagicRules
{
    private void CollectHydroidKrasisCast(MatchState state, CardDefinition definition, CardInstanceId source, IEffectRuntime runtime)
    {
        if (definition.Name != HydroidKrasisRecipe.Name || !VariableEntryCreatureRecipe.Accept(_pool, definition)
            || _pool.GetAbilities(definition) is not [TriggeredAbility ability]) return;
        var spell = state.Stack.LastOrDefault(entry => entry.Kind == StackItemKind.Spell && entry.SourceCard == source);
        if (spell is null || !ReferenceEquals(spell.Resolution.Ability, _pool.SpellEntryOf(definition.Id))
            || !XValue.TryRead(spell.Resolution.ChosenModes, out var x))
            throw new InvalidOperationException("The cast trigger has no original X spell announcement.");

        // The trigger exists after payment, not after entry. It keeps the original X even if
        // the spell leaves the stack before the trigger resolves (CR 113.7a / 603.3).
        var pending = _triggers.BindSelfCast(spell, ability);
        _waitingTriggers.Add(CaptureCounterSource(state, pending, x, spell.Id.Value));
        runtime.Log($"{pending.Controller} has a waiting trigger: {ability.Name}");
    }

    private bool ValidKrasisCastBinding(MatchSnapshot.SnapshotState state, CardDefinition definition, CounterSourceBinding binding,
        PlayerId controller, long? triggerStackId)
    {
        if (binding.CastStack is not { } castId || binding.LastKnown is not { } boundX
            || castId >= state.ModuleCounters.GetValueOrDefault(StackCounter)
            || triggerStackId is { } triggerId && castId >= triggerId
            || !VariableEntryCreatureRecipe.Accept(_pool, definition)) return false;
        var cast = state.Stack.FirstOrDefault(entry => entry.Id == castId);
        if (cast is null) return true; // The original spell may have been countered or otherwise removed.
        try
        {
            if (cast.Kind != StackItemKind.Spell || cast.SourceCard != binding.Source || cast.Controller != controller
                || !ReferenceEquals(ParseCardAbility(cast.AbilityJson), _pool.SpellEntryOf(definition.Id))
                || state.PendingPayments.Any(payment => payment.ResolutionId == cast.Ability)) return false;
            var plain = ResolutionSerializer.DeserializeResolution(cast.ResolutionJson, JsonSerializerOptions.Default);
            return plain is not null && XValue.TryRead(plain.ChosenModes, out var x) && x == boundX;
        }
        catch (Exception exception) when (exception is JsonException or ArgumentException) { return false; }
    }
}
