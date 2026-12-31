// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using System.Text.RegularExpressions;
using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>
/// "When the twelfth hour counter is put on ~, ..." (Midnight Clock): a counters-put trigger on the twelfth
/// hour counter crossing, collected by MagicRules.OnCountersAdded when an hour counter brings the total to
/// twelve from below. The shuffle-and-draw body is composed in ExactTriggerBody's ordinary clauses.
/// </summary>
internal static partial class MidnightClockTriggers
{
    internal const string CounterKind = "hour";
    internal const int Threshold = 12;

    [GeneratedRegex(@"\AWhen the twelfth hour counter is put on (?<who>.+?), ", RegexOptions.CultureInvariant)]
    private static partial Regex Head();

    internal static TriggeredAbility? Read(XmageCard card, string text, string id, Func<string, IReadOnlyList<IEffect>?> body)
    {
        if (Head().Match(text) is not { Success: true } head) return null;
        var who = head.Groups["who"].Value;
        if (who != card.Name && who is not "this artifact" && !(card.Name.Contains(',') && who == card.Name[..card.Name.IndexOf(',')])) return null;
        if (body(text[head.Length..]) is not { } effects) return null;
        return new TriggeredAbility(id, head.Value.TrimEnd(' ', ','), TriggerType.OnCountersPut, [], [], effects, text,
            [new TwelfthHourCondition()], needsOnBattlefield: true, step: "");
    }

    internal static bool Supports(CardDefinition definition, TriggeredAbility ability) =>
        ability is { Trigger: TriggerType.OnCountersPut, Costs.Count: 0, Targets.Count: 0, NeedsOnBattlefield: true, Step.Length: 0,
            Conditions: [TwelfthHourCondition] }
        && Head().Match(ability.Text) is { Success: true } head
        && (head.Groups["who"].Value == definition.Name || head.Groups["who"].Value is "this artifact")
        && ExactTriggerBody.Matches(ability.Text[head.Length..], definition.Name, ability.Effects)
        && !ExactTriggerBody.HasUnanswerableScry(ability.Effects);
}

/// <summary>The twelfth hour counter was just put on this permanent.</summary>
internal sealed record TwelfthHourCondition : IEventAwareCondition
{
    public bool IsMet(EffectContext context) => false;
    public string Describe() => "the twelfth hour counter was put on this permanent";
    public bool IsMetFor(EffectContext context, IReadOnlyList<CardInstanceId> subjects) =>
        subjects is [var card] && card == context.Resolution.Source
        && context.State.Cards.TryGet(card) is { Zone.Kind: ZoneKind.Battlefield };
}

/// <summary>"Shuffle your hand and graveyard into your library" (Midnight Clock): every card moves to the
/// library (its owner's), then the library is shuffled; the following draw reads the shuffled library.</summary>
internal sealed class ShuffleHandAndGraveyardEffect : EffectComponent
{
    public override string Id => "shuffle-hand-and-graveyard-into-library";
    public override string Describe() => "shuffle your hand and graveyard into your library";

    public override void Resolve(EffectContext context)
    {
        var player = context.Controller;
        var cards = context.State.Zone(ZoneId.Of(ZoneKind.Hand, player)).Order
            .Concat(context.State.Zone(ZoneId.Of(ZoneKind.Graveyard, player)).Order).ToArray();
        foreach (var card in cards)
            context.Runtime.MoveCard(card, ZoneId.Of(ZoneKind.Library, context.State.Cards.Get(card).Owner));
        context.Runtime.Shuffle(ZoneId.Of(ZoneKind.Library, player));
        context.Log($"{player} shuffles their hand and graveyard into their library.");
    }
}
