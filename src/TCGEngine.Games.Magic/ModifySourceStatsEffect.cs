// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>
/// "Nantuko Shade gets +1/+1 until end of turn" — an activation that pumps its own source.
/// </summary>
/// <remarks>
/// <para>
/// <see cref="ModifyStatsEffect"/> reads the first chosen target, because every pump spell names a
/// target. A shade's activation names nothing: the permanent activating the ability is the
/// recipient. Modelling it as a one-slot self target would ask the player to confirm the only
/// possible choice, which is a question the card never prints.
/// </para>
/// <para>
/// The continuous modifier is the same one the targeted pump writes, including the existing
/// turn-boundary expiry, so nothing about stat layering changes here.
/// </para>
/// </remarks>
public sealed class ModifySourceStatsEffect : EffectComponent
{
    public ModifySourceStatsEffect(int power, int toughness, string durationText = "until end of turn")
    {
        Power = power;
        Toughness = toughness;
        DurationText = durationText;
    }

    public int Power { get; }

    public int Toughness { get; }

    public string DurationText { get; }

    public override string Id => $"selfstats{Power:+#;-#}/{Toughness:+#;-#}";

    public override string Describe() => $"{Power:+#;-#;0}/{Toughness:+#;-#;0}";

    public override void Resolve(EffectContext ctx)
    {
        if (!ctx.Resolution.Source.IsValid || ctx.State.Cards.TryGet(ctx.Resolution.Source) is not { } card)
            return;

        var source = ctx.Resolution.Source.ToString();
        // Same expiry contract as the targeted stat change: the turn-boundary cleanup compares this
        // against the ending turn number.
        var expiresOnTurn = string.Equals(DurationText, "until end of turn", StringComparison.OrdinalIgnoreCase)
            ? ctx.State.TurnNumber
            : int.MaxValue;

        if (Power != 0)
            ctx.Runtime.AddCounterModifier(card.Id, new StatModifier("power", Power, source, expiresOnTurn));
        if (Toughness != 0)
            ctx.Runtime.AddCounterModifier(card.Id, new StatModifier("toughness", Toughness, source, expiresOnTurn));

        ctx.Log($"{MagicCardNames.Name(ctx, card)} gets {Power:+#;-#;0}/{Toughness:+#;-#;0} {DurationText}.");
    }
}
