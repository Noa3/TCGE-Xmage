// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using System.Text.RegularExpressions;
using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>
/// Persist (CR 702.79) and Undying (CR 702.93): "When this creature dies, if it had no -1/-1 (+1/+1) counters on it, return it
/// to the battlefield under its owner's control with a -1/-1 (+1/+1) counter on it." The counters it had are recorded as it
/// leaves the battlefield for a graveyard (tags <c>magic.died-with:+1/+1</c> / <c>-1/-1</c>), since the move clears them.
/// </summary>
internal static partial class PersistUndying
{
    internal const string DiedWithPrefix = "magic.died-with:";

    [GeneratedRegex(@"\A(?<kind>Persist|Undying)(?:\s*(?:<i>)?\([^()]*\)(?:</i>)?)?\z", RegexOptions.CultureInvariant)]
    private static partial Regex Line();

    private static string CounterOf(string kind) => kind == "Persist" ? MagicCounters.MinusOneMinusOne : MagicCounters.PlusOnePlusOne;

    internal static TriggeredAbility? Read(XmageCard card, string line)
    {
        if (Line().Match(line.Trim()) is not { Success: true } match || !card.Types.Contains(MagicCardTypes.Creature, StringComparer.OrdinalIgnoreCase))
            return null;
        var kind = match.Groups["kind"].Value;
        var counter = CounterOf(kind);
        return new TriggeredAbility($"{card.Id}:{kind.ToLowerInvariant()}", kind, TriggerType.OnDestroyed, [], [],
            [new ReturnDiedWithCounterEffect(counter)], line.Trim(), [new DiesAsItselfCondition(), new DiedWithoutCounterCondition(counter)],
            needsOnBattlefield: false, step: "");
    }

    internal static bool Supports(CardDefinition definition, TriggeredAbility ability) =>
        ability is { Trigger: TriggerType.OnDestroyed, Targets.Count: 0, Costs.Count: 0,
            Effects: [ReturnDiedWithCounterEffect effect], Conditions: [DiesAsItselfCondition, DiedWithoutCounterCondition condition] }
        && Line().Match(ability.Text) is { Success: true } match && CounterOf(match.Groups["kind"].Value) is var counter
        && effect.Counter == counter && condition.Counter == counter
        && ability.Id == definition.Id + ":" + match.Groups["kind"].Value.ToLowerInvariant()
        && TriggerOncePerTurn.IsPrinted(definition.OracleText, ability.Text);

    /// <summary>Records the counters a permanent had as it goes to a graveyard from the battlefield.</summary>
    internal static void RecordDeparture(CardInstance card)
    {
        foreach (var counter in new[] { MagicCounters.PlusOnePlusOne, MagicCounters.MinusOneMinusOne })
            if (card.CounterTotal(counter) > 0) card.Tags.Add(DiedWithPrefix + counter);
    }

    internal static void ForgetDeparture(MatchState state, CardInstanceId id, ZoneId from)
    {
        if (from.Kind == ZoneKind.Graveyard && state.Cards.TryGet(id) is { } card)
            card.Tags.RemoveWhere(tag => tag.StartsWith(DiedWithPrefix, StringComparison.Ordinal));
    }
}

/// <summary>Intervening "if it had no [counter] counters on it" (last known information).</summary>
internal sealed class DiedWithoutCounterCondition(string counter) : ICondition
{
    internal string Counter { get; } = counter;

    public bool IsMet(EffectContext context) =>
        context.State.Cards.TryGet(context.Resolution.Source) is { } card && !card.Tags.Contains(PersistUndying.DiedWithPrefix + Counter);

    public string Describe() => $"it had no {Counter} counters on it";
}

/// <summary>Returns the dead source from its owner's graveyard to the battlefield with one counter of the given kind.</summary>
internal sealed class ReturnDiedWithCounterEffect(string counter) : EffectComponent
{
    internal string Counter { get; } = counter;
    public override string Id => "return-died-with-counter:" + Counter;
    public override string Describe() => $"return it to the battlefield with a {Counter} counter on it";

    public override void Resolve(EffectContext context)
    {
        if (context.State.Cards.TryGet(context.Resolution.Source) is not { } card || card.Zone != ZoneId.Of(ZoneKind.Graveyard, card.Owner)) return;
        context.Runtime.MoveCard(card.Id, ZoneId.Battlefield);
        if (context.State.Cards.TryGet(card.Id) is { Zone.Kind: ZoneKind.Battlefield })
            context.Runtime.AddCounter(card.Id, Counter, 1);
    }
}
