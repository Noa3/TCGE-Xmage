// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using System.Globalization;
using System.Text.RegularExpressions;
using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>
/// Sacrifice as an event (CR 701.21a): every sacrifice path marks the permanent with the player who sacrificed it (its controller)
/// before the move, and the move hook (MagicRules.OnCardMoved) turns the mark into "whenever you sacrifice ..." triggers
/// (SacrificeTriggers). The mark is removed by that hook, so it never outlives the move.
/// </summary>
internal static class Sacrifices
{
    // The permanents being sacrificed right now and who sacrifices them: set just before the synchronous move and taken by the
    // move hook, so nothing of it outlives the move (zone changes reset a card's tags, CR 400.7).
    [ThreadStatic] private static Dictionary<CardInstanceId, PlayerId>? _moving;

    internal static void Mark(MatchState state, CardInstanceId id)
    {
        if (state.Cards.TryGet(id) is not { Zone.Kind: ZoneKind.Battlefield } card) return;
        (_moving ??= new())[id] = card.Controller;
    }

    /// <summary>Sacrifices one permanent to its owner's graveyard.</summary>
    internal static void One(IEffectRuntime runtime, CardInstanceId id)
    {
        Mark(runtime.State, id);
        try { runtime.MoveCard(id, ZoneId.Of(ZoneKind.Graveyard, runtime.State.Cards.Get(id).Owner)); }
        finally { Forget([id]); }
    }

    /// <summary>Sacrifices a group of permanents together.</summary>
    internal static void Together(IEffectRuntime runtime, IReadOnlyList<CardInstanceId> ids)
    {
        foreach (var id in ids) Mark(runtime.State, id);
        try { runtime.SacrificePermanentsTogether(ids); }
        finally { Forget(ids); }
    }

    /// <summary>The player who sacrificed this card, removing the mark; null when it was not sacrificed.</summary>
    internal static PlayerId? Take(CardInstance card) =>
        _moving is not null && _moving.Remove(card.Id, out var by) ? by : null;

    /// <summary>Drops marks of moves that never reached the hook (a replaced or refused move).</summary>
    internal static void Forget(IReadOnlyList<CardInstanceId> ids)
    {
        if (_moving is null) return;
        foreach (var id in ids) _moving.Remove(id);
    }
}

/// <summary>
/// "Whenever you sacrifice a Clue / a permanent / another creature ...", "Whenever a player / an opponent sacrifices ..." (CR 603.2):
/// a battlefield permanent's trigger per sacrificed permanent of the named kind, with an untargeted body.
/// </summary>
internal static partial class SacrificeTriggers
{
    [GeneratedRegex(@"\A(?<head>Whenever (?<who>you sacrifice|a player sacrifices|an opponent sacrifices) (?<another>a|an|another) (?<kind>[A-Za-z ]+?)), (?<body>.+)\z",
        RegexOptions.CultureInvariant)]
    private static partial Regex Line();

    internal static Func<CardDefinition, bool>? KindOf(string kind)
    {
        var text = kind.EndsWith(" token", StringComparison.Ordinal) ? kind[..^" token".Length] : kind;
        if (text == "permanent") return _ => true;
        return TopCardsPickEffect.KindMatcher(text);
    }

    internal static TriggeredAbility? Read(XmageCard card, string line, int index)
    {
        if (Line().Match(line.Trim()) is not { Success: true } match || KindOf(match.Groups["kind"].Value) is null) return null;
        ICondition[] conditions = [new SacrificedCondition(match.Groups["who"].Value, match.Groups["kind"].Value, match.Groups["another"].Value == "another")];
        // One target in the body ("target player mills two cards"): the generic single-target protocol places it.
        // A targeted body read as an untargeted program would lose its target, so the targeted reading leads.
        if (TargetedTriggerBody.Read(match.Groups["body"].Value, card.Name) is { } targeted)
            return TargetedTriggerBody.Expand(new TriggeredAbility($"{card.Id}:event{index}", match.Groups["head"].Value, TriggerType.OnLeftGraveyard,
                [], [], [targeted], line.Trim(), conditions, needsOnBattlefield: true, step: ""));
        if (ExactTriggerBody.Read(match.Groups["body"].Value, card.Name) is { Count: > 0 } effects)
            return new TriggeredAbility($"{card.Id}:event{index}", match.Groups["head"].Value, TriggerType.OnLeftGraveyard, [], [], effects, line.Trim(),
                conditions, needsOnBattlefield: true, step: "");
        return null;
    }

    internal static bool Is(TriggeredAbility ability) =>
        ConditionsOf(ability) is [SacrificedCondition]
        && ability is { Trigger: TriggerType.OnLeftGraveyard, NeedsOnBattlefield: true, Costs.Count: 0, Step.Length: 0 };

