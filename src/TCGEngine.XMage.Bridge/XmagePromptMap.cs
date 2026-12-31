// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using System.Globalization;
using System.Text.RegularExpressions;
using TCGEngine.Core;
using TCGEngine.XMage;

namespace TCGEngine.XMage.Bridge;

/// <summary>
/// The calls a player's own moves turn into on the XMage side.
/// </summary>
/// <remarks>
/// <para>
/// <b>The whole outbound game surface is five typed calls and one action call</b>
/// (<c>scratch/xmage-bridge/mage-src/Mage.Common/src/main/java/mage/interfaces/MageServer.java:115-126</c>).
/// There is no "cast this spell", no "tap this land" and no "attack with these": a player's initiative is
/// a *response* to the priority window the server has open.
/// <c>HumanPlayer.priority</c>
/// (<c>Mage.Server.Plugins/Mage.Player.Human/src/mage/player/human/HumanPlayer.java:1422-1505</c>) waits
/// for the next answer and reads it as:
/// </para>
/// <list type="table">
///   <item>a UUID → the object to use: <c>game.getObject(uuid)</c> →
///   <c>getPlayableActivatedAbilities</c> → <c>activateAbility</c> (<c>:1450-1498</c>)</item>
///   <item>a Boolean or an Integer → pass priority (<c>:1437-1443</c>,
///   <c>passWithManaPoolCheck</c>)</item>
///   <item>the text <c>"special"</c> → the special action (<c>:1446-1448</c>,
///   <c>activateSpecialAction</c>)</item>
///   <item>a mana colour → not a pass (<c>:1503</c>: <c>return response.getManaType() == null;</c>)</item>
/// </list>
/// <para>
/// So the mapping is the server's own, not this bridge's invention, and that is the only reason a bridge
/// is allowed to offer a "Cast Lightning Bolt" button at all: pressing it sends the bytes XMage's own
/// client sends when a player clicks that card.
/// </para>
/// </remarks>
public static class XmageGameCalls
{
    /// <summary>The answer text XMage reads as "take the special action" (<c>HumanPlayer.java:1446-1448</c>).</summary>
    public const string SpecialAction = "special";

    /// <summary>Name this object to XMage: use it, cast it, activate it. XMage then asks which ability if it has several.</summary>
    public static XmageGameCall Use(Guid objectId, Guid gameId, string sessionId)
        => new("sendPlayerUUID", new[]
        {
            XmageCalls.UuidArgument(gameId),
            XmageCalls.StringArgument(sessionId),
            (XmageCalls.Uuid(objectId), XmageChoices.Signature.Uuid),
        });

    /// <summary>Pass priority. A boolean answer is what the server's priority window reads as a pass.</summary>
    public static XmageGameCall Pass(Guid gameId, string sessionId)
        => new("sendPlayerBoolean", new[]
        {
            XmageCalls.UuidArgument(gameId),
            XmageCalls.StringArgument(sessionId),
            (XmageCalls.Boxed(false), XmageChoices.Signature.Boolean),
        });

    /// <summary>The special action button a table offers (<c>GameView.special</c>).</summary>
    public static XmageGameCall Special(Guid gameId, string sessionId)
        => new("sendPlayerString", new[]
        {
            XmageCalls.UuidArgument(gameId),
            XmageCalls.StringArgument(sessionId),
            (JavaValue.Text(SpecialAction), XmageChoices.Signature.String),
        });

    /// <summary>Concede: <c>sendPlayerAction(PlayerAction.CONCEDE)</c>, the action the server's own switch handles.</summary>
    public static XmageGameCall Concede(Guid gameId, string sessionId)
        => XmageChoices.Action("CONCEDE", gameId, sessionId);
}

/// <summary>
/// XMage's dialogs, translated both ways: the question into this protocol's decision, and the player's
/// answer back into the typed call that answers it.
/// </summary>
/// <remarks>
/// <para>
/// <b>The translator table the plan asks for</b> (<c>execplan/xmage-bridge.md</c>, M3: "one row per XMage
/// choice type, and unknown types fail loudly as a refused prompt rather than as a silent no-op").
/// </para>
/// <para>
/// <b>One dialog, one answer shape.</b> Which of the five <c>sendPlayer…</c> methods a prompt takes is
/// already fixed by <see cref="XmageChoices.MethodFor"/>; what this class adds is the shape of the
/// *question* a client can answer, and the ordered list of calls one submission turns into. A target
/// prompt takes one call per object and a finishing call after them, because that is how XMage's own
/// target loop consumes answers
/// (<c>Mage.Server.Plugins/Mage.Player.Human/src/mage/player/human/HumanPlayer.java:789-815</c>: a UUID
/// toggles one object and anything else is "done or cancel button pressed").
/// </para>
/// </remarks>
public static class XmagePromptMap
{
    /// <summary>How many rows an amount question is offered as. Above this the bridge refuses rather than truncating.</summary>
    private const int AmountRows = XmageAmountRange.Rows;

