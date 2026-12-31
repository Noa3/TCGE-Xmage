// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;
using TCGEngine.Server;
using TCGEngine.XMage;

namespace TCGEngine.XMage.Bridge;

/// <summary>
/// One running XMage game, seen from one client socket.
/// </summary>
/// <remarks>
/// <para>
/// <b>What this owns and what it does not.</b> It owns the translation state of a game: the last view XMage
/// pushed, the dialog XMage is waiting on, the answers this side still owes, and the id pairing between
/// XMage's object UUIDs and this protocol's <see cref="CardInstanceId"/>s. It owns no rules. It never
/// decides whether a move is legal, whose turn it is or what a card does - the XMage server decides all of
/// that and pushes the result, and this class turns the push into the view the client is allowed to see.
/// </para>
/// <para>
/// <b>Why the answer queue exists.</b> One submission from the client can be several calls to XMage: a
/// target choice of two objects is two <c>sendPlayerUUID</c> calls plus the answer that closes the loop,
/// because XMage's target dialog consumes one answer and then re-asks
/// (<c>Mage.Server.Plugins/Mage.Player.Human/src/mage/player/human/HumanPlayer.java:789-815</c>). The queue
/// belongs to the question it was made for (<see cref="XmagePromptMap.QuestionKey"/>): its answers go out only
/// into re-asks of that question, and what is left when XMage asks something else is dropped - a leftover
/// "that is all" would otherwise answer the next yes/no question with no.
/// </para>
/// <para>
/// <b>One question, one answer.</b> From the moment an answer or an action went out, the view shows neither the
/// question nor an offer until XMage asks again or refuses it. XMage keeps an answer that arrives while nothing is
/// open for its next question (<c>HumanPlayer.waitResponseOpen</c>), so a second press would decide something the
/// player has not seen yet.
/// </para>
/// </remarks>
public sealed partial class XmageGameRoom
{
    private readonly string _lobbyId;
    private readonly Guid _tableId;
    private readonly Func<XmageGameCall, JavaValue> _call;
    private readonly Action<ServerMessage> _send;
    private readonly XmageGameProjection _projection;
    private readonly object _state = new();
    private readonly Queue<XmageAnswer> _answers = new();
    private readonly Queue<XmageAnswer> _parked = new();
    private readonly List<string> _log = new();

    private XmageGameView? _view;
    private XmagePrompt? _prompt;
    private DecisionId? _decision;
    private DecisionView? _decisionView;
    private XmageGameEnd? _end;
    private string? _refusedPrompt;
    private DecisionView? _permissionView;
    private Dictionary<string, string?> _permissionActions = new(StringComparer.Ordinal);
    private bool _answered;
    private bool _over;
    private long _revision;

    /// <summary>The question <see cref="_answers"/> belongs to, and whether it is a combat declaration.</summary>
    private string? _answersKey;
    private bool _answersDeclare;

    /// <summary>The declaration <see cref="_parked"/> goes on with once XMage asks it again.</summary>
    private string? _parkedKey;

    /// <summary>The object the queue named last: what an interrupting question is about.</summary>
    private Guid? _named;

    /// <summary>The ability the player pressed, for the case that XMage asks which of the object's abilities it was.</summary>
    private Guid? _pressedAbility;

    /// <summary>Whether the player left the payment XMage is asking for to this side.</summary>
    private bool _autoPay;

    /// <summary>The payment question this side answered last. The same words again mean the source paid nothing.</summary>
    private string? _autoPaid;

    /// <summary>The id of the open dialog, whether a decision shows it or the offers carry it.</summary>
    private DecisionId? _question;

    /// <param name="lobbyId">The room id the client knows this table by.</param>
    /// <param name="tableId">XMage's table, which a <c>matchQuit</c> does not name but a log line should.</param>
    /// <param name="gameId">The game this room is about.</param>
    /// <param name="playerId">This side's seat as <c>START_GAME</c> named it; null for a watcher.</param>
    /// <param name="call">Sends one typed game call on the session's XMage connection.</param>
    /// <param name="send">Delivers one protocol message to the client socket.</param>
    public XmageGameRoom(string lobbyId, Guid tableId, Guid gameId, Guid? playerId,
        Func<XmageGameCall, JavaValue> call, Action<ServerMessage> send)
    {
        _lobbyId = lobbyId;
        _tableId = tableId;
        _call = !BridgeTrace.On ? call : sent => { BridgeTrace.Called(sent, SessionId); var answer = call(sent); BridgeTrace.Note("= " + answer); return answer; };
        _send = send;
        GameId = gameId;
        MyPlayerId = playerId;
        _projection = new XmageGameProjection(gameId);
    }