    // The conditions behind a leading Class band condition: collectors see the unstripped ability.
    private static IReadOnlyList<ICondition> ConditionsOf(TriggeredAbility ability) =>
        ability.Conditions.Count > 0 && ability.Conditions[0] is LevelBandCondition
            ? ability.Conditions.Skip(1).ToArray() : ability.Conditions;

    internal static bool Supports(CardDefinition definition, TriggeredAbility ability)
    {
        if (!Is(ability)) return false;
        if (ability.Targets.Count > 0)
        {
            // The targeted supports judge the band-stripped twin (a leading LevelBandCondition is not the reader's).
            var conds = ConditionsOf(ability);
            var judged = conds.Count == ability.Conditions.Count ? ability
                : new TriggeredAbility(ability.Id, ability.Name, ability.Trigger, ability.Costs, ability.Targets,
                    ability.Effects, ability.Text, conds, ability.NeedsOnBattlefield, ability.Step);
            return TargetedTriggerBody.Supports(definition, judged);
        }
        return TriggerOncePerTurn.IsPrinted(definition.OracleText, ability.Text)
            && Line().Match(ability.Text) is { Success: true } match
            && ExactTriggerBody.Matches(match.Groups["body"].Value, definition.Name, ability.Effects);
    }
}

/// <summary>The sacrificed permanent the event names matches the head (who sacrificed it, its kind, "another").</summary>
internal sealed class SacrificedCondition(string who, string kind, bool another) : IEventAwareCondition
{
    internal string Who { get; } = who;
    internal string Kind { get; } = kind;
    internal bool Another { get; } = another;
    private readonly Func<CardDefinition, bool> _kind = SacrificeTriggers.KindOf(kind) ?? (_ => false);

    /// <summary>The player who sacrificed the event's permanent, set by the collector for the duration of the collection.</summary>
    [ThreadStatic] internal static PlayerId? Sacrificer;

    public bool IsMet(EffectContext context) => false;
    public string Describe() => $"{Who} a {Kind}";

    public bool IsMetFor(EffectContext context, IReadOnlyList<CardInstanceId> subjects) => subjects is [var sacrificed]
        && Sacrificer is { } by && context.State.Cards.TryGet(sacrificed) is not null
        && (!Another || sacrificed != context.Resolution.Source)
        && _kind(context.State.Cards.GetDefinition(sacrificed))
        && Who switch
        {
            "you sacrifice" => by == context.Controller,
            "an opponent sacrifices" => by != context.Controller,
            _ => true,
        };
}

public sealed partial class MagicRules
{
    private void CollectSacrificeTriggers(MatchState state, CardInstanceId id, ZoneId from, IEffectRuntime runtime)
    {
        if (from.Kind != ZoneKind.Battlefield || state.Cards.TryGet(id) is not { } card || Sacrifices.Take(card) is not { } by) return;
        SacrificedCondition.Sacrificer = by;
        try
        {
            foreach (var pending in _triggers.Collect(state, runtime, TriggerType.OnLeftGraveyard,
                         $"{by} sacrificed {state.Cards.GetDefinition(id).Name}", [id], SacrificeTriggers.Supports))
            {
                _waitingTriggers.Add(pending with { EventController = new EventController(by, id) });
                runtime.Log($"{pending.Controller} has a waiting trigger: {pending.Ability.Name}");
            }
            // CR 603.10a: the sacrificed permanent's own "whenever you sacrifice a creature" looks back in time and sees itself.
            if (card.Zone.Kind != ZoneKind.Battlefield && !card.IsFaceDown)
            {
                var definition = state.Cards.GetDefinition(id);
                foreach (var ability in _pool.GetTriggeredAbilities(definition).Where(ability => SacrificeTriggers.Supports(definition, ability)))
                {
                    if (ability.Conditions is not [SacrificedCondition { Another: false } condition]
                        || !condition.IsMetFor(new EffectContext(state, by, new AbilityResolution(default, ability, id, by, []), runtime), [id])) continue;
                    _waitingTriggers.Add(new TriggerEngine.Pending
                    {
                        Id = string.Create(CultureInfo.InvariantCulture, $"{ability.Trigger}:{id}:{_triggers.NextSequence++}"),
                        Ability = ability, Source = id, Controller = by, Reason = "this permanent was sacrificed",
                        Targets = ability.Targets, EventController = new EventController(by, id),
                    });
                    runtime.Log($"{by} has a waiting trigger: {ability.Name}");
                }
            }
        }
        finally { SacrificedCondition.Sacrificer = null; }
    }
}
