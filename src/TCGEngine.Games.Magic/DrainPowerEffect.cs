// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>
/// "Target player activates a mana ability of each land they control. Then put
/// all mana from that player's mana pool into yours." (Drain Power): the
/// activations and the pool transfer run in the rules module
/// (MagicRules.DrainPowerResolve), which owns the land mana-ability queries.
/// </summary>
internal sealed class DrainPowerEffect : EffectComponent
{
    public override string Id => "drain-power";
    public override string Describe() =>
        "target player activates a mana ability of each land they control; put all mana from that player's pool into yours";

    public override void Resolve(EffectContext context) =>
        throw new InvalidOperationException("Drain Power must resolve through the Magic rules module.");
}

public sealed partial class MagicRules
{
    internal void DrainPowerResolve(EffectContext context)
    {
        var state = context.State;
        var runtime = context.Runtime;
        if (context.PlayerTargetOrNull(0) is not { } targetState || targetState.HasLost) return;
        var target = targetState.Id;

        // Each untapped land the target controls activates one of its tap-for-mana
        // abilities (the first current one; a land with several chooses among them in
        // a real game, here deterministically the first the rules would offer).
        var activated = 0;
        foreach (var land in state.Battlefields
                     .Where(card => card.Controller == target && !card.IsTapped
                         && HasCurrentType(state, card.Id, MagicCardTypes.Land)).ToArray())
        {
            var ability = GetCurrentActivatedAbilities(state, land)
                .FirstOrDefault(candidate => candidate.IsManaAbility
                    && candidate.Activation.All(cost => cost is TapCost));
            if (ability is null) continue;
            runtime.Tap(land.Id);
            var subContext = new EffectContext(state, target,
                new AbilityResolution(context.Resolution.Id, ability, land.Id, target, []), runtime);
            foreach (var effect in ability.Effects)
                EffectExecutor.Execute(effect, subContext);
            activated++;
        }

        // Then every point of mana in their pool moves into yours (plain and snow mana;
        // restricted spends tied to a spell or ability stay behind).
        var from = state.Player(target).Resources;
        var to = state.Player(context.Controller).Resources;
        foreach (var (key, amount) in from.Amounts.ToList())
        {
            if (amount <= 0 || !(MagicColorExtensions.FromResourceKey(key) is not null
                    || key.StartsWith("snow:", StringComparison.Ordinal))) continue;
            var beforeTo = to[key];
            from.Set(key, 0);
            to.Add(key, amount);
            runtime.Emit(new ResourceChangedEvent(target, key, amount, 0));
            runtime.Emit(new ResourceChangedEvent(context.Controller, key, beforeTo, beforeTo + amount));
        }
        runtime.Log(FormattableString.Invariant(
            $"{target} activated mana abilities of {activated} land(s); all mana in their pool moves to {context.Controller}."));
    }
}
