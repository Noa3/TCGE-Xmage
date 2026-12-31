// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

namespace TCGEngine.XMage.Bridge;

/// <summary>
/// What XMage lets this seat do on its own initiative right now, which decides what the view offers.
/// </summary>
/// <remarks>
/// <para>
/// <b>An offer needs an open window.</b> XMage sends <c>canPlayObjects</c> with every view of the player who has
/// priority, also between two questions, and an answer that arrives while no question is open waits inside the
/// server for the next one (<c>HumanPlayer.waitResponseOpen</c>) - so a "Pass" pressed a moment too early would
/// pass a priority the player has not seen yet. The view therefore offers actions only while XMage waits for one,
/// and stops offering them the moment one was sent.
/// </para>
/// </remarks>
public enum XmageWindow
{
    /// <summary>
    /// None: XMage is not waiting for this seat, its answer is already on the way, or the open question is
    /// answered through the view's decision (a target, a yes/no, a declaration).
    /// </summary>
    None = 0,

    /// <summary>The priority window (<c>HumanPlayer.priority</c>): use an object, take a special action, or pass.</summary>
    Priority = 1,

    /// <summary>
    /// A mana payment (<c>HumanPlayer.playMana</c>): use a mana ability or take a special action. Cancelling is the
    /// decision's own answer, so there is no pass here.
    /// </summary>
    Payment = 2,
}
