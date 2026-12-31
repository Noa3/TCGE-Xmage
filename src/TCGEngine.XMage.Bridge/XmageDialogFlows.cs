// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using System.Globalization;
using TCGEngine.Core;
using TCGEngine.XMage;

namespace TCGEngine.XMage.Bridge;

/// <summary>
/// What a question asked in steps does with the player's choice: asks the next step, or sends the one answer.
/// </summary>
/// <param name="Next">The next step, or null when the question is finished.</param>
/// <param name="Send">The answers to send to XMage when it is finished.</param>
/// <param name="Refusal">The sentence for a choice that is no answer to this step; nothing changes then.</param>
public sealed record XmageFlowStep(XmageFlow? Next, IReadOnlyList<XmageAnswer>? Send, string? Refusal = null);

/// <summary>
/// One XMage dialog that this bridge asks in several steps, because the protocol's decisions have no control for
/// what it asks (a number among thousands, a split of a number over rows). Nothing reaches XMage until the last step.
/// </summary>
public abstract class XmageFlow
{
    /// <summary>The decision to show for this step.</summary>
    public abstract DecisionView Show(DecisionId id);

    /// <summary>Takes the option the player chose in this step.</summary>
    public abstract XmageFlowStep Take(IReadOnlyList<string> selected);

    private const string Unknown = "That is not one of the answers to this question.";

    /// <summary>The step that stays as it is.</summary>
    protected static XmageFlowStep NotAnAnswer() => new(null, null, Unknown);
}

/// <summary>The steps XMage's number and split dialogs are asked in.</summary>
public static class XmageFlows
{
    /// <summary>The first step of a dialog this bridge asks in steps, or null for one it asks in one decision.</summary>
    public static XmageFlow? Open(XmagePrompt prompt) => prompt.Kind switch
    {
        XmagePromptKind.GetMultiAmount when XmageSplit.Of(prompt) is { } plan => new XmageSplitChoice(plan),
        XmagePromptKind.GetAmount when prompt.Amount is { } amount && amount.Max >= amount.Min
            && (long)amount.Max - amount.Min + 1 > XmageAmountRange.Rows
            => new XmageAmountFlow(
                XmageText.Plain(amount.Label.Length > 0 ? amount.Label : prompt.Message), amount.Min, amount.Max),
        _ => null,
    };

    /// <summary>
    /// The answer of a dialog that has only one answer to give, or null. XMage itself does not ask a person such a
    /// dialog, but a computer's or an older server's may arrive; asking the player to confirm the only split is no help.
    /// </summary>
    public static IReadOnlyList<XmageAnswer>? Forced(XmagePrompt prompt)
    {
        if (prompt.Kind != XmagePromptKind.GetMultiAmount || XmageSplit.Of(prompt) is not { } plan || !plan.IsUnique) return null;
        return XmagePromptMap.SuggestedSplit(prompt) is { } split && plan.Fits(split)
            ? new[] { XmageAnswer.Items(split) }
            : null;
    }
}

/// <summary>
/// The rows an amount is offered as: the numbers themselves when there are few, else the groups of numbers that start
/// with the same digits (tens first, then ones; hundreds first, when the range is that large).
/// </summary>
public static class XmageAmountRange
{
    /// <summary>How many rows one step offers.</summary>
    public const int Rows = 40;

    private const string Prefix = "range:";

    /// <summary>The rows for the numbers from <paramref name="low"/> to <paramref name="high"/>.</summary>
    public static IReadOnlyList<DecisionOption> Options(long low, long high)
    {
        var rows = new List<DecisionOption>();
        if (high < low) return rows;
        if (high - low + 1 <= Rows)
        {
            for (var number = low; number <= high; number++) rows.Add(Number(number));
            return rows;
        }

        var size = 10L;
        while (FloorDiv(high, size) - FloorDiv(low, size) + 1 > Rows) size *= 10;
        for (var group = FloorDiv(low, size); group <= FloorDiv(high, size); group++)
        {
            var start = Math.Max(low, group * size);
            var end = Math.Min(high, group * size + size - 1);
            rows.Add(start == end ? Number(start)
                : new DecisionOption(Prefix + Text(start) + ":" + Text(end), $"{start}\u2013{end}", Amount: (int)start));
        }

        return rows;
    }

