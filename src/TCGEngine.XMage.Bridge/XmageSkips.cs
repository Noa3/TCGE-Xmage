// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;
using TCGEngine.XMage;

namespace TCGEngine.XMage.Bridge;

/// <summary>
/// One of XMage's ways to pass priority for more than one window (<c>PlayerAction.PASS_PRIORITY_UNTIL_...</c>), as a
/// special action the view offers beside the plain pass.
/// </summary>
/// <param name="PermissionId">The special action's id, which is what comes back when the player takes it.</param>
/// <param name="PlayerAction">The <c>mage.constants.PlayerAction</c> constant the server's switch reads.</param>
/// <param name="Label">What the offer says; XMage's own client calls these buttons "Skip to YOUR turn" and the like.</param>
public sealed record XmageSkip(string PermissionId, string PlayerAction, string Label)
{
    /// <summary>Whether this takes back a skip that is running instead of starting one.</summary>
    public bool Cancels => PlayerAction == "PASS_PRIORITY_CANCEL_ALL_ACTIONS";
}

/// <summary>
/// The skips this bridge offers, and when.
/// </summary>
/// <remarks>
/// <para>
/// <b>They are special actions, not new actions.</b> The protocol has one pass; a client shows a
/// <see cref="TakeSpecialAction"/> that no card anchors as a row of the side list, so a skip needs no client code, and
/// <c>TableInteraction.DefaultOffer</c> and the host bot take only <see cref="PassPriorityAction"/>. The main button
/// stays the plain pass.
/// </para>
/// <para>
/// <b>What XMage does with them</b> (<c>PlayerImpl.sendPlayerAction</c>, <c>HumanPlayer.priority</c>). The server sets a
/// flag on the seat and passes at once (<c>skip()</c> answers the open window); every later window is passed by the
/// server itself until its own stop: <c>PASS_PRIORITY_UNTIL_MY_NEXT_TURN</c> (its "Skip to YOUR turn", F9) passes
/// everything, but a window in which the player has creatures that may block is never skipped
/// (<c>quickStop</c>) and the blocks being asked cancel the skip; <c>PASS_PRIORITY_UNTIL_TURN_END_STEP</c> (F5) stops
/// at the end step; <c>PASS_PRIORITY_UNTIL_STACK_RESOLVED</c> (F10) does nothing while the stack is empty, and stops
/// when a new object is put on it. <c>PASS_PRIORITY_CANCEL_ALL_ACTIONS</c> clears every flag. The flags of the own seat
/// come back in each view (<see cref="XmagePassFlags"/>), which is how a running skip is known and cancelled.
/// </para>
/// </remarks>
public static class XmageSkips
{
    /// <summary>The ids of the offers; the room maps them back to the call.</summary>
    public const string MyNextTurn = "xmage:skip:my-turn";
    public const string EndOfTurn = "xmage:skip:end-of-turn";
    public const string StackResolved = "xmage:skip:stack";
    public const string Cancel = "xmage:skip:cancel";

    /// <summary>Every skip, with the words the offer carries.</summary>
    public static readonly IReadOnlyList<XmageSkip> All = new[]
    {
        new XmageSkip(MyNextTurn, "PASS_PRIORITY_UNTIL_MY_NEXT_TURN", "Pass until my next turn"),
        new XmageSkip(EndOfTurn, "PASS_PRIORITY_UNTIL_TURN_END_STEP", "Pass until the end of this turn"),
        new XmageSkip(StackResolved, "PASS_PRIORITY_UNTIL_STACK_RESOLVED", "Pass until the stack is resolved"),
        new XmageSkip(Cancel, "PASS_PRIORITY_CANCEL_ALL_ACTIONS", "Stop passing"),
    };

    /// <summary>The skip an id names, or null.</summary>
    public static XmageSkip? Find(string permissionId) => All.FirstOrDefault(skip => skip.PermissionId == permissionId);

    /// <summary>Whether a seat has a skip running.</summary>
    public static bool Running(XmagePassFlags? flags) => flags is not null
        && (flags.Turn || flags.UntilEndOfTurn || flags.UntilNextMain || flags.UntilStackResolved || flags.AllTurns || flags.UntilEndStepBeforeMyTurn);
}
