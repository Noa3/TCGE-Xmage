// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>
/// "Sunweb can't block creatures with power 2 or less." — a printed, attacker-dependent block ban.
/// </summary>
/// <remarks>
/// A marker like <see cref="CannotBlockEffect"/>, consulted by <c>MagicRules.CanBlock</c> with the
/// named attacker. Only the printed "or less" wording is read; nothing here lifts a condition.
/// </remarks>
public sealed class CannotBlockPowerEffect : EffectComponent
{
    public CannotBlockPowerEffect(int limit) => Limit = limit;

    /// <summary>Attackers with power at or below this number cannot be blocked by this card.</summary>
    public int Limit { get; }

    public override string Id => $"cannot-block-power<={Limit}";

    public override string Describe() => $"can't block creatures with power {Limit} or less";

    public override void Resolve(EffectContext ctx) { }
}