    /// <summary>The game this room translates.</summary>
    public Guid GameId { get; }

    /// <summary>The table the game belongs to, as XMage named it.</summary>
    public Guid TableId => _tableId;

    /// <summary>The room id the client knows this table by, which every view this room sends carries.</summary>
    public string LobbyId => _lobbyId;

    /// <summary>This side's seat in XMage's sense; null when it watches.</summary>
    public Guid? MyPlayerId { get; private set; }

    /// <summary>Whether this side watches rather than plays.</summary>
    public bool IsWatcher => MyPlayerId is null;

    /// <summary>The game's id once XMage has ended it, which is when leaving stops being a quit.</summary>
    public bool IsOver => _over;

    /// <summary>
    /// Replays the pushes that arrived before this room existed - the ones between <c>START_GAME</c> and the
    /// attach, including the <c>GAME_INIT</c> that carries the board.
    /// </summary>
    public void Replay(IEnumerable<XmageGameEvent> events)
    {
        foreach (var game in events) Handle(game);
    }

    /// <summary>
    /// Takes one pushed game message: updates the state it holds and sends the client the view that follows.
    /// </summary>
    public void Handle(XmageGameEvent game)
    {
        if (game.GameId is { } id && id != GameId) return;
        BridgeTrace.Pushed(game);

        lock (_state)
        {
            if (game.View is { } view) _view = view;
            switch (game.Kind)
            {
                case XmageGameEventKind.Prompt:
                case XmageGameEventKind.Unmapped:
                    Open(game.Prompt!);
                    break;
                case XmageGameEventKind.Status:
                case XmageGameEventKind.Personal:
                case XmageGameEventKind.Error:
                    if (game.Message is { Length: > 0 } line) AddLine(game.Kind, line);
                    if (game.Kind == XmageGameEventKind.Error && _prompt is not null)
                    {
                        // XMage rejected the answer this side sent. The dialog is still open, so the player
                        // has to be able to answer it again: the queue goes and the question comes back.
                        _answers.Clear();
                        _parked.Clear();
                        _answered = false;
                        _autoPay = false;
                    }

                    // A view that arrives with a sentence and no dialog does not close an open dialog; only
                    // an answered one does (see the note on _answered).
                    break;
                case XmageGameEventKind.EndMessage:
                    if (game.Message is { Length: > 0 } sentence)
                    {
                        AddLine(XmageGameEventKind.Status, sentence);
                        _verdict = XmageText.Plain(sentence);
                    }

                    // The summary that follows goes to the players only (GameController.endGameInfo). For a watcher
                    // this sentence is all XMage says about the end, so it is the end.
                    if (IsWatcher) Close();
                    break;
                case XmageGameEventKind.End:
                    _end = game.End;
                    Close();
                    break;
                default:
                    // XMage says what happened in the same push that says the table moved: GAME_UPDATE_AND_INFORM
                    // carries the view and the sentence, and a bridge that showed the new life total without the
                    // line would leave the player guessing what they were looking at.
                    if (game.Message is { Length: > 0 } said) AddLine(XmageGameEventKind.Status, said);

                    // A plain view. It clears the dialog only if this side already answered it, which is how
                    // a resolved question leaves the screen and an unanswered one stays on it. What the queue
                    // still holds waits for the re-ask - a table update can come between two answers of one
                    // submission - except the closing "that is all" on its own: the loop it would close is over.
                    if (_answered)
                    {
                        _prompt = null;
                        _question = null;
                        _decision = null;
                        _decisionView = null;
                        _answered = false;
                        if (_answers.All(answer => answer.Kind is XmageAnswerKind.Boolean or XmageAnswerKind.Integer))
                            _answers.Clear();
                    }

                    break;
            }

            var snapshot = BuildView();
            var over = BuildOver();
            _revision++;

            _send(snapshot);
            if (over is not null) _send(over);
        }

        Flush();
    }

    /// <summary>The current view, for a client that asks for it again after a reconnect.</summary>
    public ViewMessage Snapshot(string requestId)
    {
        lock (_state)
        {
            var message = BuildView();
            return requestId.Length == 0 ? message : message with { RequestId = requestId };
        }
    }

