// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>
/// "each opponent loses N life. You gain life equal to the life lost this way." (and "each other player"): the players
/// lose the life one after another, and the controller gains the total actually lost (CR 120.3, 119.3).
/// </summary>
internal sealed class DrainEachEffect(int amount, bool opponentsOnly) : EffectComponent
{
    internal DrainEachEffect(IDynamicValue amount, bool opponentsOnly) : this(0, opponentsOnly) => Value = amount;

    /// <summary>The fixed amount, or zero for a dynamic instruction; use Value during resolution.</summary>
    internal int Amount { get; } = amount;
    internal IDynamicValue Value { get; private set; } = new StaticValue(amount);
    internal bool OpponentsOnly { get; } = opponentsOnly;
    public override string Id => Value is StaticValue
        ? FormattableString.Invariant($"drain:{Amount}:{(OpponentsOnly ? "each-opponent" : "each-other-player")}")
        : $"drain:{Value.Describe()}:{(OpponentsOnly ? "each-opponent" : "each-other-player")}";
    public override string Describe() =>
        $"{(OpponentsOnly ? "each opponent" : "each other player")} loses {Value.Describe()} life; you gain life equal to the life lost this way";

    public override void Resolve(EffectContext context)
    {
        var amount = Math.Max(0, Value.Amount(context.State, context.Resolution));
        var opponents = context.Runtime.OpponentsOf(context.Controller).ToHashSet();
        var lost = 0L;
        foreach (var player in context.State.Players.Where(player => !player.HasLost && player.Id != context.Controller
                     && (!OpponentsOnly || opponents.Contains(player.Id))).Select(player => player.Id).ToArray())
        {
            var before = context.State.Player(player).Life;
            context.Runtime.LoseLife(player, amount);
            lost += Math.Max(0, before - context.State.Player(player).Life);
        }
        if (lost > 0) context.Runtime.GainLife(context.Controller, (int)Math.Min(int.MaxValue, lost));
    }
}
