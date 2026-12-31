// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using System.Globalization;
using System.Text.RegularExpressions;
using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>
/// Graft N (CR 702.58): the permanent enters with N +1/+1 counters (PrintedEntryCounterSentence), and "whenever another
/// creature enters the battlefield, if this permanent has a +1/+1 counter on it, you may move a +1/+1 counter from this
/// permanent onto that creature" — an entry watcher whose pending trigger carries the arriving creature as its trigger
/// object (MagicRules.CollectEntryWatchers).
/// </summary>
internal static partial class Graft
{
    [GeneratedRegex(@"\AGraft (?<n>\d{1,2})(?:\s*(?:<i>)?\([^()]*\)(?:</i>)?)?\z", RegexOptions.CultureInvariant)]
    private static partial Regex Line();

    internal static int? Amount(string line) =>
        Line().Match(line.Trim()) is { Success: true } match && int.TryParse(match.Groups["n"].Value, NumberStyles.None, CultureInfo.InvariantCulture, out var n)
            && n > 0 ? n : null;

    internal static TriggeredAbility? Read(XmageCard card, string line) =>
        Amount(line) is null ? null
            : new TriggeredAbility($"{card.Id}:graft", "Graft", TriggerType.OnEnterBattlefield, [], [],
                [new OptionalTriggerEffect([new GraftMoveCounterEffect()])], line.Trim(), [new EntryWatchCondition(true, false, null)]);

    internal static bool Supports(CardDefinition definition, TriggeredAbility ability) =>
        ability is { Trigger: TriggerType.OnEnterBattlefield, Costs.Count: 0, Targets.Count: 0,
            Effects: [OptionalTriggerEffect { Inner: [GraftMoveCounterEffect] }],
            Conditions: [EntryWatchCondition { Another: true, YouControl: false, Subtype: null, IncludesSelf: false, OpponentControls: false }] }
        && ability.Id == definition.Id + ":graft" && Amount(ability.Text) is not null;

    internal static bool IsGraft(TriggeredAbility ability) => ability.Id.EndsWith(":graft", StringComparison.Ordinal)
        && ability.Effects is [OptionalTriggerEffect { Inner: [GraftMoveCounterEffect] }];
}

/// <summary>Moves a +1/+1 counter from this permanent onto the creature whose arrival triggered the ability.</summary>
internal sealed class GraftMoveCounterEffect : EffectComponent
{
    public override string Id => "graft-move-counter";
    public override string Describe() => "move a +1/+1 counter from this permanent onto that creature";

    public override void Resolve(EffectContext context)
    {
        if (context.State.Cards.TryGet(context.Resolution.Source) is not { Zone.Kind: ZoneKind.Battlefield } source
            || context.Resolution.TriggerObject is not { } arrived
            || context.State.Cards.TryGet(arrived.Card) is not { Zone.Kind: ZoneKind.Battlefield } creature
            || !MagicRules.HasCurrentType(context.State, creature.Id, MagicCardTypes.Creature)) return;
        var counter = source.CountersOfType(MagicCounters.PlusOnePlusOne).FirstOrDefault(item => item.Amount > 0);
        if (counter is null) return;
        counter.Add(-1);
        if (counter.Amount == 0) source.Counters.Remove(counter);
        context.Runtime.AddCounter(creature.Id, MagicCounters.PlusOnePlusOne, 1);
        context.Log("A +1/+1 counter was moved (graft).");
    }
}
