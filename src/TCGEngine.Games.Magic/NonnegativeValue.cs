// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>Clamps an instruction's computed amount without changing its underlying characteristic.</summary>
public sealed record NonnegativeValue : IDynamicValue
{
    public NonnegativeValue(IDynamicValue value)
    {
        ArgumentNullException.ThrowIfNull(value);
        Base = value;
    }

    public IDynamicValue Base { get; }
    // CR 107.1b: gaining a negative amount means zero, not the opposite instruction (losing life).
    public int Amount(MatchState state, AbilityResolution resolution) => Math.Max(0, Base.Amount(state, resolution));
    public string Describe() => Base.Describe();
}
