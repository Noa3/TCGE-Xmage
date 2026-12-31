// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>
/// Printed restrictions on casting (CR 101.2, 604.1) checked when a spell is cast or an ability activated:
/// "Your opponents can't cast spells during your turn.", Grand Abolisher's "During your turn, your opponents can't cast spells or
/// activate abilities of artifacts, creatures, or enchantments." and "Each player can't cast more than one spell each turn."
/// </summary>
internal static class CastRestrictions
{
    internal const string OpponentsNoSpells = "Your opponents can't cast spells during your turn.";
    internal const string Abolisher = "During your turn, your opponents can't cast spells or activate abilities of artifacts, creatures, or enchantments.";
    internal const string OneSpellEach = "Each player can't cast more than one spell each turn.";

    internal static bool IsLine(string line) => line.Trim() is OpponentsNoSpells or Abolisher or OneSpellEach;

    private static IEnumerable<(CardInstance Source, string Line)> Lines(MatchState state) =>
        state.Battlefields.Where(card => !card.IsFaceDown)
            .SelectMany(card => state.Cards.GetDefinition(card.Id).OracleText is var text && text.Contains("can't ", StringComparison.Ordinal)
                ? text.Split('$').Select(line => line.Trim()).Where(IsLine).Select(line => (card, line)) : []);

    /// <summary>Why this player may not cast a spell now, or null.</summary>
    internal static string? SpellError(MatchState state, PlayerId player)
    {
        foreach (var (source, line) in Lines(state))
        {
            if (line is OpponentsNoSpells or Abolisher && source.Controller != player && state.IsActivePlayer(source.Controller))
                return "An opponent's permanent forbids casting spells during its controller's turn.";
            if (line == OneSpellEach && SpellCastCounts.OfPlayer(state, player, false, state.TurnNumber) >= 1)
                return "Each player can't cast more than one spell each turn.";
        }
        return null;
    }

    /// <summary>Why this player may not activate an ability of this permanent now, or null (Grand Abolisher).</summary>
    internal static string? ActivationError(MatchState state, PlayerId player, CardInstance permanent)
    {
        if (permanent.Zone.Kind != ZoneKind.Battlefield) return null;
        foreach (var (source, line) in Lines(state))
            if (line == Abolisher && source.Controller != player && state.IsActivePlayer(source.Controller)
                && (MagicRules.HasCurrentType(state, permanent.Id, MagicCardTypes.Artifact) || MagicRules.HasCurrentType(state, permanent.Id, MagicCardTypes.Creature)
                    || MagicRules.HasCurrentType(state, permanent.Id, MagicCardTypes.Enchantment)))
                return "An opponent's permanent forbids activating abilities of artifacts, creatures and enchantments during its controller's turn.";
        return null;
    }
}

public sealed partial class MagicRules
{
    private ActionResult? CastRestrictionError(MatchState state, GameAction action)
    {
        switch (action)
        {
            case PlayCardAction play when state.Cards.TryGet(play.Card) is { } card && !IsLand(state.Cards.GetDefinition(card.Id))
                && !ModalDoubleFaced.IsBackChosen(play.ChosenModes):
                return CastRestrictions.SpellError(state, play.Player) is { } spell ? ActionResult.Rejected(spell) : null;
            case ActivateAbilityAction activate when state.Cards.TryGet(activate.Card) is { } source:
                return CastRestrictions.ActivationError(state, activate.Player, source) is { } ability ? ActionResult.Rejected(ability) : null;
            default:
                return null;
        }
    }
}