    /// <summary>How many card names a pile prompt's option lists before it says "more".</summary>
    private const int PileNames = 6;

    /// <summary>The option id of the affirmative answer to a yes/no question.</summary>
    public const string Yes = "yes";

    /// <summary>The option id of the negative answer, which doubles as "done" where XMage's dialog has one.</summary>
    public const string No = "no";

    /// <summary>The option id of the opening-hand question's "keep", as the own server spells it.</summary>
    public const string KeepHand = "keep";

    /// <summary>The option id of the opening-hand question's mulligan, as the own server spells it.</summary>
    public const string RedrawHand = "redraw";

    /// <summary>The prefix of a multi-amount row's id; the numbers follow, separated by spaces.</summary>
    public const string MultiPrefix = "multi:";

    /// <summary>
    /// XMage's own suggested answer to a multi-amount question: each row's default, clamped to the row, then
    /// raised or lowered row by row until the total is inside the question's bounds - the order
    /// <c>MultiAmountType.prepareDefaultValues</c> uses. Null when there are no rows or no split fits.
    /// </summary>
    public static IReadOnlyList<int>? SuggestedSplit(XmagePrompt prompt)
        => SuggestedSplit(prompt.Amounts, prompt.Min ?? 0, prompt.Max ?? int.MaxValue);

    /// <summary>The same split for rows and limits that are already known.</summary>
    public static IReadOnlyList<int>? SuggestedSplit(IReadOnlyList<XmageAmount> rows, long low, long high)
    {
        if (rows.Count == 0) return null;
        var values = rows.Select(row => (long)Math.Clamp(row.Initial, row.Min, Math.Max(row.Min, row.Max))).ToArray();
        for (var index = 0; index < values.Length && values.Sum() < low; index++)
            values[index] += Math.Min(rows[index].Max - values[index], low - values.Sum());
        for (var index = 0; index < values.Length && values.Sum() > high; index++)
            values[index] -= Math.Min(values[index] - rows[index].Min, values.Sum() - high);
        var total = values.Sum();
        return total >= low && total <= high ? values.Select(value => (int)value).ToArray() : null;
    }

    /// <summary>
    /// The decision to show for a prompt, or null when this build has nothing to show.
    /// </summary>
    /// <remarks>
    /// A null is not a silent drop: <see cref="Refusal"/> is what the player is told, and the room keeps
    /// the dialog marked as open so the table reads as waiting rather than idle.
    /// </remarks>
    public static DecisionView? Decision(XmagePrompt prompt, DecisionId id, XmageGameProjection ids)
        => Decision(prompt, id, ids, null);

