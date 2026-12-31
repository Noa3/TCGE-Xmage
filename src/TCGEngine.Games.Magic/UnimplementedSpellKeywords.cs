// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using System.Text.RegularExpressions;
using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>
/// Keyword lines of an instant or sorcery that change how the spell is cast or what happens when it is cast or resolves, and that no
/// reader or rules module implements yet (Storm, Rebound, Retrace, Jump-start, ...; Epic is Enduring Ideal's own module). The whole-spell admission accepts a
/// registered program beside other lines, so a spell carrying one of these lines is refused instead of admitted with the keyword
/// silently ignored.
/// </summary>
internal static partial class UnimplementedSpellKeywords
{
    [GeneratedRegex(@"\A(?:Gravestorm|Ripple \d+|Cipher|Casualty X|Splice onto [A-Za-z]+[^()$]*)(?:\s*(?:<i>)?\([^()]*\)(?:</i>)?)?\z",
        RegexOptions.CultureInvariant)]
    private static partial Regex Line();

    internal static bool IsLine(string line) => Line().IsMatch(line.Trim());

    internal static bool Has(CardDefinition definition) => definition.OracleText.Split('$').Any(IsLine);
}
