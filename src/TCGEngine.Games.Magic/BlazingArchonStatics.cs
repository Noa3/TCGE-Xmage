// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>
/// "Creatures can't attack you." (Blazing Archon): while a source is on the battlefield,
/// creatures can't attack its controller.
/// </summary>
internal static class BlazingArchonStatics
{
    internal const string Line = "Creatures can't attack you.";

    internal static bool IsSource(CardDefinition definition) =>
        definition.OracleText.Split('$').Any(field => field.Trim() == Line);

    internal static bool IsLine(string line) => line.Trim() == Line;

    private static bool IsActiveSource(MatchState state, CardInstance source) =>
        MagicRules.HasPrintedAbilities(source)
        && state.TryGetPlayer(source.Controller, out var controller) && !controller.HasLost
        && IsSource(state.Cards.GetDefinition(source.Id));

    internal static bool Forbids(MatchState state, PlayerId defender) =>
        state.Battlefields.Any(source => source.Controller == defender && IsActiveSource(state, source));
}
