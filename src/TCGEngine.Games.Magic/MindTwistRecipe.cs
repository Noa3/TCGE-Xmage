// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>"Target player discards X cards at random." (Mind Twist, Mind Shatter): like Pull
/// from Tomorrow, the announced X cannot ride AnnouncedXSpell (its per-X programs are not
/// printed rows), so the interpreter arm reads the discard count from
/// <see cref="AnnouncedXValue"/> and this gate joins the printed-cost support and RequiresX.</summary>
internal static class MindTwistRecipe
{
    internal const string Text = "Target player discards X cards at random.";

    internal static bool Matches(CardDefinition definition) =>
        definition.Name is "Mind Twist" or "Mind Shatter"
        && definition.OracleText.Contains(Text, StringComparison.Ordinal);
}