    /// <summary>
    /// Asks XMage to roll the game back: <c>sendPlayerAction(ROLLBACK_TURNS, …, steps)</c>.
    /// </summary>
    /// <remarks>
    /// XMage accepts the request only on this player's priority and then asks every other player with a
    /// <c>USER_REQUEST_DIALOG</c>; the rollback happens when all of them accept. A refusal or a
    /// non-priority request comes back as XMage's own personal message, which the normal game pushes
    /// carry into the log.
    /// </remarks>
    public string? RequestRollback(int steps)
    {
        if (_over) return "This game is over.";
        if (IsWatcher) return WatcherRefusal;
        if (steps < 0) return "A rollback cannot go forward; the number of turns must be zero or more.";
        try
        {
            _call(XmageChoices.Action("ROLLBACK_TURNS", GameId, SessionId,
                XmageCalls.Boxed(steps), XmageChoices.Signature.Integer));
            return null;
        }
        catch (XmageException error)
        {
            return error.Message;
        }
    }

    /// <summary>
    /// Offers a permission dialog XMage is waiting on, with XMage's own title, sentence and buttons.
    /// </summary>
    /// <remarks>
    /// A permission request is not a game choice: its buttons are <c>PlayerAction</c> constants and the
    /// answer goes back through <c>sendPlayerAction</c>, not through a prompt's typed reply. It is
    /// presented as one decision with one option per button, and <see cref="Answer"/> routes the chosen
    /// option back to the action it names. A button with no action (XMage's "Reject" on a see-hand
    /// request) closes the dialog without sending anything.
    /// </remarks>
    public void OfferPermission(XmageUserRequest request)
    {
        if (IsWatcher) return;
        lock (_state)
        {
            var options = new List<DecisionOption>();
            var actions = new Dictionary<string, string?>(StringComparer.Ordinal);
            for (var index = 0; index < request.Buttons.Count; index++)
            {
                var button = request.Buttons[index];
                var optionId = $"permission-{index}";
                var label = XmageText.Plain(button.Text);
                if (label.Length == 0) continue;
                options.Add(new DecisionOption(optionId, label));
                actions[optionId] = button.Action;
            }

            if (options.Count == 0) return;
            var title = XmageText.Plain(request.Title);
            var message = XmageText.Plain(request.Message);
            var prompt = title.Length == 0 ? message : message.Length == 0 ? title : title + "\n" + message;
            _permissionActions = actions;
            _permissionView = new DecisionView(new DecisionId(++_nextDecision), DecisionKind.ChooseOne,
                prompt, options, 1, 1);
            _revision++;
            _send(BuildView());
        }
    }

    /// <summary>
    /// Turns one action the client submitted into the call XMage reads it as.
    /// </summary>
    /// <remarks>
    /// Everything but a concession is an answer to an open window, and it counts as given before the call goes out:
    /// XMage can push its next question before the call returns, and that one must not be taken for answered.
    /// </remarks>
    /// <returns>Null when the call went out, the sentence the client is told when it did not.</returns>
    public string? Submit(GameAction action)
    {
        if (_over) return "This game is over.";
        if (IsWatcher) return WatcherRefusal;
        try
        {
            if (action is ConcedeAction)
            {
                _call(XmageGameCalls.Concede(GameId, SessionId));
                return null;
            }

            if (action is TakeSpecialAction { PermissionId: var skipId } && XmageSkips.Find(skipId) is { } skip)
                return SubmitSkip(skip);

            XmageGameCall call;
            XmagePrompt? answered;
            lock (_state)
            {
                var window = Window();
                switch (action)
                {
                    // Pass: a boolean answer is what the server's priority window reads as a pass.
                    case PassPriorityAction when window == XmageWindow.Priority:
                        call = XmageGameCalls.Pass(GameId, SessionId);
                        break;
                    case PassPriorityAction when window == XmageWindow.Payment:
                        return "XMage is waiting for a payment. Use a mana source or cancel the payment.";
                    case PassPriorityAction or TakeSpecialAction when _prompt is { } open && !_answered && window == XmageWindow.None:
                        // Not sent: a pass in a mandatory dialog is XMage's "nothing chosen", which it asks again forever.
                        return $"XMage is waiting for an answer to \"{XmageText.Plain(open.Message)}\". Answer it instead of passing.";
                    case TakeSpecialAction { PermissionId: XmageGameCalls.SpecialAction } when window != XmageWindow.None:
                        call = XmageGameCalls.Special(GameId, SessionId);
                        break;
                    case ActivateAbilityAction or PlayCardAction when window != XmageWindow.None || PicksAbility(action):
                        call = UseAction(action);
                        break;
                    case PassPriorityAction or TakeSpecialAction or ActivateAbilityAction or PlayCardAction:
                        return NotWaiting;
                    default:
                        return $"An XMage table does not support this move ({action.GetType().Name}).";
                }

                answered = _prompt;
                _answered = true;
                _autoPay = false;
                _answers.Clear();
                _parked.Clear();
                _pressedAbility = action is ActivateAbilityAction or PlayCardAction ? _projection.AbilityOf(action, _view) : null;
            }

            try
            {
                _call(call);
                return null;
            }
            catch (XmageException)
            {
                // Nothing reached XMage, so the window is still the player's.
                lock (_state)
                {
                    if (ReferenceEquals(_prompt, answered)) _answered = false;
                }

                throw;
            }
        }
        catch (XmageException error)
        {
            return error.Message;
        }
    }

