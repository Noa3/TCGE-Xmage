// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>
/// "Except for creatures named Akron Legionnaire and artifact creatures, creatures you control can't attack."
/// While this source is on the battlefield, other controlled creatures that are neither named Akron Legionnaire
/// nor artifact creatures can't attack.
/// </summary>
internal static class AkronLegionnaireStatics
{
    internal const string LineText = "Except for creatures named Akron Legionnaire and artifact creatures, creatures you control can't attack.";

    internal static bool IsLine(string line) => line.Trim() == LineText;

    internal static bool IsSource(CardDefinition definition) =>
        definition.OracleText.Split('$').Any(field => IsLine(field));

    internal static bool ForbidsAttack(MatchState state, CardInstance card)
    {
        var definition = state.Cards.GetDefinition(card.Id);
        if (definition.Name == "Akron Legionnaire") return false;
        if (MagicRules.HasCurrentType(state, card.Id, MagicCardTypes.Artifact)) return false;
        return state.Battlefields.Any(other => other.Controller == card.Controller && !other.IsFaceDown
            && MagicRules.HasPrintedAbilities(other) && IsSource(state.Cards.GetDefinition(other.Id)));
    }
}
