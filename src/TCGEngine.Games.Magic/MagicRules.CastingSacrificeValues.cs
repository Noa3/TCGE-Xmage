// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

public sealed partial class MagicRules
{
    private sealed record CastingSacrificeValue(long Resolution, long Source, int Controller, int SourceOwner, long Victim, int Amount);
    private readonly Dictionary<long, CastingSacrificeValue> _castingSacrificeValues = new();

    private void CaptureCastingSacrificeValue(MatchState state, CardInstanceId source, CardDefinition definition, IReadOnlyList<CardInstanceId> victims)
    {
        var usesPower = AdditionalSacrificeDamageRecipe.UsesSacrificedPower(definition.Name);
        if (!usesPower && !SacrificeManaValueDrawRecipe.Knows(definition.Name)) return;
        var entry = state.Stack.Single(item => item.SourceCard == source && item.Kind == StackItemKind.Spell);
        var victim = state.Cards.Get(victims.Single());
        // Capture before the move clears concealment/counters or the original permanent ceases to exist.
        var amount = usesPower ? Math.Max(0, PowerOf(state, victim)) : checked((int)MagicPermanentManaValue.Of(state, victim));
        _castingSacrificeValues.Add(entry.Resolution.Id.Value, new(entry.Resolution.Id.Value, source.Value, entry.Controller.Value,
            state.Cards.Get(source).Owner.Value, victim.Id.Value, amount));
    }
    private void ExecuteCastingSacrificeValueLife(EffectContext context)
    {
        if (!SacrificeManaValueDrawRecipe.IsProgram(context.Resolution.Ability))
            throw new InvalidOperationException("The resolving sacrifice-value program has no matching paid cost observation.");
        var amount = PaidCastingSacrificeAmount(context);
        context.Runtime.GainLife(context.Controller, amount);
        context.Log($"{context.Controller} gains {amount} life from the paid sacrifice's mana value.");
    }

    private int PaidCastingSacrificeAmount(EffectContext context)
    {
        if (!_castingSacrificeValues.TryGetValue(context.Resolution.Id.Value, out var paid)
            || paid.Source != context.Resolution.Source.Value || paid.Controller != context.Controller.Value)
            throw new InvalidOperationException("The resolving sacrifice-value program has no matching paid cost observation.");
        return paid.Amount;
    }

    private void RetireCastingSacrificeValue(CardInstanceId source, ZoneId from)
    {
        if (from.Kind != ZoneKind.Stack || _castingSacrificeValues.Count == 0) return;
        foreach (var key in _castingSacrificeValues.Where(pair => pair.Value.Source == source.Value).Select(pair => pair.Key).ToArray())
            _castingSacrificeValues.Remove(key);
    }
}
