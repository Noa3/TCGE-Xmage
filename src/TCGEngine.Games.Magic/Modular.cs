// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using System.Globalization;
using System.Text.RegularExpressions;
using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>
/// Modular N (CR 702.43): the permanent enters with N +1/+1 counters (PrintedEntryCounterSentence), and "when it dies, you
/// may put its +1/+1 counters on target artifact creature" — a targeted death trigger whose amount is the number of +1/+1
/// counters it had as it left (recorded on the card in MagicRules.OnBattlefieldDeparture, last known information).
/// </summary>
internal static partial class Modular
{
    internal const string CountPrefix = "magic.modular-counters:";
    private const string Body = "put a +1/+1 counter on target artifact creature.";

    [GeneratedRegex(@"\AModular (?<n>\d{1,2})(?:\s*(?:<i>)?\([^()]*\)(?:</i>)?)?\z", RegexOptions.CultureInvariant)]
    private static partial Regex Line();

    internal static int? Amount(string line) =>
        Line().Match(line.Trim()) is { Success: true } match && int.TryParse(match.Groups["n"].Value, NumberStyles.None, CultureInfo.InvariantCulture, out var n)
            && n > 0 ? n : null;

    internal static bool Has(CardDefinition definition) =>
        definition.OracleText.Contains("Modular ", StringComparison.Ordinal) && definition.OracleText.Split('$').Any(line => Amount(line) is not null);

    private static string TextFor(string name) => $"When {name} dies, you may put its +1/+1 counters on target artifact creature.";

    internal static TriggeredAbility? Read(XmageCard card, string line)
    {
        if (Amount(line) is null || TargetedTriggerBody.Read(Body, card.Name) is not { } targeted) return null;
        return new TriggeredAbility($"{card.Id}:event-modular", $"When {card.Name} dies", TriggerType.OnDestroyed, [], [targeted.Spec],
            [new OptionalTriggerEffect([new ModularCountersEffect()])], TextFor(card.Name), [new DiesAsItselfCondition()]);
    }

    internal static bool Supports(CardDefinition definition, TriggeredAbility ability) =>
        ability is { Trigger: TriggerType.OnDestroyed, Costs.Count: 0, Targets.Count: 1,
            Effects: [OptionalTriggerEffect { Inner: [ModularCountersEffect] }], Conditions: [DiesAsItselfCondition] }
        && ability.Id == definition.Id + ":event-modular" && ability.Text == TextFor(definition.Name) && Has(definition);

    internal static void RecordDeparture(MatchState state, CardInstance card)
    {
        card.Tags.RemoveWhere(tag => tag.StartsWith(CountPrefix, StringComparison.Ordinal));
        if (card.IsFaceDown || !Has(state.Cards.GetDefinition(card.Id))) return;
        var count = card.CounterTotal(MagicCounters.PlusOnePlusOne);
        if (count > 0) card.Tags.Add(CountPrefix + count.ToString(CultureInfo.InvariantCulture));
    }

    internal static int CountOf(CardInstance card) =>
        card.Tags.FirstOrDefault(tag => tag.StartsWith(CountPrefix, StringComparison.Ordinal)) is { } tag
            && int.TryParse(tag.AsSpan(CountPrefix.Length), NumberStyles.None, CultureInfo.InvariantCulture, out var count) ? count : 0;
}

/// <summary>Puts as many +1/+1 counters as the dead source had on the target artifact creature.</summary>
internal sealed class ModularCountersEffect : EffectComponent
{
    public override string Id => "modular-counters";
    public override string Describe() => "put its +1/+1 counters on target artifact creature";

    public override void Resolve(EffectContext context)
    {
        if (context.State.Cards.TryGet(context.Resolution.Source) is not { } source || context.TargetOrNull(0) is not { Zone.Kind: ZoneKind.Battlefield } target)
            return;
        var count = Modular.CountOf(source);
        if (count > 0) context.Runtime.AddCounter(target.Id, MagicCounters.PlusOnePlusOne, count);
    }
}