    /// <summary>The sentence for a move XMage did not ask for.</summary>
    public const string NotWaiting = "XMage is not waiting for you right now.";

    /// <summary>What XMage lets this seat start by itself right now. Read under the state lock.</summary>
    private XmageWindow Window()
        => _prompt is not { } prompt || _answered ? XmageWindow.None
            : XmagePromptMap.IsPriorityWindow(prompt) ? XmageWindow.Priority
            : prompt.Kind == XmagePromptKind.PlayMana ? XmageWindow.Payment
            : XmageWindow.None;

    /// <summary>Whether an action names one of the abilities an open <c>GAME_CHOOSE_ABILITY</c> dialog lists.</summary>
    private bool PicksAbility(GameAction action)
        => _prompt is { Kind: XmagePromptKind.ChooseAbility } prompt && !_answered
            && _projection.AbilityOf(action, _view) is { } ability && prompt.Abilities.ContainsKey(ability);

    /// <summary>
    /// Turns the client's answer to a dialog into the typed calls that answer it.
    /// </summary>
    public string? Answer(DecisionId id, IReadOnlyList<string> selected)
    {
        if (IsWatcher) return WatcherRefusal;

        // A permission dialog is answered with a PlayerAction, not with a prompt's typed reply.
        // It is checked first: both can be open at once (the game asks a question while an opponent
        // asks for a rollback), and the ids are what tell them apart.
        string? permissionAction = null;
        ViewMessage? permissionView = null;
        lock (_state)
        {
            if (_permissionView is { } permission && permission.Id == id)
            {
                if (selected.Count != 1 || !_permissionActions.TryGetValue(selected[0], out permissionAction))
                    return "That is not one of the answers to this question.";
                _permissionView = null;
                _permissionActions.Clear();
                _revision++;
                permissionView = BuildView();
            }
        }

        if (permissionView is not null)
        {
            if (permissionAction is not null)
            {
                try
                {
                    _call(XmageChoices.Action(permissionAction, GameId, SessionId));
                }
                catch (XmageException error)
                {
                    _send(new ErrorMessage { Reason = $"The permission answer could not be sent: {error.Message}" });
                    return null;
                }
            }

            _send(permissionView);
            return null;
        }

        if (TryAnswerFlow(id, selected, out var flowReply)) return flowReply;

        XmagePrompt prompt;
        DecisionView decision;
        lock (_state)
        {
            if (_prompt is null || _answered || _decision is not { } open || open != id || _decisionView is not { } shown)
                return "That question is no longer open; the table has moved on.";
            prompt = _prompt;
            decision = shown;
        }

        if (prompt.Kind == XmagePromptKind.PlayMana && selected is [DecisionOptions.AutoPay])
        {
            lock (_state)
            {
                if (!ReferenceEquals(_prompt, prompt) || _answered) return NotWaiting;
                _autoPay = true;
                _autoPaid = null;
                if (!PayNext(prompt)) return "There is no mana source left that pays this by itself. Choose one, or cancel the payment.";
                _answered = true;
            }

            Flush();
            return null;
        }

        var answers = XmagePromptMap.Answers(prompt, decision, selected, _projection);
        if (answers.Count == 0)
            return "That is not an answer XMage takes here: "
                + XmageChoices.DescribeLimits(prompt);

        lock (_state)
        {
            // Another thread may have moved the table on while the answer was translated.
            if (!ReferenceEquals(_prompt, prompt) || _answered) return NotWaiting;
            _autoPay = false;
            _answers.Clear();
            foreach (var answer in answers) _answers.Enqueue(answer);
            _answersKey = XmagePromptMap.QuestionKey(prompt);
            _answersDeclare = XmagePromptMap.IsDeclaration(prompt);
            if (_answersDeclare) _parked.Clear();
            _answered = true;
        }

        Flush();
        return null;
    }

