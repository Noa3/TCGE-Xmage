// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>
/// CR 903.3a: "Some cards have an ability that states the card can be your commander. This ability modifies the rules for
/// deck construction, and it functions before the game begins." Read from the card's printed text, as
/// "Teferi, Temporal Archmage can be your commander."
/// </summary>
/// <remarks>
/// <para>
/// <b>Read from the text, not from a list of names</b> - the way a card's own copy limit is (<see cref="MagicDeckCopyLimit"/>):
/// every printing that carries the ability is honoured, a reprint or a new card included. The ability must name the card
/// itself (compared with <see cref="MagicCardNameFold"/>) and stand as one ability of its own: the catalogue separates
/// abilities with '$', other sources with line breaks.
/// </para>
/// <para>
/// Measured on the pinned catalogue (December 2026): 45 printings of 33 cards carry it - 31 legendary planeswalkers,
/// Shorikai, Genesis Engine (a legendary Vehicle) and Ashaya's Enduring Bond (a legendary sorcery). Which of them may lead a
/// deck is the format's question (<see cref="MagicFormat.CommanderByOwnText"/>, <see cref="CommanderDeckLegality.IsCommanderKind"/>).
/// </para>
/// </remarks>
public static class MagicCommanderText
{
    private const string Ability = " can be your commander.";

    /// <summary>Whether the card's own text says that it can be your commander.</summary>
    public static bool SaysItCanBeYourCommander(CardDefinition card)
    {
        ArgumentNullException.ThrowIfNull(card);
        var text = card.OracleText.Length > 0 ? card.OracleText : card.RulesText;
        if (string.IsNullOrEmpty(text) || !text.Contains(Ability, StringComparison.Ordinal))
            return false;

        var name = MagicCardNameFold.Fold(card.Name);
        foreach (var part in text.Split('$', '\n'))
        {
            var ability = part.Trim();
            if (ability.EndsWith(Ability, StringComparison.Ordinal)
                && string.Equals(MagicCardNameFold.Fold(ability[..^Ability.Length]), name, StringComparison.Ordinal))
                return true;
        }

        return false;
    }
}
