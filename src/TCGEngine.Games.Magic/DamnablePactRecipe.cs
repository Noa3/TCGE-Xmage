// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>"Target player draws X cards and loses X life." (Damnable Pact): the announced X
/// scales both instructions, read from <see cref="AnnouncedXValue"/> by the interpreter arm;
/// this gate joins the printed-cost support and RequiresX (the Pull from Tomorrow pattern).</summary>
internal static class DamnablePactRecipe
{
    internal const string Text = "Target player draws X cards and loses X life.";

    internal static bool Matches(CardDefinition definition) =>
        definition.Name == "Damnable Pact"
        && definition.OracleText.Contains(Text, StringComparison.Ordinal);
}