    /// <summary>Leaves: <c>matchQuit</c> for a player, <c>gameWatchStop</c> for a watcher.</summary>
    public void Leave()
    {
        try
        {
            // matchQuit, named as the source names it: MageServer.java:107 declares matchQuit for a game
            // and there is no gameLeave. Conceding is a different call (see XmageGameCalls.Concede) and the
            // client has a different button for it.
            if (IsWatcher) _gatewayStop?.Invoke();
            else _call(new XmageGameCall("matchQuit", new[]
            {
                XmageCalls.UuidArgument(GameId),
                XmageCalls.StringArgument(SessionId),
            }));
        }
        catch (XmageException)
        {
            // Leaving must not fail because the goodbye did. An XMage match that outlives a socket by one
            // unacknowledged call is a worse outcome than a player who is told the truth about it.
        }
    }

    /// <summary>The goodbye a watcher sends, wired by the session that made the room.</summary>
    public Action? GatewayStop { get => _gatewayStop; set => _gatewayStop = value; }

    private Action? _gatewayStop;

    /// <summary>The XMage session id every game call quotes. Set by the session that owns the connection.</summary>
    public string SessionId { get; set; } = string.Empty;

    /// <summary>The sentence for the dialog this bridge cannot show, while one is open.</summary>
    public string? RefusedPrompt
    {
        get { lock (_state) return _refusedPrompt; }
    }

    /// <summary>
    /// The question XMage waits on right now, whether the view shows it as a decision or its offers carry it (the
    /// priority window); null while none is open or its answer is on the way. A reader that acts on a view takes this
    /// id with it: the same id is the same question, however many views show it.
    /// </summary>
    public DecisionId? OpenQuestion
    {
        get { lock (_state) return _prompt is null || _answered ? null : _question; }
    }

    /// <summary>The sentence for a move a watcher cannot make.</summary>
    public const string WatcherRefusal = "You are watching this game; only its players can act.";

    // ------------------------------------------------------------------ internals

    private void Open(XmagePrompt prompt)
    {
        // XMage asks again while it is still waiting: HumanPlayer.chooseTargets re-sends the same dialog after
        // every object it accepted (HumanPlayer.java:780-815), so the re-ask is the same question and the rest of
        // the player's answer goes into it. A re-ask with nothing left to send is a new question: XMage did not
        // take the answer.
        var key = XmagePromptMap.QuestionKey(prompt);
        var continued = _answers.Count > 0 && _answersKey == key;
        if (!continued)
        {
            // A declaration is interrupted by questions about the creature just named - which player it attacks,
            // which attacker it blocks, a cost to pay for it. XMage asks for the rest afterwards, so the rest waits.
            var interrupts = !XmagePromptMap.IsPriorityWindow(prompt) && !XmagePromptMap.IsDeclaration(prompt);
            if (_answers.Count > 0 && _answersDeclare && interrupts)
            {
                _parked.Clear();
                foreach (var answer in _answers) _parked.Enqueue(answer);
                _parkedKey = _answersKey;
            }

            _answers.Clear();
            if (_parked.Count > 0 && _parkedKey == key)
            {
                foreach (var answer in _parked) _answers.Enqueue(answer);
                _answersKey = key;
                _answersDeclare = true;
                _parked.Clear();
                continued = true;
            }
            else if (!interrupts) _parked.Clear();

            // The object has several abilities and XMage asks which one, although the player pressed one of them.
            if (prompt.Kind == XmagePromptKind.ChooseAbility && _pressedAbility is { } pressed && prompt.Abilities.ContainsKey(pressed))
            {
                _answers.Enqueue(XmageAnswer.Choose(pressed));
                _answersKey = key;
                _answersDeclare = false;
                continued = true;
            }
        }

        _pressedAbility = null;
        // The payment the player left to this side goes on until the cost is paid; any other question ends it.
        if (_autoPay && prompt.Kind == XmagePromptKind.PlayMana) continued = PayNext(prompt);
        else if (!continued) _autoPay = false;

        _answered = continued;
        _prompt = prompt;
        _question = new DecisionId(++_nextDecision);
        _refusedPrompt = null;
        _decision = null;
        _decisionView = null;
        _flow = null;

        // A split with only one answer is not asked.
        if (XmageFlows.Forced(prompt) is { } forced)
        {
            _answers.Clear();
            foreach (var answer in forced) _answers.Enqueue(answer);
            _answersKey = key;
            _answersDeclare = false;
            _answered = true;
            return;
        }

        // The offers carry the priority window; there is nothing to decide in it.
        if (XmagePromptMap.IsPriorityWindow(prompt))
        {
            // Passing is the only thing anybody could do in it: XMage asks for it at every declare-attackers step.
            if (_view is not null && _projection.IsEmptyDeclareAttackersWindow(_view))
            {
                _passNow = true;
                _answered = true;
            }

            return;
        }

        var decision = XmagePromptMap.Decision(prompt, _question.Value, _projection, _view);
        if (decision is null)
        {
            // Refused loudly, and visibly: the dialog is remembered and the player is told in words, so the
            // table waits with a reason on screen rather than in silence.
            _refusedPrompt = XmagePromptMap.Refusal(prompt);
            _answers.Clear();
            _answered = false;
            _send(new ErrorMessage { Reason = _refusedPrompt });
            return;
        }

        // XMage names the blocker in its question and not the attacker, and several are being declared at once.
        if (_parked.Count > 0 && _named is { } named && _view?.FindCard(named) is { } creature
            && !decision.Prompt.Contains(creature.Name, StringComparison.Ordinal))
            decision = decision with { Prompt = $"{decision.Prompt} ({creature.Name})" };
        _decision = decision.Id;
        _decisionView = decision;
        _flow = XmageFlows.Open(prompt);
    }

