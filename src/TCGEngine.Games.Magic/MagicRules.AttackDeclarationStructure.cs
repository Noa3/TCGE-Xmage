// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>
/// The structure of a whole attack declaration, checked before anything splits it per defending player (CR 508.1,
/// 802.3, 805.10b).
/// </summary>
/// <remarks>
/// <para>
/// An attack on several players (CR 802.3) and a team's combined attack (CR 805.10b) are validated part by part, one part
/// per attacked player, and each part keeps only the attacked-permanent entries and bands that lie inside it. Whatever
/// that split drops would never be validated - and <c>DeclareAttackers</c> records the declaration as sent, after the
/// replay entry is written. So the whole declaration is checked here first: every attacked-permanent entry names a
/// different declared attacker, every band is a non-empty group of declared attackers and no creature is in two bands.
/// After that every entry and every band belongs to exactly one part, whose own validation judges which planeswalker the
/// creature may attack (<c>ValidateAttackedPermanents</c>) and the banding rules (<c>ValidateAttackBands</c>).
/// </para>
/// <para>
/// The sentences are the duel validator's, which refuses the same forgeries for a declaration with one defender.
/// </para>
/// </remarks>
public sealed partial class MagicRules
{
    /// <summary>
    /// Why the attacked-permanent entries and bands of a whole declaration cannot be split per defending player, or null:
    /// a null or undeclared or repeated attacker in <see cref="DeclareAttackersAction.AttackedPermanents"/>, or a null,
    /// empty or overlapping band, or a band member that is not declared (<see cref="DeclareAttackersAction.AttackBands"/>).
    /// </summary>
    private static string? AttackDeclarationStructureRefusal(DeclareAttackersAction attack)
    {
        var declared = attack.Attackers.ToHashSet();
        var aimed = new HashSet<CardInstanceId>();
        foreach (var entry in attack.AttackedPermanents ?? [])
            if (entry is null || !declared.Contains(entry.Attacker) || !aimed.Add(entry.Attacker))
                return "Each attacked planeswalker must name a different declared attacker.";

        var banded = new HashSet<CardInstanceId>();
        foreach (var band in attack.AttackBands ?? [])
        {
            if (band is not { Count: > 0 })
                return "An attack band cannot be empty.";
            foreach (var member in band)
                if (!declared.Contains(member) || !banded.Add(member))
                    return "Each band member must be a distinct declared attacker in only one band.";
        }
        return null;
    }

    /// <summary>
    /// Why the per-creature defending players of a declaration are malformed, or null: a null entry, or one that names an
    /// undeclared or repeated attacker (<see cref="DeclareAttackersAction.AttackedPlayers"/>). A declaration with one
    /// defending player does not read the list, but it is recorded with the action and has to load again from the replay.
    /// </summary>
    private static string? AttackedPlayersStructureRefusal(DeclareAttackersAction attack)
    {
        if (attack.AttackedPlayers is not { Count: > 0 } aimed)
            return null;
        var declared = attack.Attackers.ToHashSet();
        var named = new HashSet<CardInstanceId>();
        foreach (var entry in aimed)
            if (entry is null || !declared.Contains(entry.Attacker) || !named.Add(entry.Attacker))
                return "Each attacked player must name a different declared attacker.";
        return null;
    }
}
