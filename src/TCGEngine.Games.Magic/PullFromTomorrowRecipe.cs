// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>"Draw X cards, then discard a card." (Pull from Tomorrow): the announced X scales the
/// draw only, so AnnouncedXSpell cannot own it (its checks require every X to share one
/// instruction shape and X = 0 to do nothing; the discard happens at every X). The interpreter
/// arm reads the draw from <see cref="AnnouncedXValue"/> instead.</summary>
internal static class PullFromTomorrowRecipe
{
    internal const string Text = "Draw X cards, then discard a card.";

    internal static bool Matches(CardDefinition definition) =>
        definition.Name == "Pull from Tomorrow"
        && definition.OracleText.Contains(Text, StringComparison.Ordinal);
}
