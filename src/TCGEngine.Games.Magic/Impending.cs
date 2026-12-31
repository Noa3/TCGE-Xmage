// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using System.Globalization;
using System.Text.RegularExpressions;
using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>
/// Impending N--{cost} (CR 702.176): "If you cast this spell for {cost}, it enters the battlefield with N time counters on it
/// and it's not a creature for as long as it has a time counter on it. At the beginning of your end step, remove a time
/// counter from it. When the last time counter is removed, sacrifice it." The impending cast is the choice
/// <see cref="Choice"/>; the spell carries the counter count onto the battlefield, where the tag marks the permanent as
/// impending until the counters are gone or it leaves.
/// </summary>
internal static partial class Impending
{
    internal const string Choice = "magic.impending";
    internal const string Tag = "magic.impending";
    internal const string CountPrefix = Tag + ":";
    internal const string Counter = "time";

    [GeneratedRegex(@"\AImpending (?<n>\d{1,2})\s*(?:--|—)\s*(?<cost>(?:\{(?:\d{1,2}|[WUBRG])\})+)(?:\s*(?:<i>)?\([^()]*\)(?:</i>)?)?\z",
        RegexOptions.CultureInvariant)]
    private static partial Regex Line();

    internal static bool IsLine(string line) => Line().IsMatch(line.Trim());

    internal static bool IsChosen(IReadOnlyList<string>? choices) => choices?.Contains(Choice, StringComparer.Ordinal) == true;

    internal static (MagicMana.ManaCost Cost, int Counters)? CostOf(CardDefinition definition)
    {
        if (!definition.OracleText.Contains("Impending ", StringComparison.Ordinal) || !MagicCardTypes.IsPermanent(definition.Types)
            || definition.HasType(MagicCardTypes.Land)) return null;
        foreach (var field in definition.OracleText.Split('$'))
            if (Line().Match(field.Trim()) is { Success: true } match
                && int.TryParse(match.Groups["n"].Value, NumberStyles.None, CultureInfo.InvariantCulture, out var count) && count > 0)
            {
                var generic = 0;
                var colors = new List<MagicColors>();
                foreach (Match symbol in Regex.Matches(match.Groups["cost"].Value, @"\{(\d{1,2}|[WUBRG])\}"))
                {
                    var text = symbol.Groups[1].Value;
                    if (char.IsDigit(text[0])) generic += int.Parse(text, CultureInfo.InvariantCulture);
                    else colors.Add(text[0] switch
                    {
                        'W' => MagicColors.White, 'U' => MagicColors.Blue, 'B' => MagicColors.Black, 'R' => MagicColors.Red, _ => MagicColors.Green,
                    });
                }
                return (new MagicMana.ManaCost(generic, colors), count);
            }
        return null;
    }

    internal static int? CountersOf(CardInstance card) =>
        card.Tags.FirstOrDefault(tag => tag.StartsWith(CountPrefix, StringComparison.Ordinal)) is { } tag
        && int.TryParse(tag[CountPrefix.Length..], NumberStyles.None, CultureInfo.InvariantCulture, out var count) ? count : null;

    internal static bool Marked(CardInstance card) => card.Tags.Any(tag => tag.StartsWith(Tag, StringComparison.Ordinal));

    /// <summary>"It's not a creature for as long as it has a time counter on it."</summary>
    internal static bool NotACreature(CardInstance card) => Marked(card) && card.CounterTotal(Counter) > 0;

    internal static void Forget(CardInstance card) => card.Tags.RemoveWhere(tag => tag.StartsWith(Tag, StringComparison.Ordinal));
}

public sealed partial class MagicRules
{
    private IEnumerable<LegalAction> GetImpendingActions(MatchState state, PlayerId player)
    {
        foreach (var id in state.Zone(ZoneId.Of(ZoneKind.Hand, player)).Order.ToArray())
        {
            var definition = state.Cards.GetDefinition(id);
            if (Impending.CostOf(definition) is null) continue;
            var cast = new PlayCardAction { Player = player, Card = id, ChosenModes = [Impending.Choice] };
            if (Validate(state, cast).Accepted) yield return new LegalAction(cast, $"Play {definition.Name} (impending)", definition.Name);
        }
    }

    private static void RecordImpending(MatchState state, CardInstanceId id)
    {
        if (state.Cards.TryGet(id) is { Zone.Kind: ZoneKind.Stack } spell
            && state.Stack.LastOrDefault(entry => entry.Kind == StackItemKind.Spell && entry.SourceCard == id) is { } entry
            && Impending.IsChosen(entry.Resolution.ChosenModes)
            && Impending.CostOf(state.Cards.GetDefinition(id)) is { } impending)
            spell.Tags.Add(Impending.CountPrefix + impending.Counters.ToString(CultureInfo.InvariantCulture));
    }

    // The impending tag rides from the stack onto the battlefield, where it adds the time counters as
    // the permanent enters; any other move retires it.
    private static void TrackImpending(MatchState state, CardInstanceId id, ZoneId to, IEffectRuntime runtime)
    {
        if (state.Cards.TryGet(id) is not { } card || !Impending.Marked(card)) return;
        if (to.Kind == ZoneKind.Battlefield)
        {
            if (Impending.CountersOf(card) is { } count)
                runtime.AddCounter(card.Id, Impending.Counter, count);
        }
        else if (to.Kind != ZoneKind.Stack) Impending.Forget(card);
    }

    // CR 702.176a: at the beginning of its controller's end step, remove a time counter; when the
    // last is removed, sacrifice it.
    private static void RemoveImpending(MatchState state, IEffectRuntime runtime)
    {
        foreach (var card in state.Battlefields.Where(card => card.Controller == state.ActivePlayer && Impending.Marked(card)).ToArray())
        {
            var counter = card.CountersOfType(Impending.Counter).FirstOrDefault(item => item.Amount > 0);
            if (counter is not null)
            {
                counter.Add(-1);
                if (counter.Amount == 0) card.Counters.Remove(counter);
                runtime.Log("Impending removes a time counter.");
            }
            if (state.Cards.TryGet(card.Id) is { Zone.Kind: ZoneKind.Battlefield } departing && departing.CounterTotal(Impending.Counter) == 0)
                Sacrifices.One(runtime, departing.Id);
        }
    }
}
