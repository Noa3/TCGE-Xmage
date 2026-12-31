// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>A fixed resolution-time group of opposing creatures receives temporary additive stats.</summary>
public sealed class ModifyOpponentCreatureStatsEffect : EffectComponent
{
    public ModifyOpponentCreatureStatsEffect(int power, int toughness) { Power = power; Toughness = toughness; }
    public int Power { get; }
    public int Toughness { get; }
    public override string Id => $"opponent_creature_stats:{Power}:{Toughness}:until_eot";
    public override string Describe() => $"creatures your opponents control get {Power:+#;-#;0}/{Toughness:+#;-#;0} until end of turn";

    public override void Resolve(EffectContext ctx)
    {
        var opponents = ctx.Runtime.OpponentsOf(ctx.Controller).ToHashSet();
        var recipients = ctx.State.Battlefields.Where(card => opponents.Contains(card.Controller)
            && MagicRules.HasCurrentType(ctx.State, card.Id, MagicCardTypes.Creature))
            .Select(card => card.Id).ToArray();
        var source = ctx.Resolution.Source.IsValid ? ctx.Resolution.Source.ToString() : "effect";
        // Freeze membership before applying the whole group; ordinary post-resolution SBA handles death.
        foreach (var id in recipients)
        {
            if (Power != 0) ctx.Runtime.AddCounterModifier(id, new StatModifier("power", Power, source, ctx.State.TurnNumber));
            if (Toughness != 0) ctx.Runtime.AddCounterModifier(id, new StatModifier("toughness", Toughness, source, ctx.State.TurnNumber));
        }
        ctx.Log($"Applied temporary opposing-creature stats to {recipients.Length} permanent(s).");
    }
}