    /// <summary>The numbers a group row stands for, or null when the id is a single number or none.</summary>
    public static (long Low, long High)? Group(string id)
    {
        if (!id.StartsWith(Prefix, StringComparison.Ordinal)) return null;
        var parts = id[Prefix.Length..].Split(':');
        return parts.Length == 2
            && long.TryParse(parts[0], NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out var low)
            && long.TryParse(parts[1], NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out var high) && low < high
            ? (low, high) : null;
    }

    /// <summary>The number a row id names, or null.</summary>
    public static long? Value(string id) => long.TryParse(id, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out var value)
        ? value : null;

    private static DecisionOption Number(long number) => new(Text(number), Text(number), Amount: (int)number);

    private static string Text(long number) => number.ToString(CultureInfo.InvariantCulture);

    private static long FloorDiv(long value, long size) => value >= 0 ? value / size : -((-value + size - 1) / size);
}

/// <summary>A number out of a range too large for one list: group first, then the number in it.</summary>
public sealed class XmageAmountFlow : XmageFlow
{
    private readonly string _question;
    private readonly long _low;
    private readonly long _high;

    /// <param name="question">XMage's question, which names what the number is for.</param>
    /// <param name="low">The smallest number the step offers.</param>
    /// <param name="high">The largest number the step offers.</param>
    public XmageAmountFlow(string question, long low, long high)
    {
        _question = question;
        _low = low;
        _high = high;
    }

    /// <inheritdoc />
    public override DecisionView Show(DecisionId id)
        => new(id, DecisionKind.ChooseAmount, $"{_question} (between {_low} and {_high})", XmageAmountRange.Options(_low, _high), 1, 1);

    /// <inheritdoc />
    public override XmageFlowStep Take(IReadOnlyList<string> selected)
    {
        if (selected.Count != 1) return NotAnAnswer();
        if (XmageAmountRange.Group(selected[0]) is { } group && group.Low >= _low && group.High <= _high)
            return new XmageFlowStep(new XmageAmountFlow(_question, group.Low, group.High), null);
        return XmageAmountRange.Value(selected[0]) is { } value && value >= _low && value <= _high
            ? new XmageFlowStep(null, new[] { XmageAnswer.Amount((int)value) })
            : NotAnAnswer();
    }
}

/// <summary>The rows of a split and the limits of its total, as XMage stated them.</summary>
public sealed class XmageSplit
{
    private XmageSplit(string title, IReadOnlyList<XmageAmount> rows, long low, long high)
    {
        Title = title;
        Rows = rows;
        Low = low;
        High = high;
    }

    /// <summary>XMage's question, which says what is being split.</summary>
    public string Title { get; }

    /// <summary>The rows, each with the object it is for and its own limits.</summary>
    public IReadOnlyList<XmageAmount> Rows { get; }

    /// <summary>The least the rows add up to.</summary>
    public long Low { get; }

    /// <summary>The most the rows add up to.</summary>
    public long High { get; }

    /// <summary>The split of a dialog, or null when it has no rows or no numbers fit its limits.</summary>
    public static XmageSplit? Of(XmagePrompt prompt)
    {
        if (prompt.Kind != XmagePromptKind.GetMultiAmount || prompt.Amounts.Count == 0) return null;
        var question = XmageText.Plain(prompt.Message);
        var plan = new XmageSplit(question.Length > 0 ? question : prompt.Option("title") ?? "Split the amount",
            prompt.Amounts, prompt.Min ?? 0, prompt.Max ?? int.MaxValue);
        return plan.Rows.All(row => row.Min <= row.Max)
            && plan.Rows.Sum(row => (long)row.Min) <= plan.High && plan.Rows.Sum(row => (long)row.Max) >= plan.Low
            && plan.Low <= plan.High ? plan : null;
    }

