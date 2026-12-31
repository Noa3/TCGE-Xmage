// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>"Each opponent loses two times X life. You gain life equal to the life lost this
/// way." (Debt to the Deathless): DrainEachEffect over twice the announced X; this gate
/// joins the printed-cost support and RequiresX (the Exsanguinate pattern).</summary>
internal static class DebtToTheDeathlessRecipe
{
    internal const string Text = "Each opponent loses two times X life. You gain life equal to the life lost this way.";

    internal static bool Matches(CardDefinition definition) =>
        definition.Name == "Debt to the Deathless"
        && definition.OracleText.Contains(Text, StringComparison.Ordinal);
}