    /// <summary>
    /// The decision to show for a prompt, with the table the prompt arrived beside: that is where the names of
    /// the creatures a combat dialog lists and of the players a target dialog offers come from.
    /// </summary>
    /// <remarks>
    /// <para>
    /// <b>Combat.</b> XMage asks for attackers and blockers with a <c>GAME_SELECT</c> that carries no card window
    /// at all: the creatures it would take are the ids in its <c>possibleAttackers</c>/<c>possibleBlockers</c>
    /// options (<c>HumanPlayer.selectAttackers</c>/<c>selectBlockers</c>), and its own client highlights them on
    /// the battlefield. Those ids become the rows here, any number of them, and the finishing answer XMage reads
    /// as its OK button follows them (<see cref="Answers"/>).
    /// </para>
    /// <para>
    /// <b>Players.</b> A target dialog names a player by id only; the player's name from the table is the label, the
    /// row's id is the <c>player:N</c> this protocol's own modules use for a seat, and its group says <c>player</c>.
    /// </para>
    /// <para>
    /// <b>The priority window is no decision</b> (<see cref="IsPriorityWindow"/>): the view's offers carry it, as the
    /// own server's do. A decision in its place would keep the client from lighting a single card.
    /// </para>
    /// <para>
    /// <b>"Done" is not a row.</b> A question that may be left empty has <c>MinSelections</c> zero, and confirming it
    /// with nothing chosen is the finishing answer (<see cref="Answers"/>).
    /// </para>
    /// </remarks>
    public static DecisionView? Decision(XmagePrompt prompt, DecisionId id, XmageGameProjection ids, XmageGameView? view)
    {
        if (view is not null) ids.IndexSeats(view);
        var question = XmageText.Plain(prompt.Message);
        if (IsDeclaration(prompt))
        {
            var creatures = CombatRows(prompt, ids, view);
            var most = creatures.Count;
            if (SpecialRow(prompt) is { } allAttack && creatures.Count > 0) creatures.Add(allAttack);
            return new DecisionView(id,
                prompt.OptionIds("possibleBlockers").Count > 0 || question.StartsWith(SelectBlockers, StringComparison.Ordinal)
                    ? DecisionKind.SelectBlockers : DecisionKind.SelectAttackers,
                question, creatures, 0, most);
        }

        return prompt.Kind switch
        {
            XmagePromptKind.Ask when OpeningHand(prompt, id, view) is { } opening => opening,

            XmagePromptKind.Ask => new DecisionView(id, DecisionKind.YesNo, question, new[]
            {
                // XMage names both buttons itself (`UI.left.btn.text` / `UI.right.btn.text`, and the left
                // one is the true answer - scratch/xmage-bridge/xmage-rust/src/game.rs:1749 reads the left
                // text as `yes`), so the mulligan question arrives with its own "Mulligan"/"Keep" words
                // rather than with Yes and No written by this bridge.
                new DecisionOption(Yes, XmageText.Plain(prompt.YesLabel)),
                new DecisionOption(No, XmageText.Plain(prompt.NoLabel)),
            }, 1, 1),

            XmagePromptKind.Target => TargetQuestion(prompt, id, question, ids, view),

            XmagePromptKind.Select => Choices(id, DecisionKind.ChooseCard, prompt, question,
                prompt.Cards.Select(card => ObjectOption(card.Id, Display(card), ids))
                    .Concat(SpecialRow(prompt) is { } special ? new[] { special } : Array.Empty<DecisionOption>()),
                min: prompt.Required ? 1 : 0,
                max: Math.Max(1, prompt.Max ?? 1)),

            // A payment is answered with a mana source, which the view offers on the cards themselves. What is left
            // for the decision to say is "you do it", while the bridge knows a source to start with, and "cancel"
            // (HumanPlayer.playManaHandling reads any boolean as that).
            XmagePromptKind.PlayMana => new DecisionView(id, DecisionKind.PayMana, question,
                view is not null && ids.AutomaticPayment(view, prompt) is not null
                    ? new[] { new DecisionOption(DecisionOptions.AutoPay, AutomaticPayment), new DecisionOption(DecisionOptions.Decline, CancelPayment) }
                    : new[] { new DecisionOption(DecisionOptions.Decline, CancelPayment) }, 1, 1),

            XmagePromptKind.ChooseAbility => Choices(id, DecisionKind.ChooseOne, prompt, question,
                // The keys are the ability UUIDs XMage sent, and they are the answer the server expects
                // (XmageChoices.MethodFor: ChooseAbility → sendPlayerUUID).
                prompt.Abilities.Select(ability => new DecisionOption(
                    ability.Key.ToString("N"),
                    XmageText.Plain(ability.Value))),
                min: 1,
                max: 1),

            XmagePromptKind.ChooseChoice when prompt.Choice is { Items.Count: > 0 } or { SpecialEnabled: true } => Choices(id, DecisionKind.ChooseOne, prompt,
                XmageText.Plain(prompt.Choice?.Message.Length > 0 ? prompt.Choice.Message : prompt.Message),
                Rows(prompt),
                min: prompt.Choice is { Required: false } || prompt.Choice?.SpecialCanBeEmpty == true ? 0 : 1,
                max: 1),

            XmagePromptKind.ChoosePile => Choices(id, DecisionKind.ChooseOne, prompt, question, PileRows(prompt), 1, 1),

            XmagePromptKind.PlayXMana => new DecisionView(id, DecisionKind.YesNo, question, new[]
            {
                // The X-mana dialog is a confirm: a false answer is refused by XMage
                // (src/TCGEngine.XMage/XmageChoices.cs:173), so only the affirmative is offered. The
                // reference client's confirm key sends exactly Boolean(true) here
                // (scratch/xmage-bridge/xmage-rust/src/game_ui/prompt.rs:145).
                new DecisionOption(Yes, "Confirm"),
            }, 1, 1),

            // Several numbers at once (a combat damage assignment, a distribution) and a number out of a range too
            // large for a list: the protocol has no control for either, so they are asked in steps (XmageFlows).
            XmagePromptKind.GetMultiAmount or XmagePromptKind.GetAmount when XmageFlows.Open(prompt) is { } flow
                => flow.Show(id),

            XmagePromptKind.GetAmount when AmountOptions(prompt.Amount) is { } rows
                => Choices(id, DecisionKind.ChooseAmount, prompt,
                    XmageText.Plain(prompt.Amount?.Label.Length > 0 ? prompt.Amount.Label : prompt.Message),
                    rows, min: 1, max: 1),

            // A dialog this client cannot show (a split no numbers fit, an amount without a range, a choice without rows):
            // XMage's own default answer, in a sentence, so that the player is never left without one.
            XmagePromptKind.GetMultiAmount or XmagePromptKind.GetAmount or XmagePromptKind.ChooseChoice
                when DefaultAnswer(prompt) is not null => new DecisionView(id, DecisionKind.ChooseOne,
                    $"{question} This client cannot show this question; XMage's own default answer can be sent.",
                    new[] { new DecisionOption(DefaultAnswerId, "Send XMage's default answer") }, 1, 1),

            _ => null,
        };
    }