    private long _nextDecision;

    /// <summary>Queues the next source of a payment left to this side; false when the player has to go on.</summary>
    private bool PayNext(XmagePrompt prompt)
    {
        var question = XmageText.Plain(prompt.Message);
        if (_view is null || question == _autoPaid
            || _projection.AutomaticPayment(_view, prompt) is not { Action: ActivateAbilityAction use }
            || !_projection.TryGuid(use.Card, out var source))
        {
            _autoPay = false;
            return false;
        }

        _autoPaid = question;
        _pressedAbility = _projection.AbilityOf(use, _view);
        _answers.Clear();
        _answers.Enqueue(XmageAnswer.Choose(source));
        _answersKey = XmagePromptMap.QuestionKey(prompt);
        _answersDeclare = false;
        return true;
    }

    /// <summary>Sends the next queued answer, if the dialog XMage has open is the one it was made for and still accepts it.</summary>
    private void Flush()
    {
        bool pass;
        lock (_state)
        {
            pass = _passNow;
            _passNow = false;
        }

        if (pass)
        {
            try { _call(XmageGameCalls.Pass(GameId, SessionId)); }
            catch (XmageException error)
            {
                lock (_state) _answered = false;
                _send(new ErrorMessage { Reason = $"The pass could not be sent to XMage: {error.Message}" });
            }

            return;
        }

        XmagePrompt? prompt;
        XmageAnswer answer;
        ViewMessage? shownAgain = null;
        lock (_state)
        {
            if (_answers.Count == 0 || _prompt is null || _answersKey != XmagePromptMap.QuestionKey(_prompt)) return;
            prompt = _prompt;
            // A creature that can no longer attack or block drops out of the declaration; the others still make theirs.
            while (_answersDeclare && _answers.Count > 1 && !XmagePromptMap.StillFits(prompt, _answers.Peek())) _answers.Dequeue();
            answer = _answers.Peek();
            if (!XmagePromptMap.StillFits(prompt, answer))
            {
                // The dialog changed under the queue. Dropping the rest is the honest move: sending it would
                // answer a question the player never asked. The question itself goes back to the player.
                _answers.Clear();
                _answered = false;
                _revision++;
                shownAgain = BuildView();
            }
            else
            {
                _answers.Dequeue();
                _named = answer.Uuid;
            }
        }

        if (shownAgain is not null)
        {
            _send(shownAgain);
            return;
        }

        try
        {
            _call(XmageChoices.Answer(prompt, answer, GameId, SessionId));
        }
        catch (XmageException error)
        {
            lock (_state)
            {
                _answers.Clear();
                if (ReferenceEquals(_prompt, prompt)) _answered = false;
            }

            _send(new ErrorMessage { Reason = $"The answer could not be sent to XMage: {error.Message}" });
        }
    }

