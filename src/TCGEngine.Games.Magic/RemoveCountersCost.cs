// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>"Remove N &lt;kind&gt; counters from ~" as an activation cost, paid from the source (CR 602.2b).</summary>
internal sealed record RemoveCountersCost(string Kind, int Count) : ICost
{
    public string ResourceType => string.Empty;
    public int Amount => 0;
    public string Describe() => Count == 1 ? $"remove a {Kind} counter" : $"remove {Count} {Kind} counters";

    internal bool CanPay(CardInstance source) => source.CounterTotal(Kind) >= Count;

    internal void Pay(CardInstance source)
    {
        var left = Count;
        foreach (var counter in source.Counters.Where(counter => counter.Type == Kind).ToArray())
        {
            if (left == 0) break;
            var taken = Math.Min(left, counter.Amount);
            counter.Add(-taken);
            left -= taken;
            if (counter.Amount == 0) source.Counters.Remove(counter);
        }
        if (left > 0) throw new InvalidOperationException("The counters must be available before paying this cost.");
    }
}