    /// <summary>
    /// A question for an object. XMage closes it with one button, whose word is the whole difference: "Done" ends a choice
    /// that may stay as it is (<c>HumanPlayer.getOptions</c>: the minimum is reached), and without that word it is "Cancel",
    /// which takes the spell back. Leaving the first empty is an answer; the second gets a row of its own, so that nobody
    /// takes a spell back by confirming nothing.
    /// </summary>
    private static DecisionView TargetQuestion(XmagePrompt prompt, DecisionId id, string question, XmageGameProjection ids, XmageGameView? view)
    {
        var rows = Targets(prompt).Select(target => ObjectOption(target, prompt, ids, view)).ToList();
        var most = Math.Max(1, prompt.Max ?? 1);
        if (prompt.Required) return Choices(id, DecisionKind.ChooseTarget, prompt, question, rows, 1, most);
        if (rows.Count == 0 || prompt.Option("UI.right.btn.text") is not null)
            return Choices(id, DecisionKind.ChooseTarget, prompt, question, rows, 0, most);
        most = Math.Min(most, rows.Count);
        rows.Add(new DecisionOption(DecisionOptions.Decline, CancelChoice));
        return Choices(id, DecisionKind.ChooseTarget, prompt, question, rows, 1, most);
    }

    /// <summary>
    /// The calls one submission turns into, in order.
    /// </summary>
    /// <remarks>
    /// <b>One call per object, and the finishing call last.</b> XMage's target loop takes one UUID per
    /// answer and re-asks after each
    /// (<c>HumanPlayer.java:789-815</c>; re-sending an already chosen object removes it, which is how a
    /// player un-picks a target), so a submission of three targets is three <c>sendPlayerUUID</c> calls
    /// followed by the answer that closes the loop. The caller sends them one per prompt push rather than
    /// all at once, so every answer lands in a response slot the server actually has open.
    /// </remarks>
    public static IReadOnlyList<XmageAnswer> Answers(XmagePrompt prompt, DecisionView decision,
        IReadOnlyList<string> selected, XmageGameProjection ids)
    {
        var picked = selected.ToList();
        if (picked is [DefaultAnswerId] && DefaultAnswer(prompt) is { } fallback) return new[] { fallback };
        switch (prompt.Kind)
        {
            case XmagePromptKind.Ask:
                // The left button is the true answer, and at the opening hand that button is the mulligan.
                return new[] { XmageAnswer.YesNo(selected.Contains(Yes) || selected.Contains(RedrawHand)) };

            case XmagePromptKind.PlayMana:
                return selected.Contains(DecisionOptions.Decline)
                    ? new[] { XmageAnswer.YesNo(false) }
                    : Picked(picked, ids);

            case XmagePromptKind.PlayXMana:
                return new[] { XmageAnswer.YesNo(true) };

            case XmagePromptKind.ChoosePile:
                // true is the first pile, false the second (src/TCGEngine.XMage/XmageChoices.cs:359-363).
                return new[] { XmageAnswer.YesNo(selected.Contains("pile1")) };

            case XmagePromptKind.ChooseAbility:
                return picked.SelectMany(choice => Guid.TryParse(choice, out var ability)
                    ? new[] { XmageAnswer.Choose(ability) }
                    : Array.Empty<XmageAnswer>()).ToList();

            case XmagePromptKind.ChooseChoice:
                return picked.Select(choice => choice.StartsWith(XmageChoices.SpecialPrefix, StringComparison.Ordinal)
                    ? XmageAnswer.Item(choice[1..], special: true)
                    : XmageAnswer.Item(choice)).ToList();

            case XmagePromptKind.GetMultiAmount:
                return picked.Where(choice => choice.StartsWith(MultiPrefix, StringComparison.Ordinal))
                    .Select(choice => choice[MultiPrefix.Length..]
                        .Split(' ', StringSplitOptions.RemoveEmptyEntries)
                        .Select(value => int.TryParse(value, out var number) ? number : -1)
                        .ToList())
                    .Where(values => values.All(value => value >= 0))
                    .Select(values => XmageAnswer.Items(values))
                    .Take(1)
                    .ToList();

            case XmagePromptKind.GetAmount:
                return picked.Select(choice => int.TryParse(choice, out var amount)
                    ? XmageAnswer.Amount(amount)
                    : null).Where(answer => answer is not null).Select(answer => answer!).ToList();

            case XmagePromptKind.Target:
                // A target prompt with nothing picked is XMage's "done or cancel": a boolean answer leaves
                // the loop's UUID empty, which is the branch HumanPlayer.java:805-813 reads as finished.
                if (picked.Count == 0 || picked.Contains(DecisionOptions.Decline)) return new[] { XmageAnswer.YesNo(false) };
                var targets = Picked(picked, ids);
                if ((prompt.Max ?? 1) > 1) targets.Add(XmageAnswer.YesNo(false));
                return targets;

            case XmagePromptKind.Select when picked.Contains(SpecialRowId) && SpecialRow(prompt) is not null:
                // XMage's own button (HumanPlayer.selectAttackers: "special" declares every creature that may attack). It
                // then asks the question again with what is left, and the player confirms that as any other.
                return new[] { XmageAnswer.Item(XmageGameCalls.SpecialAction) };

            case XmagePromptKind.Select:
                var choices = Picked(picked, ids);
                choices.Add(XmageAnswer.Done);
                return choices;

            default:
                return Array.Empty<XmageAnswer>();
        }
    }

