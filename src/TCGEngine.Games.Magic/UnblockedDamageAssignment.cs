// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>
/// "You may have ~ assign its combat damage as though it weren't blocked." (CR 510.1c): a blocked creature with this ability may
/// assign all its combat damage to the player it attacks instead of to its blockers. MagicRules offers that assignment besides the
/// ordinary ones and validates it (all to the player, none to the blockers).
/// </summary>
internal static class UnblockedDamageAssignment
{
    internal static bool IsLine(string name, string line)
    {
        var text = line.Trim();
        var shortName = name.Contains(',') ? name[..name.IndexOf(',')] : name;
        return text == $"You may have {name} assign its combat damage as though it weren't blocked."
            || text == $"You may have {shortName} assign its combat damage as though it weren't blocked."
            || text == "You may have this creature assign its combat damage as though it weren't blocked.";
    }

    internal static bool Has(CardDefinition definition) =>
        definition.HasType(MagicCardTypes.Creature) && definition.OracleText.Split('$').Any(line => IsLine(definition.Name, line));

    internal static bool Has(MatchState state, CardInstance card) =>
        !card.IsFaceDown && Has(state.Cards.GetDefinition(card.Id));
}
