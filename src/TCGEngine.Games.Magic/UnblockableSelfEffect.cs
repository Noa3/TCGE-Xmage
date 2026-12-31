// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>Continuous self-restriction consumed by the blocker validator, not a resolving buff.</summary>
public sealed class UnblockableSelfEffect : EffectComponent
{
    public override string Id => "printed:cannot-be-blocked";
    public override string Describe() => "can't be blocked";
    public override void Resolve(EffectContext context) { }
}
