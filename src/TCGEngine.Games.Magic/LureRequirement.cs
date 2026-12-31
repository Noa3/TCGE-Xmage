// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>
/// "All creatures able to block ~ do so." and "All creatures able to block enchanted creature do so." (CR 509.1c): a blocking
/// requirement for every creature the defending player controls that could block that attacker. MagicRules.PlanRequiredBlocks
/// counts these requirements and refuses a declaration that obeys fewer of them than it could.
/// </summary>
internal static class LureRequirement
{
    internal const string MustBeBlockedThisTurnKind = "magic.must-be-blocked-this-turn";

    internal static bool IsOwnLine(string name, string line)
    {
        var text = line.Trim();
        var shortName = name.Contains(',') ? name[..name.IndexOf(',')] : name;
        return text == $"All creatures able to block {name} do so." || text == $"All creatures able to block {shortName} do so."
            || text == "All creatures able to block this creature do so.";
    }

    internal const string AuraLine = "All creatures able to block enchanted creature do so.";

    internal static bool Has(CardDefinition definition) =>
        definition.HasType(MagicCardTypes.Creature) && definition.OracleText.Split('$').Any(line => IsOwnLine(definition.Name, line));

    internal static bool IsOwnMustBeBlockedLine(string name, string line)
    {
        var text = line.Trim();
        var shortName = name.Contains(',') ? name[..name.IndexOf(',')] : name;
        return text == $"{name} must be blocked if able." || text == $"{shortName} must be blocked if able."
            || text == "This creature must be blocked if able." || text == "this creature must be blocked if able.";
    }

    internal static bool HasMustBeBlocked(CardDefinition definition) =>
        definition.HasType(MagicCardTypes.Creature) && definition.OracleText.Split('$').Any(line => IsOwnMustBeBlockedLine(definition.Name, line));

    /// <summary>The attacker has the lure requirement: its own line, or an Aura with the line attached to it.</summary>
    internal static bool Applies(MatchState state, CardInstance attacker) =>
        attacker.TurnBound.Any(effect => effect.Kind == LureUntilEndOfTurnEffect.Kind)
        || !attacker.IsFaceDown && Has(state.Cards.GetDefinition(attacker.Id))
        || state.Battlefields.Any(aura => aura.AttachedTo == attacker.Id && !aura.IsFaceDown
            && state.Cards.GetDefinition(aura.Id) is var definition && definition.HasType(MagicCardTypes.Enchantment)
            && definition.OracleText.Split('$').Any(line => line.Trim() == AuraLine));

    /// <summary>The attacker must be blocked by at least one able creature (CR 509.1c).</summary>
    internal static bool MustBeBlocked(MatchState state, CardInstance attacker) =>
        attacker.TurnBound.Any(effect => effect.Kind == MustBeBlockedThisTurnKind && effect.ExpiresOnTurn == state.TurnNumber)
        || !attacker.IsFaceDown && HasMustBeBlocked(state.Cards.GetDefinition(attacker.Id))
        || state.Battlefields.Any(aura => aura.AttachedTo == attacker.Id && !aura.IsFaceDown
            && state.Cards.GetDefinition(aura.Id) is var definition && definition.HasType(MagicCardTypes.Enchantment)
            // Predatory Impetus: "Enchanted creature gets +3/+3, must be blocked if able, and is goaded."
            && GenericAura.Of(definition)?.MustBeBlocked == true);
}
