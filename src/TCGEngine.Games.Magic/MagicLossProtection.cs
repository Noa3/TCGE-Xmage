// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>Unconditional printed static loss protection from active, face-up permanents.</summary>
internal static class MagicLossProtection
{
    private static readonly string[] PermanentTypes = ["Creature", "Artifact", "Enchantment", "Land", "Planeswalker", "Battle"];

    internal static bool HasPermanentType(IEnumerable<string> types) =>
        types.Any(type => PermanentTypes.Contains(type, StringComparer.OrdinalIgnoreCase));

    internal static bool IsStaticProtectionLine(string line) =>
        line.Replace('\u2019', '\'').Trim() is "You can't lose the game." or
            "You can't lose the game and your opponents can't win the game.";

    public static bool PreventsGameLoss(MatchState state, PlayerId player)
    {
        if (!state.TryGetPlayer(player, out var controller) || controller.HasLost)
            return false;

        foreach (var card in state.Cards.All())
        {
            if (card.Zone.Kind != ZoneKind.Battlefield || card.IsFaceDown || card.Controller != player)
                continue;
            if (!state.Cards.TryGetDefinition(card.DefinitionId, out var definition)
                || !HasPermanentType(definition.Types))
                continue;

            var text = string.IsNullOrWhiteSpace(definition.OracleText)
                ? definition.RulesText : definition.OracleText;
            foreach (var line in text.Split(['\n', '$'], StringSplitOptions.TrimEntries))
            {
                // Whole ability lines only: do not turn conditional or temporary instructions into static protection.
                if (IsStaticProtectionLine(line))
                    return true;
            }
        }
        return false;
    }
}