    /// <summary>The option id of the row that stands for XMage's extra button of a select dialog.</summary>
    public const string SpecialRowId = "special";

    /// <summary>
    /// The row for the extra button XMage puts into a select dialog (<c>Constants.Option.SPECIAL_BUTTON</c>, "All attack"
    /// in <c>HumanPlayer.selectAttackers</c>), in XMage's own word for it; null when the dialog has none.
    /// </summary>
    public static DecisionOption? SpecialRow(XmagePrompt prompt)
        => prompt.Kind == XmagePromptKind.Select && prompt.Option("specialButton") is { Length: > 0 } text
            ? new DecisionOption(SpecialRowId, XmageText.Plain(text)) : null;

    /// <summary>The start of XMage's declare-attackers question (<c>HumanPlayer.selectAttackers</c>).</summary>
    public const string SelectAttackers = "Select attackers";

    /// <summary>The start of XMage's declare-blockers question (<c>HumanPlayer.selectBlockers</c>).</summary>
    public const string SelectBlockers = "Select blockers";

    /// <summary>What the cancel row of a payment says; the client translates it like any server text.</summary>
    public const string CancelPayment = "Cancel the payment";

    /// <summary>What the row says that takes a spell or an ability back instead of choosing its target.</summary>
    public const string CancelChoice = "Cancel";

    /// <summary>What the row that leaves the payment to the bridge says.</summary>
    public const string AutomaticPayment = "Pay automatically";

    /// <summary>
    /// Whether this is a combat declaration: a <c>GAME_SELECT</c> with a list of creatures, or one whose list is
    /// empty because nothing may attack or block any more.
    /// </summary>
    public static bool IsDeclaration(XmagePrompt prompt)
    {
        if (prompt.Kind != XmagePromptKind.Select) return false;
        if (CombatIds(prompt).Count > 0) return true;
        var question = XmageText.Plain(prompt.Message);
        return question.StartsWith(SelectAttackers, StringComparison.Ordinal)
            || question.StartsWith(SelectBlockers, StringComparison.Ordinal);
    }

    /// <summary>
    /// Whether this is XMage's priority window: the <c>GAME_SELECT</c> that asks for nothing in particular
    /// ("Play spells and abilities", "Play instants and activated abilities" - <c>GameImpl.firePriorityEvent</c>).
    /// </summary>
    public static bool IsPriorityWindow(XmagePrompt prompt)
        => prompt.Kind == XmagePromptKind.Select && prompt.Cards.Count == 0 && !IsDeclaration(prompt);

