// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>
/// "Counter target spell unless its controller pays {X}." at an announced X (Clash of Wills,
/// Logic Knot, Condescend with its Scry 2 tail): SpellInterpreter.WithCounterUnlessPay reads
/// the program; AnnouncedXSpell cannot own it because its text carries a braced {X} the
/// announced-X candidate check refuses, exactly like Power Sink.
/// </summary>
internal static class CounterUnlessPayRecipe
{
    internal static bool Matches(CardDefinition definition) =>
        definition.OracleText.Contains("Counter target spell unless its controller pays {X}", StringComparison.Ordinal)
        && definition.PrintedManaCost?.Contains("{X}", StringComparison.Ordinal) == true;
}
