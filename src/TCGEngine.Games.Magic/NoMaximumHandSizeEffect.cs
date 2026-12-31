// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>A live source-bound game rule, consumed at the actual cleanup hand check.</summary>
public sealed class NoMaximumHandSizeEffect : EffectComponent
{
    public override string Id => "no_maximum_hand_size";
    public override string Describe() => "you have no maximum hand size";
    /// <summary>Whether a permanent's printed text has the whole line "You have no maximum hand size." (read on the battlefield).</summary>
    internal static bool IsLine(string oracleText) =>
        oracleText.Contains("no maximum hand size", StringComparison.Ordinal)
        && oracleText.Split('$').Any(field => field.Trim() == "You have no maximum hand size.");

    public override void Resolve(EffectContext ctx) =>
        ctx.Log("No maximum hand size is a continuous source-bound rule, not a one-shot hand change.");
}
