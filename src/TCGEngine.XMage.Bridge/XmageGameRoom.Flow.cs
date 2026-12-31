// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;
using TCGEngine.Server;

namespace TCGEngine.XMage.Bridge;

public sealed partial class XmageGameRoom
{
    /// <summary>The steps of the open dialog, when the bridge asks it in steps (<see cref="XmageFlows"/>).</summary>
    private XmageFlow? _flow;

    /// <summary>A window that holds nothing to do was opened; the pass goes out with the next flush.</summary>
    private bool _passNow;

    /// <summary>
    /// Takes the player's choice in one step of a question asked in steps: shows the next step, or queues the one answer.
    /// </summary>
    /// <returns>Whether this answer belonged to such a question; <paramref name="reply"/> is then what the client is told.</returns>
    private bool TryAnswerFlow(DecisionId id, IReadOnlyList<string> selected, out string? reply)
    {
        ViewMessage? next = null;
        var send = false;
        lock (_state)
        {
            reply = null;
            if (_flow is not { } flow || _prompt is null || _answered || _decision != id || _decisionView is not { } shown) return false;
            if (selected.Count != 1 || !shown.Options.Any(option => option.Enabled && option.Id == selected[0]))
            {
                reply = "That is not one of the answers to this question.";
                return true;
            }

            var step = flow.Take(selected);
            if (step.Refusal is { } refusal)
            {
                reply = refusal;
                return true;
            }

            if (step.Next is { } following)
            {
                _flow = following;
                var stepId = new DecisionId(++_nextDecision);
                _decision = stepId;
                _decisionView = following.Show(stepId);
                _revision++;
                next = BuildView();
            }
            else
            {
                _answers.Clear();
                foreach (var answer in step.Send ?? Array.Empty<XmageAnswer>()) _answers.Enqueue(answer);
                _answersKey = XmagePromptMap.QuestionKey(_prompt);
                _answersDeclare = false;
                _flow = null;
                _answered = true;
                send = true;
            }
        }

        if (next is not null) _send(next);
        if (send) Flush();
        return true;
    }
}
