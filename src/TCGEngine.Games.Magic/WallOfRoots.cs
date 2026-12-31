// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>"Put a &lt;stats&gt; counter on ~" as an activation cost, paid from the source
/// (Wall of Roots's -0/-1): the counter lands as the cost is paid; the stat-counter sum in
/// MagicRules.StatCounters reads any "+A/-B" shaped type, so -0/-1 already costs toughness.</summary>
internal sealed record PutSelfCounterCost(string CounterType) : ICost
{
    public string ResourceType => string.Empty;
    public int Amount => 0;
    public string Describe() => $"put a {CounterType} counter on this permanent";

    internal void Pay(MatchState state, CardInstance source, IEffectRuntime runtime) =>
        runtime.AddCounter(source.Id, CounterType, 1);
}
