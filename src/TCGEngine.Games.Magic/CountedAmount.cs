// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using System.Collections.Concurrent;
using System.Text.RegularExpressions;
using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>
/// One instruction whose amount is "for each &lt;count&gt;" ("create a 1/1 green Saproling creature token for each land you
/// control", "you gain 1 life for each card in your hand", "~ gets +1/+1 until end of turn for each Elf you control"): the
/// amount is the per-each amount times a <see cref="ForEachCount"/> count taken as the instruction resolves (CR 608.2h).
/// The sentence is rewritten to one with X in the amount's place, and is read once per X by the reader the caller names;
/// it is read only when X = 1, 2 and 3 read to the same instructions, so the count is the only thing that changes.
/// </summary>
internal static partial class CountedAmount
{
    [GeneratedRegex(@"\A(?<head>.+?) for each (?<each>[^.,]+?)(?<tail> until end of turn)?\z", RegexOptions.CultureInvariant)]
    private static partial Regex ForEach();

    [GeneratedRegex(@"\b(?<verb>[Cc]reates?|[Pp]ut) (?<n>a|an|one|two|three|four|five) (?<token>.+?) (?<noun>token|tokens)(?<onto> onto the battlefield)?(?<with>(?: with .+)?)\z", RegexOptions.CultureInvariant)]
    private static partial Regex CreateTokens();

    [GeneratedRegex(@"(?<sign>[+-])(?<p>\d)/(?<psign>[+-])(?<t>\d)", RegexOptions.CultureInvariant)]
    private static partial Regex Pump();

    [GeneratedRegex(@"\b(?<verb>deals|gains?|loses?) (?<n>\d+) (?<what>damage|life)\b", RegexOptions.CultureInvariant)]
    private static partial Regex DamageOrLife();

    [GeneratedRegex(@"\b(?<verb>[Dd]raws?|[Mm]ills?|[Dd]iscards?) (?<n>a|one|two|three) cards?\b", RegexOptions.CultureInvariant)]
    private static partial Regex Cards();

    [GeneratedRegex(@"\b(?<verb>[Pp]uts?) (?<n>a|an|one|two|three) (?<kind>\+1/\+1|-1/-1|[a-z]+) counters? on\b", RegexOptions.CultureInvariant)]
    private static partial Regex Counters();

    /// <summary>The sentence with X for its amount, the per-each multiplier and the "for each" clause; null for any other shape.</summary>
    internal static (string Template, int Per, string Each)? Split(string sentence)
    {
        var text = sentence.Trim().TrimEnd('.');
        if (ForEach().Match(text) is not { Success: true } match) return null;
        var head = match.Groups["head"].Value;
        var each = match.Groups["each"].Value.Trim();
        var tail = match.Groups["tail"].Value;
        // One instruction only: a second clause would be multiplied too, or not, and the sentence does not say which.
        if (head.Contains(" and ", StringComparison.Ordinal) || head.Contains(", ", StringComparison.Ordinal)
            || head.Contains(" then ", StringComparison.Ordinal) || head.Contains(" for each ", StringComparison.Ordinal)
            || each.Contains(" this way", StringComparison.Ordinal) || head.Contains('X')) return null;
        string? template = null;
        var per = 0;
        var hits = 0;
        if (CreateTokens().Match(head) is { Success: true } create)
        {
            hits++;
            per = SpellInterpreter.Number(create.Groups["n"].Value);
            template = head[..create.Index] + create.Groups["verb"].Value + " X " + create.Groups["token"].Value + " tokens"
                + create.Groups["onto"].Value + create.Groups["with"].Value;
        }
        if (Pump().Matches(head) is { Count: 1 } pumps)
        {
            hits++;
            var pump = pumps[0];
            var p = int.Parse(pump.Groups["p"].Value, System.Globalization.CultureInfo.InvariantCulture);
            var t = int.Parse(pump.Groups["t"].Value, System.Globalization.CultureInfo.InvariantCulture);
            if (p != 0 && t != 0 && p != t) return null;
            per = Math.Max(p, t);
            template = head[..pump.Index] + pump.Groups["sign"].Value + (p == 0 ? "0" : "X") + "/" + pump.Groups["psign"].Value
                + (t == 0 ? "0" : "X") + head[(pump.Index + pump.Length)..];
        }
        if (DamageOrLife().Matches(head) is { Count: 1 } amounts)
        {
            hits++;
            var amount = amounts[0];
            per = int.Parse(amount.Groups["n"].Value, System.Globalization.CultureInfo.InvariantCulture);
            template = head[..amount.Index] + amount.Groups["verb"].Value + " X " + amount.Groups["what"].Value + head[(amount.Index + amount.Length)..];
        }
        if (Cards().Matches(head) is { Count: 1 } cards)
        {
            hits++;
            var card = cards[0];
            per = SpellInterpreter.Number(card.Groups["n"].Value);
            template = head[..card.Index] + card.Groups["verb"].Value + " X cards" + head[(card.Index + card.Length)..];
        }
        if (Counters().Matches(head) is { Count: 1 } counters)
        {
            hits++;
            var counter = counters[0];
            per = SpellInterpreter.Number(counter.Groups["n"].Value);
            template = head[..counter.Index] + counter.Groups["verb"].Value + " X " + counter.Groups["kind"].Value + " counters on"
                + head[(counter.Index + counter.Length)..];
        }
        if (hits != 1 || template is null || per <= 0) return null;
        return (template + tail + ".", per, each);
    }

