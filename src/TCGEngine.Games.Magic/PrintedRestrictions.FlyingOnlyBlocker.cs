// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

public static partial class PrintedRestrictions
{
    public static bool IsFlyingOnlyBlockerLine(string line, string cardName)
    {
        var text = line.Trim();
        return text.Equals(cardName + " can block only creatures with flying.", StringComparison.OrdinalIgnoreCase)
            || text.Equals(cardName + " can only block creatures with flying.", StringComparison.OrdinalIgnoreCase)
            || text.Equals("This creature can block only creatures with flying.", StringComparison.OrdinalIgnoreCase)
            || text.Equals("This creature can only block creatures with flying.", StringComparison.OrdinalIgnoreCase);
    }

    public static bool CanBlockOnlyFlying(string text, string cardName) =>
        text.Split('$').Any(line => IsFlyingOnlyBlockerLine(line, cardName));
}

/// <summary>Printed continuous restriction; enforced against the attacker's current Flying at declaration.</summary>
public sealed class FlyingOnlyBlockerEffect : EffectComponent
{
    public override string Id => "printed:block-only-flying";
    public override string Describe() => "can block only creatures with flying";
    public override void Resolve(EffectContext context) { }
}