    /// <summary>
    /// Takes a line of XMage's game log, which its server sends as chat of the game (<c>GameController</c>, INFO).
    /// </summary>
    /// <remarks>
    /// It is what happened at the table, so it goes into the view's log and reaches the client with the next view,
    /// which XMage sends right behind it. The line is also the only place that says who cast a spell.
    /// </remarks>
    public void Tell(string marked)
    {
        lock (_state)
        {
            _projection.Announced(marked);
            AddLine(XmageGameEventKind.Status, marked);
        }
    }

    private void AddLine(XmageGameEventKind kind, string message)
    {
        var line = XmageText.Plain(message);
        if (line.Length == 0) return;
        if (kind == XmageGameEventKind.Personal) line = "XMage to you: " + line;
        if (kind == XmageGameEventKind.Error) line = "XMage: " + line;
        _log.Add(line);
        if (_log.Count <= LogLines) return;
        // The client reads new lines by their number in the match, so the ones that fall off the window are counted.
        _logOffset += _log.Count - LogLines;
        _log.RemoveRange(0, _log.Count - LogLines);
    }

    private long _logOffset;

    /// <summary>The log window the protocol's own builder keeps (<c>src/TCGEngine.Core/PlayerView.cs:588</c>).</summary>
    private const int LogLines = 128;

    private ViewMessage BuildView()
    {
        var shown = _permissionView ?? (_answered ? null : _decisionView);
        var decisions = shown is not null ? new[] { shown } : Array.Empty<DecisionView>();
        var window = _permissionView is null ? Window() : XmageWindow.None;
        var asking = _permissionView is not null || (_prompt is not null && !_answered && window != XmageWindow.Priority);
        return _projection.View(_lobbyId, _view, decisions, _log.ToArray(), _revision, asking, Result(), window,
            _answered || _permissionView is not null ? null : _prompt, _logOffset);
    }

    /// <summary>
    /// The game's result, as far as XMage's <c>GameEndView</c> states it.
    /// </summary>
    /// <remarks>
    /// <b>What XMage actually sends.</b> <c>GameEndView</c> carries one flag - <c>won</c>, for the player
    /// this copy of the view belongs to - and a sentence built from three cases: "You won the game on turn
    /// N.", "You lost the game on turn N.", "Game is a draw on Turn N."
    /// (<c>scratch/xmage-bridge/mage-src/Mage.Common/src/main/java/mage/view/GameEndView.java:46-61</c>).
    /// There is no winner list and no per-seat loss flag (<c>mage.view.PlayerView</c> has
    /// <c>hasLeft</c> and nothing else, <c>PlayerView.java:38</c>). The sentence before it names the winner to
    /// everybody, so:
    /// <list type="bullet">
    ///   <item>the sentence always travels, verbatim, because it is the server's own words;</item>
    ///   <item>the enum is set when XMage's own words decide it - a duel won or lost, or the draw sentence;</item>
    ///   <item>otherwise it stays null and the client shows the sentence, which is the truth, rather than a
    ///   seat this bridge picked.</item>
    /// </list>
    /// </remarks>
    private MatchOutcome? Result()
    {
        if (!_over) return null;
        if (IsDraw()) return MatchOutcome.Draw;
        if (Seats() != 2) return null;
        if (Winner() is { } winner) return _projection.Seat(winner.Id).Value == 0 ? MatchOutcome.PlayerAWin : MatchOutcome.PlayerBWin;
        return _end is { } end && XmageText.Plain(end.GameInfo).StartsWith("You lost the game", StringComparison.Ordinal)
            ? _projection.Viewer.Value == 0 ? MatchOutcome.PlayerBWin : MatchOutcome.PlayerAWin
            : null;
    }

    private bool IsDraw() => (_end is { } end ? XmageText.Plain(end.GameInfo) : _verdict ?? string.Empty)
        .StartsWith("Game is a draw", StringComparison.Ordinal);

