// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using System.Globalization;
using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>
/// "You may move any number of +1/+1 counters from ~ onto other creatures" (Forgotten Ancient): one counter
/// at a time, asked again after each move until the controller declines or the source runs dry. The count
/// itself is the state, so re-entering this same effect for the next counter needs no bookkeeping tags.
/// </summary>
internal sealed class MoveCountersFromSourceEffect : ResolutionChoiceEffect
{
    private CardInstanceId? _source;
    public override string Id => "move-counters-from-source";
    public override string Describe() => "move any number of +1/+1 counters from this permanent onto other creatures";
    internal override string Prompt(MatchState state, PlayerId controller) => "Move a +1/+1 counter onto another creature?";

    internal override DecisionOption[] Options(MatchState state, PlayerId controller, CardInstanceId source)
    {
        _source = source;
        if (state.Cards.TryGet(source) is not { Zone.Kind: ZoneKind.Battlefield } mine
            || mine.CounterTotal(MagicCounters.PlusOnePlusOne) <= 0) return [];
        return
        [
            .. state.Battlefields
                .Where(card => card.Controller == controller && card.Id != source && !card.IsFaceDown
                    && MagicRules.HasCurrentType(state, card.Id, MagicCardTypes.Creature))
                .OrderBy(card => card.Id.Value)
                .Select(card => new DecisionOption($"card:{card.Id.Value}", state.Cards.GetDefinition(card.Id).Name, card.Id)),
            new DecisionOption(DecisionOptions.Decline, "Stop moving counters"),
        ];
    }

    internal override void Apply(MatchState state, IEffectRuntime runtime, PlayerId controller, IReadOnlyList<string> selected)
    {
        if (selected is not [var chosen] || chosen == DecisionOptions.Decline || _source is not { } source) return;
        var target = CardOf(chosen);
        if (state.Cards.TryGet(source) is not { Zone.Kind: ZoneKind.Battlefield } mine
            || mine.CounterTotal(MagicCounters.PlusOnePlusOne) <= 0
            || state.Cards.TryGet(target) is not { Zone.Kind: ZoneKind.Battlefield } destination) return;
        runtime.AddCounter(source, MagicCounters.PlusOnePlusOne, -1);
        runtime.AddCounter(target, MagicCounters.PlusOnePlusOne, 1);
        runtime.Log($"Move a +1/+1 counter from {state.Cards.GetDefinition(source).Name} to {state.Cards.GetDefinition(destination.Id).Name}.");
    }

    internal override IReadOnlyList<IEffect> FollowUp(IReadOnlyList<string> selected) =>
        selected is [var chosen] && chosen != DecisionOptions.Decline ? [this] : [];
}

/// <summary>
/// "Move any number of +1/+1 counters from ~ onto another target creature" (Scrounging Bandar) and the
/// spell form from a target creature (Bioshift): the count is chosen on resolution, the move follows it.
/// </summary>
internal sealed class MoveCountersToTargetEffect(bool fromFirstTarget) : ResolutionChoiceEffect
{
    internal bool FromFirstTarget { get; } = fromFirstTarget;
    public override string Id => FromFirstTarget ? "move-counters-to-target:from-target" : "move-counters-to-target:from-source";
    public override string Describe() => "move any number of +1/+1 counters onto another creature";
    internal override DecisionKind Kind => DecisionKind.ChooseOne;
    internal override string Prompt(MatchState state, PlayerId controller) => "How many +1/+1 counters do you move?";

    private static CardInstanceId? CountSource(MatchState state, AbilityResolution resolution, bool fromFirstTarget) =>
        fromFirstTarget
            ? resolution.Targets.Count > 0 ? resolution.Targets[0] : null
            : resolution.Source;

    internal override DecisionOption[] Options(MatchState state, PlayerId controller, CardInstanceId source) =>
        CountOptions(state, source);

    internal override DecisionOption[] Options(MatchState state, AbilityResolution resolution, PlayerId chooser)
    {
        var source = FromFirstTarget ? CountSource(state, resolution, FromFirstTarget) : resolution.Source;
        return source is { } id ? CountOptions(state, id) : [];
    }

    private static DecisionOption[] CountOptions(MatchState state, CardInstanceId source)
    {
        if (state.Cards.TryGet(source) is not { } card) return [];
        var available = card.CounterTotal(MagicCounters.PlusOnePlusOne);
        return [.. Enumerable.Range(0, available + 1)
            .Select(count => new DecisionOption($"count:{count}", count == 0 ? "Move none" : $"Move {count}", source))];
    }

    internal override void Apply(MatchState state, IEffectRuntime runtime, PlayerId controller, IReadOnlyList<string> selected)
    {
        // The move itself runs as the follow-up, which sees the full resolution (targets included).
    }

    internal override IReadOnlyList<IEffect> FollowUp(IReadOnlyList<string> selected) =>
        selected is [var choice] && choice.StartsWith("count:", StringComparison.Ordinal)
        && int.TryParse(choice["count:".Length..], NumberStyles.None, CultureInfo.InvariantCulture, out var count)
            ? [new MoveCountersNowEffect(count, FromFirstTarget)] : [];
}

/// <summary>Performs the chosen counter move once the count question is answered.</summary>
internal sealed class MoveCountersNowEffect(int count, bool fromFirstTarget) : EffectComponent
{
    internal int Count { get; } = count;
    internal bool FromFirstTarget { get; } = fromFirstTarget;
    public override string Id => $"move-counters-now:{Count}:{(FromFirstTarget ? "target" : "source")}";
    public override string Describe() => $"move {Count} +1/+1 counters";

    public override void Resolve(EffectContext context)
    {
        var (source, destination) = FromFirstTarget
            ? (context.Resolution.Targets.Count > 1 ? (context.Resolution.Targets[0], context.Resolution.Targets[1]) : (default, default))
            : (context.Resolution.Source, context.Resolution.Targets.Count > 0 ? context.Resolution.Targets[0] : default);
        if (!source.IsValid || !destination.IsValid) return;
        if (context.State.Cards.TryGet(source) is not { Zone.Kind: ZoneKind.Battlefield } from
            || context.State.Cards.TryGet(destination) is not { Zone.Kind: ZoneKind.Battlefield } to) return;
        var moved = Math.Min(Count, from.CounterTotal(MagicCounters.PlusOnePlusOne));
        if (moved <= 0) return;
        context.Runtime.AddCounter(source, MagicCounters.PlusOnePlusOne, -moved);
        context.Runtime.AddCounter(destination, MagicCounters.PlusOnePlusOne, moved);
        context.Log($"Move {moved} +1/+1 counter(s) from {context.State.Cards.GetDefinition(from.Id).Name} to {context.State.Cards.GetDefinition(to.Id).Name}.");
    }
}
