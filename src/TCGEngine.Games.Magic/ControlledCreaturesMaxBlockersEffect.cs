// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>
/// "Each creature you control can't be blocked by more than one creature." (Familiar Ground,
/// Yuan Shao): a static ceiling on how many creatures may block any one attacking creature its
/// controller controls. Read as a marker; the blocking rules query it.
/// </summary>
internal sealed class ControlledCreaturesMaxBlockersEffect(int maxBlockers) : EffectComponent
{
    internal int MaxBlockers { get; } = maxBlockers;

    public override string Id => $"controlled-creatures-max-blockers:{MaxBlockers}";
    public override string Describe() => $"creatures you control can't be blocked by more than {MaxBlockers} creature{(MaxBlockers == 1 ? "" : "s")}";
    public override void Resolve(EffectContext ctx) { }
}
