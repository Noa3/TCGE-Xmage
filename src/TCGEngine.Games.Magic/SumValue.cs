// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>Adds signed dynamic values before an outer effect applies its nonnegative-result rule.</summary>
public sealed record SumValue : IDynamicValue
{
    public SumValue(IDynamicValue left, IDynamicValue right)
    {
        ArgumentNullException.ThrowIfNull(left);
        ArgumentNullException.ThrowIfNull(right);
        Left = left;
        Right = right;
    }

    public IDynamicValue Left { get; }
    public IDynamicValue Right { get; }

    public int Amount(MatchState state, AbilityResolution resolution) =>
        (int)Math.Clamp((long)Left.Amount(state, resolution) + Right.Amount(state, resolution), int.MinValue, int.MaxValue);

    public string Describe() => $"{Left.Describe()} plus {Right.Describe()}";
}
