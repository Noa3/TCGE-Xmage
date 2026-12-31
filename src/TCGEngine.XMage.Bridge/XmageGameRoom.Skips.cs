// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.XMage;

namespace TCGEngine.XMage.Bridge;

public sealed partial class XmageGameRoom
{
    /// <summary>
    /// Sends one of XMage's skips (<see cref="XmageSkips"/>): <c>sendPlayerAction(PASS_PRIORITY_UNTIL_...)</c>.
    /// </summary>
    /// <remarks>
    /// A skip answers the open priority window as a pass does (<c>HumanPlayer.skip</c> sets the answer to the integer 0),
    /// so it counts as given before the call goes out. Taking one back only clears XMage's flags and answers nothing: it
    /// is allowed in the priority window and while no question is open, never in front of a question that needs its
    /// own answer.
    /// </remarks>
    private string? SubmitSkip(XmageSkip skip)
    {
        XmagePrompt? answered = null;
        lock (_state)
        {
            var window = Window();
            if (skip.Cancels)
            {
                if (_prompt is not null && !_answered && window == XmageWindow.None)
                    return $"XMage is waiting for an answer to \"{XmageText.Plain(_prompt.Message)}\". Answer it first.";
            }
            else
            {
                if (window != XmageWindow.Priority) return NotWaiting;
                if (skip.PermissionId == XmageSkips.StackResolved && _view is { Stack.Count: 0 })
                    return "The stack is empty; there is nothing to wait for.";
                answered = _prompt;
                _answered = true;
                _autoPay = false;
                _answers.Clear();
                _parked.Clear();
                _pressedAbility = null;
            }
        }

        try
        {
            _call(XmageChoices.Action(skip.PlayerAction, GameId, SessionId));
            return null;
        }
        catch (XmageException error)
        {
            // Nothing reached XMage, so the window is still the player's.
            lock (_state)
            {
                if (answered is not null && ReferenceEquals(_prompt, answered)) _answered = false;
            }

            return error.Message;
        }
    }
}
