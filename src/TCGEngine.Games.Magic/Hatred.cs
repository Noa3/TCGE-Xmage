// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

internal static class BattleAtTheBridgeRecipe
{
    /// <summary>"Target creature gets -X/-X until end of turn. You gain X life." with an announced
    /// mana X (improvise taps pay part of it through the ordinary improvise path).</summary>
    internal static bool Matches(CardDefinition definition) =>
        definition.Name == "Battle at the Bridge"
        && definition.OracleText.Contains("Target creature gets -X/-X until end of turn. You gain X life.", StringComparison.Ordinal);
}

/// <summary>"Target creature gets +X/+0 until end of turn" for the X announced at casting (Hatred:
/// paid with life, the ToxicDeluge additional-cost shape).</summary>
internal sealed class AnnouncedXPumpEffect(int powerPerX, int toughnessPerX) : EffectComponent
{
    public override string Id => FormattableString.Invariant($"announced-x-pump:{powerPerX:+#;-#;0}/{toughnessPerX:+#;-#;0}");
    public override string Describe() => $"target creature gets +X per X ({powerPerX:+#;-#;0}/{toughnessPerX:+#;-#;0} each) until end of turn";

    public override void Resolve(EffectContext ctx)
    {
        var x = XValue.TryRead(ctx.Resolution.ChosenModes, out var announced) ? announced : 0;
        if (x <= 0 || ctx.TargetOrNull(0) is not { } target) return;
        new ModifyStatsEffect(x * powerPerX, x * toughnessPerX, "until end of turn").ApplyTo(ctx, target);
    }
}