    /// <summary>
    /// What makes two dialogs the same question: the method and the sentence without its counts.
    /// </summary>
    /// <remarks>
    /// A target loop asks "Select two targets (selected 0 of 2, min 2)" and, after the first object,
    /// "(selected 1 of 2, min 2)" (<c>TargetImpl.getMessage</c>). That is one question being answered, while the next
    /// dialog of another effect is a different one, and an answer still queued for the first must not reach it.
    /// </remarks>
    public static string QuestionKey(XmagePrompt prompt)
        => prompt.Method + "|" + Regex.Replace(XmageText.Plain(prompt.Message), @"\d+", "#");

    /// <summary>
    /// The opening-hand question in the own server's form, or null when this is not that question.
    /// </summary>
    /// <remarks>
    /// <c>HumanPlayer.chooseMulligan</c> asks "Mulligan down to 6 cards?" or "Mulligan for free, draw another 7
    /// cards?" with the buttons Mulligan and Keep. The own server asks the same thing in one exact sentence, and the
    /// client words that one in all five languages (<c>DecisionLabels.TryOpeningDeclaration</c>). The number of
    /// counted mulligans follows from XMage's: a paid one leads to one card fewer than the hand it replaces.
    /// </remarks>
    private static DecisionView? OpeningHand(XmagePrompt prompt, DecisionId id, XmageGameView? view)
    {
        if (view is null || XmageText.Plain(prompt.YesLabel) != "Mulligan" || XmageText.Plain(prompt.NoLabel) != "Keep")
            return null;
        var match = MulliganQuestion.Match(XmageText.Plain(prompt.Message));
        if (!match.Success) return null;
        var next = int.Parse(match.Groups["next"].Value, NumberStyles.None, CultureInfo.InvariantCulture);
        var counted = Math.Max(0, 7 - next - (match.Groups["paid"].Success ? 1 : 0));
        return new DecisionView(id, DecisionKind.ChooseOne,
            FormattableString.Invariant($"Opening hand: keep or mulligan? {view.Hand.Count} cards; {counted} counted mulligan(s)."),
            new[]
            {
                new DecisionOption(KeepHand, "Keep opening hand"),
                new DecisionOption(RedrawHand, "Mulligan"),
            }, 1, 1);
    }

    private static readonly Regex MulliganQuestion = new(
        @"^Mulligan (?:(?<paid>down to)|for free, draw another) (?<next>\d{1,2}) cards?\?$", RegexOptions.CultureInvariant);

    /// <summary>The option id of the one row of a question this client cannot show.</summary>
    public const string DefaultAnswerId = "xmage:default";

    /// <summary>
    /// What XMage itself answers when a dialog cannot be answered (<c>HumanPlayer.getMultiAmountWithIndividualConstraints</c>
    /// returns <c>prepareDefaultValues</c>, a choice returns nothing), or null when XMage would not take that answer.
    /// </summary>
    /// <remarks>
    /// Every <c>mage.choices</c> class is a <c>ChoiceImpl</c> that adds no serialized field, so a choice is read by its
    /// superclass chain whatever class it arrived as; only the dialog's own limits decide whether it has a reading.
    /// </remarks>
    public static XmageAnswer? DefaultAnswer(XmagePrompt prompt)
    {
        XmageAnswer? answer = prompt.Kind switch
        {
            XmagePromptKind.GetMultiAmount => XmageAnswer.Items(
                XmageSplit.Of(prompt) is not null && SuggestedSplit(prompt) is { } split ? split : prompt.Amounts.Select(row => row.Min).ToArray()),
            XmagePromptKind.GetAmount when prompt.Amount is { } amount => XmageAnswer.Amount(amount.Min),
            XmagePromptKind.ChooseChoice => XmageAnswer.Cancel(),
            _ => null,
        };
        return answer is not null && XmageChoices.Accepts(prompt, answer) ? answer : null;
    }

    /// <summary>
    /// The sentence a player reads for a dialog this client cannot show. Nothing is sent to XMage for it: an answer
    /// this bridge made up (a vote, a number) would be a decision nobody made.
    /// </summary>
    public static string Refusal(XmagePrompt prompt) => prompt.Kind switch
    {
        XmagePromptKind.GetMultiAmount => "XMage asks for several amounts at once, and no split of them fits its own limits. "
            + "The table keeps waiting for you; conceding ends the game.",
        XmagePromptKind.GetAmount => "XMage asks for a number but names no range for it. "
            + "The table keeps waiting for you; conceding ends the game.",
        _ => $"XMage asks something this client cannot show yet ({prompt.Choice?.ViewClass ?? prompt.Method}). "
            + "The table keeps waiting for you; conceding ends the game.",
    };

