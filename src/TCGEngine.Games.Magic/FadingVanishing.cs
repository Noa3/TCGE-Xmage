// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using System.Globalization;
using System.Text.RegularExpressions;
using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>
/// Fading N (CR 702.32) and Vanishing N (CR 702.63): the permanent enters with N fade or time counters
/// (PrintedEntryCounterSentence), and its upkeep trigger removes one; Fading sacrifices it when none can be removed,
/// Vanishing when the last one is removed.
/// </summary>
internal static partial class FadingVanishing
{
    [GeneratedRegex(@"\A(?<kw>Fading|Vanishing) (?<n>\d{1,2})(?:\s*(?:<i>)?\([^()]*\)(?:</i>)?)?\z", RegexOptions.CultureInvariant)]
    private static partial Regex Line();

    internal static (string Kind, int Amount, bool Fading)? Read(string line) =>
        Line().Match(line.Trim()) is { Success: true } match
        && int.TryParse(match.Groups["n"].Value, NumberStyles.None, CultureInfo.InvariantCulture, out var n) && n > 0
            ? (match.Groups["kw"].Value == "Fading" ? "fade" : "time", n, match.Groups["kw"].Value == "Fading") : null;

    /// <summary>The upkeep sentence the keyword stands for.</summary>
    internal static string? UpkeepText(string name, string line) => Read(line) is { } keyword
        ? keyword.Fading
            ? $"At the beginning of your upkeep, remove a fade counter from {name}. If you can't, sacrifice {name}."
            : $"At the beginning of your upkeep, remove a time counter from {name}. When the last is removed, sacrifice {name}."
        : null;
}

/// <summary>Removes one counter of a kind from the source, and sacrifices it when none could be removed or the last was.</summary>
internal sealed class RemoveCounterOrSacrificeEffect(string kind, bool whenLast) : EffectComponent
{
    internal string Kind { get; } = kind;
    internal bool WhenLast { get; } = whenLast;
    public override string Id => $"remove-counter-or-sacrifice:{Kind}:{(WhenLast ? "last" : "cant")}";
    public override string Describe() => WhenLast
        ? $"remove a {Kind} counter from this permanent; when the last is removed, sacrifice it"
        : $"remove a {Kind} counter from this permanent; if you can't, sacrifice it";

    public override void Resolve(EffectContext context)
    {
        if (context.State.Cards.TryGet(context.Resolution.Source) is not { Zone.Kind: ZoneKind.Battlefield } source) return;
        var counter = source.CountersOfType(Kind).FirstOrDefault(item => item.Amount > 0);
        if (counter is null)
        {
            if (!WhenLast && source.Controller == context.Controller) Sacrifices.One(context.Runtime, source.Id);
            return;
        }
        counter.Add(-1);
        if (counter.Amount == 0) source.Counters.Remove(counter);
        context.Log($"Removed a {Kind} counter.");
        if (WhenLast && source.CounterTotal(Kind) == 0 && source.Controller == context.Controller)
            Sacrifices.One(context.Runtime, source.Id);
    }
}