    /// <summary>Whether these numbers are a split XMage takes: each inside its row, the total inside the limits.</summary>
    public bool Fits(IReadOnlyList<int> values)
        => values.Count == Rows.Count && values.Select((value, index) => Rows[index].Contains(value)).All(inside => inside)
            && values.Sum(value => (long)value) >= Low && values.Sum(value => (long)value) <= High;

    /// <summary>Whether exactly one split fits, which is the one XMage's own dialog would not ask about.</summary>
    public bool IsUnique
    {
        get
        {
            var least = Rows.Sum(row => (long)row.Min);
            var most = Rows.Sum(row => (long)row.Max);
            var low = Math.Max(Low, least);
            var high = Math.Min(High, most);
            return low == high && (Rows.Count(row => row.Min < row.Max) <= 1 || low == least || low == most);
        }
    }

    /// <summary>
    /// The numbers the next row may take after the earlier rows took <paramref name="chosen"/>: inside the row's own limits,
    /// and so that the rows after it can still bring the total inside its limits.
    /// </summary>
    public (long Low, long High) Next(IReadOnlyList<int> chosen)
    {
        var index = chosen.Count;
        var given = chosen.Sum(value => (long)value);
        var restLeast = Rows.Skip(index + 1).Sum(row => (long)row.Min);
        var restMost = Rows.Skip(index + 1).Sum(row => (long)row.Max);
        return (Math.Max(Rows[index].Min, Low - given - restMost), Math.Min(Rows[index].Max, High - given - restLeast));
    }

    /// <summary>The total in the words a player reads: one number, or the limits.</summary>
    public string Total => Low == High ? Text(Low) : High >= int.MaxValue ? Text(Low) + "+" : Text(Low) + "-" + Text(High);

    /// <summary>The split in the words a player reads: each row's object and its number.</summary>
    public string Describe(IReadOnlyList<int> values)
        => string.Join(", ", Rows.Select((row, index) => $"{RowName(row.Label)} {values[index]}"));

    /// <summary>A row's object as a player reads it: XMage writes "Dawnstrike Paladin, P/T: 2/4" (<c>CombatGroup</c>), and a number behind that reads as a third value.</summary>
    public static string RowName(string label)
    {
        var name = XmageText.Plain(label);
        const string stats = ", P/T: ";
        var at = name.LastIndexOf(stats, StringComparison.Ordinal);
        return at > 0 ? $"{name[..at]} ({name[(at + stats.Length)..]})" : name;
    }

    private static string Text(long number) => number.ToString(CultureInfo.InvariantCulture);
}

/// <summary>The first question of a split: XMage's own split, or divide it freely.</summary>
public sealed class XmageSplitChoice : XmageFlow
{
    /// <summary>The option id of the row that starts dividing by hand.</summary>
    public const string Divide = "divide";

    private readonly XmageSplit _plan;

    /// <param name="plan">The split to ask about.</param>
    public XmageSplitChoice(XmageSplit plan) => _plan = plan;

    private IReadOnlyList<int> Suggested => XmagePromptMap.SuggestedSplit(_plan.Rows, _plan.Low, _plan.High)
        ?? _plan.Rows.Select(row => row.Min).ToArray();

    /// <inheritdoc />
    public override DecisionView Show(DecisionId id)
        => new(id, DecisionKind.ChooseOne, _plan.Title, new[]
        {
            new DecisionOption(XmagePromptMap.MultiPrefix + string.Join(' ', Suggested), "XMage's split: " + _plan.Describe(Suggested)),
            new DecisionOption(Divide, "Divide it myself"),
        }, 1, 1);

