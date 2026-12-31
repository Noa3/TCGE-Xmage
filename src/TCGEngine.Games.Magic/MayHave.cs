// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using System.Text.RegularExpressions;

namespace TCGEngine.Games.Magic;

/// <summary>
/// "you may have it deal 1 damage to any target" / "you may have that player lose 1 life" / "you may have target opponent
/// discard a card": after "you may", "have &lt;subject&gt; &lt;base verb&gt; ..." is the same instruction as "&lt;subject&gt;
/// &lt;verb&gt;s ...", so the optional body is read in that form.
/// </summary>
internal static partial class MayHave
{
    [GeneratedRegex(@"\Ahave (?<subject>it|~|this creature|this permanent|that player|that creature|each opponent|target player|target opponent|an opponent|[A-Z][^ ]*(?: [A-Za-z',-]+){0,5}?) (?<verb>deal|lose|gain|discard|put|draw|mill|sacrifice|fight|get|become|return|create|exile|search|reveal|shuffle|tap|untap)(?<rest> .+)\z", RegexOptions.CultureInvariant)]
    private static partial Regex Have();

    internal static string? Rewrite(string text)
    {
        if (Have().Match(text) is not { Success: true } match) return null;
        var verb = match.Groups["verb"].Value;
        var conjugated = verb.EndsWith("ch", System.StringComparison.Ordinal) || verb.EndsWith("sh", System.StringComparison.Ordinal)
            ? verb + "es" : verb + "s";
        return match.Groups["subject"].Value + " " + conjugated + match.Groups["rest"].Value;
    }
}
