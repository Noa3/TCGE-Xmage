// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using System.Text.RegularExpressions;
using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>
/// "Whenever one or more +1/+1 counters are put on ~ / another creature you control / a creature you control, ..." and
/// "Whenever a +1/+1 counter is put on ~, ..." (one trigger per counter): TriggerType.OnCountersPut, collected by
/// MagicRules.OnCountersAdded for each placement of +1/+1 counters (CR 122.6, including a permanent entering with them).
/// </summary>
internal static partial class CountersPutTriggers
{
    [GeneratedRegex(@"\AWhenever (?<many>one or more|a) \+1/\+1 counters? (?:is|are) (?:put|placed) on (?<subject>[^,]+?), ", RegexOptions.CultureInvariant)]
    private static partial Regex Head();

    private static CountersPutCondition? ConditionOf(Match head, string name)
    {
        var subject = head.Groups["subject"].Value;
        var perCounter = head.Groups["many"].Value == "a";
        CountersPutSubject? who = subject == name || subject is "this creature" || name.Contains(',') && subject == name[..name.IndexOf(',')]
            ? CountersPutSubject.Self
            : subject switch
            {
                "another creature you control" => CountersPutSubject.AnotherYouControl,
                "a creature you control" => CountersPutSubject.AnyYouControl,
                _ => null,
            };
        return who is { } known ? new CountersPutCondition(known, perCounter) : null;
    }

    internal static TriggeredAbility? Read(XmageCard card, string text, string id, Func<string, IReadOnlyList<IEffect>?> body)
    {
        if (Head().Match(text) is not { Success: true } head || ConditionOf(head, card.Name) is not { } condition) return null;
        var rest = text[head.Length..];
        // A watcher's "it" is the creature that got the counters, which no clause here can name.
        if (condition.Subject != CountersPutSubject.Self && !ExactTriggerBody.ItIsTheSource(head.Value.TrimEnd(',', ' '), card.Name, rest)) return null;
        if (body(rest) is not { } effects || condition.Subject != CountersPutSubject.Self && effects is [TargetedBody]) return null;
        return TargetedTriggerBody.Expand(new TriggeredAbility(id, head.Value.TrimEnd(' ', ','), TriggerType.OnCountersPut, [], [], effects, text,
            [condition], needsOnBattlefield: true, step: ""));
    }

    internal static bool Supports(CardDefinition definition, TriggeredAbility ability) =>
        ability is { Trigger: TriggerType.OnCountersPut, Costs.Count: 0, NeedsOnBattlefield: true, Step.Length: 0, Conditions: [CountersPutCondition condition] }
        && Head().Match(ability.Text) is { Success: true } head && ConditionOf(head, definition.Name) == condition
        && TriggerOncePerTurn.IsPrinted(definition.OracleText, ability.Text)
        && (ability.Targets.Count == 0 && ExactTriggerBody.Matches(ability.Text[head.Length..], definition.Name, ability.Effects)
                && !ExactTriggerBody.HasUnanswerableScry(ability.Effects)
            || ability.Targets.Count > 0 && condition.Subject == CountersPutSubject.Self && TargetedTriggerBody.Supports(definition, ability));
}

internal enum CountersPutSubject { Self, AnotherYouControl, AnyYouControl }

/// <summary>+1/+1 counters were put on the subject; PerCounter triggers once for each counter.</summary>
internal sealed record CountersPutCondition(CountersPutSubject Subject, bool PerCounter) : IEventAwareCondition
{
    public bool IsMet(EffectContext context) => false;
    public string Describe() => Subject switch
    {
        CountersPutSubject.Self => "+1/+1 counters were put on this permanent",
        CountersPutSubject.AnotherYouControl => "+1/+1 counters were put on another creature you control",
        _ => "+1/+1 counters were put on a creature you control",
    };

    public bool IsMetFor(EffectContext context, IReadOnlyList<CardInstanceId> subjects) => subjects is [var card]
        && context.State.Cards.TryGet(card) is { Zone.Kind: ZoneKind.Battlefield } permanent
        && Subject switch
        {
            CountersPutSubject.Self => card == context.Resolution.Source,
            CountersPutSubject.AnotherYouControl => card != context.Resolution.Source && permanent.Controller == context.Controller
                && MagicRules.HasCurrentType(context.State, card, MagicCardTypes.Creature),
            _ => permanent.Controller == context.Controller && MagicRules.HasCurrentType(context.State, card, MagicCardTypes.Creature),
        };
}

public sealed partial class MagicRules
{
    public void OnCountersAdded(MatchState state, CardInstanceId card, string counterType, int amount, IEffectRuntime runtime)
    {
        if (counterType == LevelUp.Counter && amount > 0 && state.Cards.TryGet(card) is { Zone.Kind: ZoneKind.Battlefield } leveled)
        {
            var total = leveled.CounterTotal(LevelUp.Counter);
            foreach (var pending in _triggers.Collect(state, runtime, TriggerType.OnCountersPut, "A level counter was put on a Class.", [card],
                         (definition, ability) => ClassEnchantment.SupportsBecomes(definition, ability)
                             && ability.Conditions is [LevelBecomesCondition becomes]
                             && total - amount < becomes.Level - 1 && total >= becomes.Level - 1))
                _waitingTriggers.Add(pending);
            return;
        }
        // Midnight Clock: the twelfth hour counter crossing, collected on the same counters-put event.
        if (counterType == MidnightClockTriggers.CounterKind && amount > 0
            && state.Cards.TryGet(card) is { Zone.Kind: ZoneKind.Battlefield } clocked)
        {
            var total = clocked.CounterTotal(MidnightClockTriggers.CounterKind);
            if (total - amount < MidnightClockTriggers.Threshold && total >= MidnightClockTriggers.Threshold)
                foreach (var pending in _triggers.Collect(state, runtime, TriggerType.OnCountersPut,
                             "The twelfth hour counter was put on a permanent.", [card], MidnightClockTriggers.Supports))
                    _waitingTriggers.Add(pending);
            return;
        }
        if (counterType != MagicCounters.PlusOnePlusOne || amount <= 0 || state.Cards.TryGet(card) is not { Zone.Kind: ZoneKind.Battlefield }) return;
        foreach (var pending in _triggers.Collect(state, runtime, TriggerType.OnCountersPut, "Counters were put on a permanent.", [card],
                     CountersPutTriggers.Supports))
            for (var copy = 0; copy < (pending.Ability.Conditions is [CountersPutCondition { PerCounter: true }] ? amount : 1); copy++)
                // Each counter's trigger is its own waiting trigger (a fresh id from the engine's sequence).
                _waitingTriggers.Add(copy == 0 ? pending : pending with { Id = $"{TriggerType.OnCountersPut}:{card}:{_triggers.NextSequence++}" });
    }
}
