// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

namespace TCGEngine.Games.Magic;

/// <summary>Explicit optional room policies; automatic uses the current London procedure.</summary>
public static class MagicMulligans
{
    public const string OptionKey = "magic.mulligan";
    public static IReadOnlyList<string> All { get; } = new[] { "auto", "london", "vancouver", "paris", "none" };
    public static bool IsValid(string? value) => value is not null && All.Contains(value, StringComparer.Ordinal);
    public static int Code(string value) => value switch
    {
        "auto" or "london" => 1,
        "vancouver" => 2,
        "paris" => 3,
        "none" => 0,
        _ => throw new ArgumentException("Unknown Magic mulligan rule.", nameof(value)),
    };
}