    /// <summary>
    /// The player XMage says has won: this side by its own flag, anybody else by the name in the closing sentence,
    /// "Player X is the winner" (<c>GameImpl.getWinner</c>). Null while it has named nobody.
    /// </summary>
    private XmagePlayerView? Winner()
    {
        const string Before = "Player ", After = " is the winner";
        var players = _end?.Players is { Count: > 0 } summary ? summary : _view?.Players;
        if (players is null) return null;
        if (_end is { Won: true } && _projection.MyPlayerId is { } mine) return players.FirstOrDefault(seat => seat.Id == mine);
        if (_verdict is not { } verdict || verdict.Length <= Before.Length + After.Length
            || !verdict.StartsWith(Before, StringComparison.Ordinal) || !verdict.EndsWith(After, StringComparison.Ordinal)) return null;
        var name = verdict[Before.Length..^After.Length];
        return players.Where(seat => string.Equals(seat.Name, name, StringComparison.Ordinal)).Take(2).ToArray() is [var named] ? named : null;
    }

    /// <summary>Nothing is asked any more: the game is over.</summary>
    private void Close()
    {
        _over = true;
        _prompt = null;
        _question = null;
        _decision = null;
        _decisionView = null;
        _permissionView = null;
        _permissionActions.Clear();
        _answers.Clear();
        _parked.Clear();
        _flow = null;
    }

    /// <summary>XMage's closing sentence for the game.</summary>
    private string? _verdict;

    private int Seats() => _view?.Players.Count ?? _end?.Players.Count ?? 0;

    private MatchOverMessage? BuildOver()
    {
        if (!_over) return null;
        var detail = string.Join(" ", (_end is { } end ? new[] { end.GameInfo, end.MatchInfo, end.AdditionalInfo } : new[] { _verdict ?? string.Empty })
            .Select(XmageText.Plain).Where(line => line.Length > 0));
        var winner = Winner();
        return new MatchOverMessage
        {
            LobbyId = _lobbyId,
            Winners = winner is null ? Array.Empty<string>() : new[] { winner.Name },
            Detail = detail,
            // The kind is only claimed where XMage named somebody, or called it a draw. Anything else stays null and
            // the client words the sentence itself (src/TCGEngine.Protocol/Protocol.cs, MatchOutcomeKinds).
            Kind = winner is not null ? Seats() == 2 ? MatchOutcomeKinds.SeatWins : MatchOutcomeKinds.Concluded
                : IsDraw() ? MatchOutcomeKinds.Draw
                : null,
            WinnerSeats = winner is null ? null : new[] { _projection.Seat(winner.Id).Value },
            Series = Series(),
        };
    }

    /// <summary>
    /// The match after this game. XMage counts each player's wins before it sends the summary, and names the winner of the
    /// match in a sentence of its own (<c>GameEndView</c>), also when the others left.
    /// </summary>
    private MatchSeries? Series()
    {
        if (_end is not { WinsNeeded: > 1, Players.Count: > 0 } end) return null;
        var wins = new int[Math.Max(Seats(), end.Players.Count)];
        foreach (var player in end.Players)
            if (_projection.Seat(player.Id).Value is var seat and >= 0 && seat < wins.Length) wins[seat] = player.Wins;
        return new MatchSeries(end.WinsNeeded, wins,
            Continues: wins.All(won => won < end.WinsNeeded) && !end.MatchInfo.Contains("won the match", StringComparison.Ordinal));
    }

    /// <summary>
    /// The call that uses an offered object.
    /// </summary>
    /// <remarks>
    /// The ability's UUID is what XMage asked for when it offered several, and the object's UUID is what it
    /// asked for when the player simply named the object
    /// (<c>HumanPlayer.java:1450-1498</c>). The object is named, and when XMage then asks which of its abilities
    /// was meant, the one the player pressed answers (<see cref="Open"/>).
    /// </remarks>
    private XmageGameCall UseAction(GameAction action)
    {
        var card = action switch
        {
            ActivateAbilityAction use => use.Card,
            PlayCardAction play => play.Card,
            _ => CardInstanceId.None,
        };
        if (!_projection.TryGuid(card, out var named))
            throw new XmageProtocolException($"card {card.Value} is not an object of this game");

        // Prefer the ability id when the prompt for it is open; otherwise name the object, which is the
        // answer XMage's priority window reads as "use this".
        return PicksAbility(action)
            ? XmageChoices.Answer(_prompt!, XmageAnswer.Choose(_projection.AbilityOf(action, _view)!.Value), GameId, SessionId)
            : XmageGameCalls.Use(named, GameId, SessionId);
    }
}
