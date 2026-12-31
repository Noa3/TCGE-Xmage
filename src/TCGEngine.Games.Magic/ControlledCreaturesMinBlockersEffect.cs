// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>"Each creature you control can't be blocked except by two or more creatures."
/// (Goblin War Drums): a static floor on how many creatures must block any one attacking
/// creature its controller controls.</summary>
internal sealed class ControlledCreaturesMinBlockersEffect(int minBlockers) : EffectComponent
{
    internal int MinBlockers { get; } = minBlockers;

    public override string Id => $"controlled-creatures-min-blockers:{MinBlockers}";
    public override string Describe() => $"creatures you control can't be blocked except by {MinBlockers} or more creatures";
    public override void Resolve(EffectContext ctx) { }
}