    /// <summary>Whether an answer this bridge queued still fits the prompt XMage just sent.</summary>
    /// <remarks>
    /// The queue exists because one submission is several calls. A new push may be a different dialog - the
    /// previous one resolved and the next effect is already asking - so a queued answer is only sent when
    /// the server still accepts it. Anything else is dropped, because firing a stale <c>sendPlayerUUID</c>
    /// into a fresh dialog answers a question the player never asked.
    /// </remarks>
    public static bool StillFits(XmagePrompt prompt, XmageAnswer answer) => XmageChoices.Accepts(prompt, answer);

    // ------------------------------------------------------------------ rows

    private static IEnumerable<DecisionOption> Rows(XmagePrompt prompt)
    {
        if (prompt.Choice is not { } choice) yield break;
        foreach (var row in choice.OrderedItems())
            yield return new DecisionOption(row.Key, XmageText.Plain(row.Label));
        if (choice.SpecialEnabled)
            yield return new DecisionOption(
                XmageChoices.SpecialPrefix + XmageText.Plain(choice.SpecialText),
                XmageText.Plain(choice.SpecialText.Length > 0 ? choice.SpecialText : "Other"));
    }

    /// <summary>
    /// The two rows of a pile question, labelled with the cards XMage put in them.
    /// </summary>
    /// <remarks>
    /// XMage shows a pile dialog as two card windows, and this protocol's decision has one list of rows.
    /// The names of the cards are the server's own data (<c>GameClientMessage.cardsView1</c> and
    /// <c>cardsView2</c>), so listing them keeps the choice meaningful instead of asking a player to pick
    /// between "1" and "2" blind. The count is XMage's too.
    /// </remarks>
    private static IEnumerable<DecisionOption> PileRows(XmagePrompt prompt)
    {
        yield return new DecisionOption("pile1", Pile(prompt.Cards));
        yield return new DecisionOption("pile2", Pile(prompt.SecondCards));
    }

    private static string Pile(IReadOnlyList<XmageCard> cards)
    {
        var names = cards.Take(PileNames).Select(Display).ToList();
        var text = names.Count == 0
            ? "empty pile"
            : string.Join(", ", names) + (cards.Count > PileNames ? ", …" : string.Empty);
        return $"{text} ({cards.Count})";
    }

    private static DecisionOption[]? AmountOptions(XmageAmount? amount)
    {
        if (amount is null || amount.Max < amount.Min) return null;
        var count = amount.Max - amount.Min + 1;
        if (count > AmountRows) return null;
        return Enumerable.Range(amount.Min, count)
            .Select(value => new DecisionOption(
                value.ToString(System.Globalization.CultureInfo.InvariantCulture),
                value.ToString(System.Globalization.CultureInfo.InvariantCulture),
                Amount: value))
            .ToArray();
    }

    private static DecisionView Choices(DecisionId id, DecisionKind kind, XmagePrompt prompt, string question,
        IEnumerable<DecisionOption> options, int min, int max)
    {
        // A minimum of zero is XMage accepting to finish with nothing: its own `required` flag
        // (GameClientMessage.flag), and for a target loop the fact that the button is enabled at all once
        // the minimum is reached (HumanPlayer.java:756-760). The client confirms such a question empty.
        var rows = options.ToList();
        return new DecisionView(id, kind, question, rows, Math.Min(min, rows.Count), Math.Min(Math.Max(max, min), Math.Max(1, rows.Count)));
    }

    /// <summary>The objects this dialog can take: the ones in its window, filtered by XMage's own target list when it sent one.</summary>
    private static IEnumerable<Guid> Targets(XmagePrompt prompt)
    {
        var possible = prompt.OptionIds("possibleTargets");
        if (possible.Count == 0) possible = prompt.OptionIds("chosenTargets").Concat(prompt.Targets).Distinct().ToList();
        var window = prompt.Cards.Select(card => card.Id).ToList();
        if (possible.Count == 0) return window;

        // The intersection when both are present: XMage's `possibleTargets` names what it would accept and
        // `cardsView1` is the window it showed. Asking about an object it did not show, or offering one it
        // would refuse, is either a leak or a dead button.
        var allowed = window.Count == 0 ? possible.ToHashSet() : window.Intersect(possible).ToHashSet();
        var ordered = possible.Where(allowed.Contains).ToList();
        return ordered.Count > 0 ? ordered : window;
    }

