// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

internal sealed class TurnLandPlayInstruction(int amount, string text) : EffectComponent
{
    internal int Amount { get; } = amount;
    public override string Id => FormattableString.Invariant($"land_play:turn:{Amount}");
    public override string Describe() => text;
    public override void Resolve(EffectContext context) =>
        throw new InvalidOperationException("Turn land-play permissions must be recorded by Magic rules.");
}
