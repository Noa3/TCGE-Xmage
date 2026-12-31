// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>
/// The commander's colour identity a match keeps for "your commander's color identity" effects (Command Tower, Arcane
/// Signet; <see cref="CommanderManaIdentity"/>), from the same table the deck was checked against.
/// </summary>
public sealed partial class MagicRules
{
    /// <summary>
    /// The commander's colour identity from <see cref="MagicColorIdentity"/>, as letters of WUBRG, or null to leave it to the
    /// older verified list alone.
    /// </summary>
    /// <remarks>
    /// <para>
    /// CR 903.4a: "Color identity is established before the game begins." It is the identity the deck was checked against
    /// (<see cref="CommanderDeckLegality"/>): every format that reads the table, which since December 2026 is every format
    /// with a commander, and a Commander game without a named format, whose uploaded decks the server checks as
    /// <c>commander</c> (as the admission does, <see cref="ClosedDomainAdmission"/>). Before, <c>commander</c> and
    /// <c>commander-teams</c> knew only the 22 commanders of the verified list, so Command Tower and Arcane Signet made no
    /// mana under Yuriko, the Tiger's Shadow.
    /// </para>
    /// <para>
    /// Null for an older format with the Commander rules switched on (<c>constructed</c>, ...), whose decks no commander
    /// check reads, and for a name the table does not know: the identity then stays unavailable, as before. The verified list
    /// still answers first for its 22 commanders, with the same colours.
    /// </para>
    /// </remarks>
    private string? CommanderTableIdentity(CardDefinition? commander) =>
        commander is not null && (Format ?? MagicFormat.Commander).ReadsColorIdentityTable
            ? MagicColorIdentity.Of(commander.Name)?.Identity
            : null;
}