    private static DecisionOption ObjectOption(Guid objectId, string label, XmageGameProjection ids)
        => new(objectId.ToString("N"), XmageText.Plain(label), ids.IdOf(objectId));

    private static DecisionOption Option(XmageCard card, XmageGameProjection ids)
        => ObjectOption(card.Id, Display(card), ids);

    /// <summary>
    /// An option for an object id a dialog names, labelled with the card of its own window when it has one.
    /// </summary>
    /// <remarks>
    /// A target dialog's <c>possibleTargets</c> is a list of UUIDs, and the names live in the card window it
    /// sent beside them. When the two disagree - an id with no card in the window - the short id is what the
    /// server itself writes in its own texts (<c>src/TCGEngine.XMage/XmageGame.cs:1257-1258</c>), so the
    /// player reads something XMage would have shown rather than a word this bridge invented.
    /// </remarks>
    private static DecisionOption ObjectOption(Guid objectId, XmagePrompt prompt, XmageGameProjection ids)
        => ObjectOption(objectId, prompt, ids, null);

    /// <summary>An option for an object id, or for a player the table names: the player's name, grouped <c>player</c>.</summary>
    /// <remarks>
    /// A player is a seat and not a card, so the row names the seat in its id and no object of the table. The client
    /// can then take a click on that player's own panel for the answer.
    /// </remarks>
    private static DecisionOption ObjectOption(Guid objectId, XmagePrompt prompt, XmageGameProjection ids, XmageGameView? view)
    {
        var card = prompt.Cards.FirstOrDefault(candidate => candidate.Id == objectId);
        if (card is null && view?.Players.FirstOrDefault(seat => seat.Id == objectId) is { } player)
            return new DecisionOption(PlayerOption(ids.Seat(objectId)), XmageText.Plain(player.Name), Group: PlayerGroup);
        card ??= view?.FindCard(objectId);
        return ObjectOption(objectId, card is null ? $"[{objectId.ToString("N")[..3]}]" : Display(card), ids);
    }

    /// <summary>The group a row naming a player carries, so a reader can tell it from an object.</summary>
    public const string PlayerGroup = "player";

    private const string PlayerPrefix = "player:";

    /// <summary>The option id of a seat, the way this protocol's own modules write it.</summary>
    public static string PlayerOption(PlayerId seat) => PlayerPrefix + seat.Value.ToString(CultureInfo.InvariantCulture);

    /// <summary>
    /// The creatures a combat <c>GAME_SELECT</c> offers - XMage's <c>possibleAttackers</c> or
    /// <c>possibleBlockers</c> - labelled with their names from the table. Empty for every other select.
    /// </summary>
    private static List<DecisionOption> CombatRows(XmagePrompt prompt, XmageGameProjection ids, XmageGameView? view)
    {
        var creatures = CombatIds(prompt);
        return creatures.Select(creature => view?.FindCard(creature) is { } card
                ? ObjectOption(creature, Display(card), ids)
                : ObjectOption(creature, $"[{creature.ToString("N")[..3]}]", ids))
            .ToList();
    }

    /// <summary>The ids of a combat select's <c>possibleAttackers</c> and <c>possibleBlockers</c> options.</summary>
    public static IReadOnlyList<Guid> CombatIds(XmagePrompt prompt)
        => prompt.OptionIds("possibleAttackers").Concat(prompt.OptionIds("possibleBlockers")).Distinct().ToList();

    private static Guid? GuidOf(string choice, XmageGameProjection ids)
        => choice.StartsWith(PlayerPrefix, StringComparison.Ordinal)
            ? int.TryParse(choice.AsSpan(PlayerPrefix.Length), NumberStyles.None, CultureInfo.InvariantCulture, out var seat)
                ? ids.GuidOf(new PlayerId(seat)) : null
            : Guid.TryParse(choice, out var parsed) ? parsed : null;

    /// <summary>The chosen rows as object answers, dropping any row that names no XMage object.</summary>
    private static List<XmageAnswer> Picked(IReadOnlyList<string> picked, XmageGameProjection ids)
        => picked.Select(choice => GuidOf(choice, ids))
            .Where(id => id is not null)
            .Select(id => XmageAnswer.Choose(id!.Value))
            .ToList();

    private static string Display(XmageCard card) => card.DisplayName.Length > 0 ? card.DisplayName : card.Name;
}
