// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>"Target creature gets +P/+T until end of turn. Another target creature gets +P/+T until
/// end of turn." (Consume Strength, Steal Strength): each pump applies to its own target slot.</summary>
internal sealed class PumpTwoTargetsEffect(int power1, int toughness1, int power2, int toughness2) : EffectComponent
{
    public override string Id => FormattableString.Invariant($"pump-two:{power1:+#;-#;0}/{toughness1:+#;-#;0}:{power2:+#;-#;0}/{toughness2:+#;-#;0}");
    public override string Describe() => $"target creature gets {power1:+#;-#;0}/{toughness1:+#;-#;0} and another target creature gets {power2:+#;-#;0}/{toughness2:+#;-#;0} until end of turn";

    public override void Resolve(EffectContext ctx)
    {
        if (ctx.TargetOrNull(0) is { } first)
            new ModifyStatsEffect(power1, toughness1, "until end of turn").ApplyTo(ctx, first);
        if (ctx.TargetOrNull(1) is { } second)
            new ModifyStatsEffect(power2, toughness2, "until end of turn").ApplyTo(ctx, second);
    }
}