    [GeneratedRegex(@"\A(?<head>[^$]+?),? where X is (?:the (?<greatest>greatest )?number of (?<plural>[^.]+?)|(?<devotion>your devotion to [a-z ]+?))\.?\z", RegexOptions.CultureInvariant)]
    private static partial Regex WhereXIsTheNumberOf();

    [GeneratedRegex(@"(?<![{\w])X(?![}\w])", RegexOptions.CultureInvariant)]
    private static partial Regex XWord();

    /// <summary>The sentence with X in its counted amount's place, for either counted form; null for any other shape.</summary>
    internal static string? TemplateOf(string sentence) => CountedEqualTo.Rewrite(sentence) is { } equalTo ? TemplateOf(equalTo) :
        Split(sentence) is var (template, _, _) ? template
        : WhereXIsTheNumberOf().Match(sentence.Trim()) is { Success: true } where && XWord().IsMatch(where.Groups["head"].Value)
            ? where.Groups["head"].Value.TrimEnd(',') + "." : null;

    /// <summary>The counted instruction, or null when the count or the rewritten sentence does not read.</summary>
    internal static CountedProgramEffect? Read(string sentence, string cardName, Func<string, IReadOnlyList<IEffect>?> read,
        bool onBattlefield = true)
    {
        if (CountedEqualTo.Rewrite(sentence) is { } equalTo) sentence = equalTo;
        if (Split(sentence) is var (template, per, each))
        {
            if (ForEachCount.Read(each, cardName, onBattlefield) is not { } count) return null;
            var effect = new CountedProgramEffect(template, per, count, read) { Each = each };
            return effect.Readable() ? effect : null;
        }
        // "..., where X is the number of <plural>": the clause names the count; X stands in the instruction as printed.
        if (WhereXIsTheNumberOf().Match(sentence.Trim()) is { Success: true } where && XWord().IsMatch(where.Groups["head"].Value)
            && !where.Groups["head"].Value.Contains("where X", StringComparison.Ordinal)
            && (where.Groups["devotion"].Success ? Devotion.Read(where.Groups["devotion"].Value)
                : where.Groups["greatest"].Success ? ForEachCount.ReadGreatestShared(where.Groups["plural"].Value)
                : ForEachCount.ReadNumberOf(where.Groups["plural"].Value, cardName, onBattlefield)) is { } number)
        {
            var effect = new CountedProgramEffect(where.Groups["head"].Value.TrimEnd(',') + ".", 1, number, read);
            return effect.Readable() ? effect : null;
        }
        return null;
    }
}

/// <summary>Runs a counted instruction: the count taken now, times the per-each amount, read into the rewritten sentence.</summary>
internal sealed class CountedProgramEffect(string template, int per, ForEachCount.Count count, Func<string, IReadOnlyList<IEffect>?> read)
    : EffectComponent
{
    private readonly ConcurrentDictionary<int, IReadOnlyList<IEffect>?> _programs = new();

    internal string Template { get; } = template;

    /// <summary>The "for each" clause the count was read from ("nonbasic land defending player controls"), when there is one.</summary>
    internal string? Each { get; init; }

    public override string Id => "counted:" + Template;

    public override string Describe() => ProgramFor(per * 2) is { } sample
        ? string.Join(", ", sample.Select(effect => effect.Describe())) + " (for each counted)"
        : Template;

    internal IReadOnlyList<IEffect>? ProgramFor(int x) => _programs.GetOrAdd(x, value =>
        AnnouncedXSpell.TextsFor(Template, value).Distinct().Select(text =>
        {
            try { return read(text); }
            catch (ArgumentException) { return null; }
        }).FirstOrDefault(effects => effects is { Count: > 0 }));

    /// <summary>The instructions of a sample count, for callers that admit a program by its instruction kinds.</summary>
    internal IReadOnlyList<IEffect> Effects() => ProgramFor(per * 2) ?? [];

    internal bool Readable()
    {
        var programs = new[] { 1, 2, 3 }.Select(n => ProgramFor(per * n)).ToArray();
        if (programs.Any(program => program is null)) return false;
        var shape = programs[0]!.Select(effect => effect.GetType()).ToArray();
        return programs.All(program => program!.Select(effect => effect.GetType()).SequenceEqual(shape)
            && !program!.Any(effect => ExactTriggerBody.IsQuestion(effect) || effect is CountedProgramEffect));
    }

    /// <summary>The number this instruction is read for now: the count times the per-each amount (CR 608.2h).</summary>
    internal int CountNow(EffectContext context) =>
        context.State.Cards.TryGet(context.Resolution.Source) is { } source ? per * Math.Max(0, count(context.State, source)) : 0;

    public override void Resolve(EffectContext context)
    {
        // CR 802.2a: "defending player" counted for each attacking creature in an attack on several players (PerAttackerCount).
        if (PerAttackerCount.TryResolve(this, context, per, count)) return;
        var x = CountNow(context);
        if (x == 0)
        {
            context.Runtime.Log("The count is zero; nothing happens.");
            return;
        }
        if (ProgramFor(x) is not { } program)
        {
            context.Runtime.Log($"The counted instruction is not read for {x}.");
            return;
        }
        foreach (var effect in program) EffectExecutor.Execute(effect, context);
    }
}
