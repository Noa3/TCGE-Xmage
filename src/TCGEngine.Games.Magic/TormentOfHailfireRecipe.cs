// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>"Repeat the following process X times. Each opponent loses 3 life unless they
/// sacrifice a nonland permanent or discards a card." (Torment of Hailfire): the repeat
/// process reads at the announced X; this gate joins the printed-cost support and
/// RequiresX (the Exsanguinate pattern).</summary>
internal static class TormentOfHailfireRecipe
{
    internal const string Text = "Repeat the following process X times. Each opponent loses 3 life unless they sacrifice a nonland permanent or discards a card.";

    // The official wording of the same sentence.
    private const string Current = "Repeat the following process X times. Each opponent loses 3 life unless that player sacrifices a nonland permanent of their choice or discards a card.";

    internal static string? Printed(string text) => text is Text or Current ? text : null;

    internal static bool Matches(CardDefinition definition) =>
        definition.Name == "Torment of Hailfire"
        && (definition.OracleText.Contains(Text, StringComparison.Ordinal) || definition.OracleText.Contains(Current, StringComparison.Ordinal));
}
