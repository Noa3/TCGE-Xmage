// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>The controller's current life divided by two, rounded up, evaluated at resolution.</summary>
public sealed record HalfControllerLifeRoundedUp : IDynamicValue
{
    public int Amount(MatchState state, AbilityResolution resolution)
    {
        // A negative result cannot cause negative life loss (CR 107.1b). Divide before adding
        // the remainder so Int32.MaxValue remains representable without overflowing life + 1.
        var life = Math.Max(0, state.Player(resolution.Controller).Life);
        return life / 2 + life % 2;
    }

    public string Describe() => "half your life, rounded up";
}
