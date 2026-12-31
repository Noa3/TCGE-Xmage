// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>
/// A printed tax on attacking: "creatures can't attack you unless their controller pays {N} for each
/// creature they control that's attacking you."
/// </summary>
/// <remarks>
/// <para>
/// Propaganda is in 12 of the 82 real Commander decks and Ghostly Prison in 9, and the two print the
/// same sentence. It is a tax and not a prohibition, which is the whole point of the card: the attack
/// is legal, it has a price, and a player who cannot pay does not attack.
/// </para>
/// <para>
/// So it is read from the text and not from a list of card names, and it is applied where the rules
/// apply it - when attackers are declared (CR 508.1d) - rather than as an effect that resolves.
/// An effect on the stack would be a different card in three ways at once: the payment would happen
/// after the attackers were already declared and tapped, the defender's decision would be made for
/// them, and a player who could not pay would already have committed their creatures.
/// </para>
/// <para>
/// The amount is per attacking creature, because that is what the text says and because a flat
/// {2} would make the card weaker than it is against a wide board, which is the board it is played
/// against.
/// </para>
/// </remarks>
public sealed class AttackTaxRule
{
    public AttackTaxRule(int perCreature)
    {
        PerCreature = Math.Max(0, perCreature);
    }

    /// <summary>Generic mana each attacking creature costs the player who controls it.</summary>
    public int PerCreature { get; }

    /// <summary>How much the tax comes to for a given set of attackers.</summary>
    public int CostFor(IReadOnlyCollection<CardInstance> attackers) => checked(attackers.Count * PerCreature);

    public string Describe() =>
        $"attack costs {{{PerCreature}}} per creature unless paid";
}