    /// <inheritdoc />
    public override XmageFlowStep Take(IReadOnlyList<string> selected)
    {
        if (selected is [Divide]) return XmageSplitRow.Begin(_plan, Array.Empty<int>());
        return selected is [var only] && only == XmagePromptMap.MultiPrefix + string.Join(' ', Suggested) && _plan.Fits(Suggested)
            ? new XmageFlowStep(null, new[] { XmageAnswer.Items(Suggested) })
            : NotAnAnswer();
    }
}

/// <summary>One row of a split, asked with what is still left to give.</summary>
public sealed class XmageSplitRow : XmageFlow
{
    private readonly XmageSplit _plan;
    private readonly IReadOnlyList<int> _chosen;
    private readonly long _low;
    private readonly long _high;

    private XmageSplitRow(XmageSplit plan, IReadOnlyList<int> chosen, long low, long high)
    {
        _plan = plan;
        _chosen = chosen;
        _low = low;
        _high = high;
    }

    /// <summary>
    /// The step after the rows in <paramref name="chosen"/>: the next row that has a choice, or the review when the
    /// remaining rows are fixed by the limits.
    /// </summary>
    public static XmageFlowStep Begin(XmageSplit plan, IReadOnlyList<int> chosen)
    {
        var values = chosen.ToList();
        while (values.Count < plan.Rows.Count)
        {
            var (low, high) = plan.Next(values);
            if (low > high) return NotAnAnswer();
            if (low < high) return new XmageFlowStep(new XmageSplitRow(plan, values, low, high), null);
            values.Add((int)low);
        }

        return new XmageFlowStep(new XmageSplitReview(plan, values), null);
    }

    /// <inheritdoc />
    public override DecisionView Show(DecisionId id)
    {
        var row = _plan.Rows[_chosen.Count];
        var given = _chosen.Sum(value => (long)value);
        var question = $"{_plan.Title}: how many for {XmageSplit.RowName(row.Label)}? {given} of {_plan.Total} given so far";
        return new DecisionView(id, DecisionKind.ChooseAmount,
            _high - _low + 1 > XmageAmountRange.Rows ? $"{question} (between {_low} and {_high})" : question,
            XmageAmountRange.Options(_low, _high), 1, 1);
    }

    /// <inheritdoc />
    public override XmageFlowStep Take(IReadOnlyList<string> selected)
    {
        if (selected.Count != 1) return NotAnAnswer();
        if (XmageAmountRange.Group(selected[0]) is { } group && group.Low >= _low && group.High <= _high)
            return new XmageFlowStep(new XmageSplitRow(_plan, _chosen, group.Low, group.High), null);
        if (XmageAmountRange.Value(selected[0]) is not { } value || value < _low || value > _high) return NotAnAnswer();
        return Begin(_plan, _chosen.Append((int)value).ToList());
    }
}

/// <summary>The last step of a split: what will be sent, to send it or to start over.</summary>
public sealed class XmageSplitReview : XmageFlow
{
    private const string Send = "send";
    private const string Again = "again";

    private readonly XmageSplit _plan;
    private readonly IReadOnlyList<int> _values;

    internal XmageSplitReview(XmageSplit plan, IReadOnlyList<int> values)
    {
        _plan = plan;
        _values = values;
    }

    /// <inheritdoc />
    public override DecisionView Show(DecisionId id)
        => new(id, DecisionKind.ChooseOne, $"{_plan.Title}: {_plan.Describe(_values)}", new[]
        {
            new DecisionOption(Send, "Send this split"),
            new DecisionOption(Again, "Start over"),
        }, 1, 1);

    /// <inheritdoc />
    public override XmageFlowStep Take(IReadOnlyList<string> selected)
    {
        if (selected is [Again]) return XmageSplitRow.Begin(_plan, Array.Empty<int>());
        return selected is [Send] && _plan.Fits(_values) ? new XmageFlowStep(null, new[] { XmageAnswer.Items(_values) }) : NotAnAnswer();
    }
}
