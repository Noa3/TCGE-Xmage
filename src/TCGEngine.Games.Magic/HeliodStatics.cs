// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>
/// "You may cast spells as though they had flash. Spells you cast cost {1} less to cast for
/// each card your opponents have drawn this turn." (Heliod, the Warped Eclipse): both
/// halves are standing rules read live from face-up permanents — the flash grant is
/// consulted where cast timing is decided (MagicRules.ValidatePlayCard), the discount in
/// MagicRules.StandingCostReductionOf from the opponents' drawn-this-turn mirrors.
/// </summary>
internal static class HeliodStatics
{
    internal const string FlashLine = "You may cast spells as though they had flash.";
    internal const string CostLine = "Spells you cast cost {1} less to cast for each card your opponents have drawn this turn.";

    internal static bool IsFlashLine(string line) => line.Trim() == FlashLine;
    internal static bool IsCostLine(string line) => line.Trim() == CostLine;

    internal static bool IsSource(CardDefinition definition) =>
        definition.OracleText.Split('$').Any(field => IsCostLine(field));

    internal static bool Matches(CardDefinition card) =>
        card.OracleText.Contains(FlashLine, StringComparison.Ordinal)
        && card.OracleText.Split('$').Where(field => field.Trim().Length > 0).ToArray() is var fields && fields.Length == 2
        && IsFlashLine(fields[0]) && IsCostLine(fields[1])
        && card.Keywords.Count == 0 && card.Stats.Extra.Count == 0;

    internal static ICardAbility? ReadSpell(CardDefinition card, MagicMana.ManaCost? cost) =>
        Matches(card)
            ? new ActivatedAbility(card.Id + ":spell", "Cast " + card.Name,
                [new MagicManaCost(cost ?? new MagicMana.ManaCost(card.ManaValue, Array.Empty<MagicColors>()))], [], [], card.OracleText)
            : null;

    internal static bool Accept(MagicCardPool pool, CardDefinition definition) => Matches(definition)
        && pool.SpellEntryOf(definition.Id) is ActivatedAbility
            { IsManaAbility: false, CanActivateOnSelf: true, Activation.Count: 0, Targets.Count: 0, Effects.Count: 0 } spell
        && spell.Text == definition.OracleText
        && pool.GetAbilities(definition).Count == 0;

    private static bool Prints(MatchState state, CardInstance card) =>
        !card.IsFaceDown && state.Cards.GetDefinition(card.Id).OracleText is var text
        && text.Split('$').Any(field => IsFlashLine(field));

    /// <summary>Whether the player controls a face-up source of "cast as though it had flash".</summary>
    internal static bool FlashFor(MatchState state, PlayerId player) =>
        state.Battlefields.Any(card => card.Controller == player && Prints(state, card));

    /// <summary>Generic mana off per face-up source the player controls: one per card the
    /// player's opponents have drawn this turn (their resource mirrors, summed).</summary>
    internal static int ReductionFor(MatchState state, PlayerId player, IReadOnlyList<PlayerId> opponents) =>
        state.Battlefields.Count(card => card.Controller == player && Prints(state, card))
        * opponents.Sum(opponent => state.Player(opponent).Resources[InterveningIfGate.CardsDrawnTurnKey]);
}
