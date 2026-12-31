// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>
/// "~ gains indestructible until end of turn. Tap it." (Underrealm Lich) beside the hexproof form: the source gains the
/// keyword until end of turn, then the source becomes tapped (both instructions of one activation, CR 608.2c).
/// </summary>
internal static class SelfGrantThenTap
{
    private static readonly (string Tail, string Keyword)[] Tails =
    [
        (" gains indestructible until end of turn. Tap it.", MagicKeywords.Indestructible),
    ];

    internal static (IReadOnlyList<ITargetSpec> Targets, IReadOnlyList<IEffect> Effects)? Read(string body, string name, Func<string, string, bool> isSelf)
    {
        foreach (var (tail, keyword) in Tails)
            if (body.EndsWith(tail, StringComparison.Ordinal)
                && (isSelf(body[..^tail.Length], name) || body[..^tail.Length] == "This creature"))
                return ([], [new GrantSourceKeywordEffect(keyword), new TapSourceEffect()]);
        return null;
    }
}
