// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using System.Text.RegularExpressions;
using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>
/// "Whenever a player / an opponent / you tap(s) a land / a Mountain for mana, <body>" (Manabarbs, Sanctimony) and "Whenever a
/// player / an opponent plays a land, <body>" (Horn of Greed, Dirtcowl Wurm): battlefield triggers on those land events with the
/// event's player as "that player". Bodies that add mana are not read (those are triggered mana abilities, CR 605.1b).
/// </summary>
internal static partial class LandEventTriggers
{
    [GeneratedRegex(@"\A(?<head>Whenever (?<who>a player|an opponent|you) (?:taps|tap) (?:a|an) (?<kind>land|Plains|Island|Swamp|Mountain|Forest) for mana), (?<body>.+)\z",
        RegexOptions.CultureInvariant)]
    private static partial Regex TapLine();

    [GeneratedRegex(@"\A(?<head>Whenever (?<who>a player|an opponent|you) (?:plays|play) a land), (?<body>.+)\z", RegexOptions.CultureInvariant)]
    private static partial Regex PlayLine();

    internal static TriggeredAbility? Read(XmageCard card, string line, int index)
    {
        var text = line.Trim();
        var (match, trigger, kind) = TapLine().Match(text) is { Success: true } tap ? (tap, TriggerType.OnTappedForMana, tap.Groups["kind"].Value)
            : PlayLine().Match(text) is { Success: true } play ? (play, TriggerType.OnAnyLandPlayed, "land") : (null, default, "");
        if (match is null || match.Groups["body"].Value.Contains(" adds ", StringComparison.Ordinal)
            || match.Groups["body"].Value.StartsWith("add ", StringComparison.Ordinal)) return null;
        ICondition[] conditions = [new LandEventCondition(match.Groups["who"].Value, kind)];
        if (ExactTriggerBody.Read(match.Groups["body"].Value, card.Name) is { Count: > 0 } effects)
            return new TriggeredAbility($"{card.Id}:event{index}", match.Groups["head"].Value, trigger, [], [], effects, text, conditions,
                needsOnBattlefield: true, step: "");
        return null;
    }

    internal static bool Supports(CardDefinition definition, TriggeredAbility ability) =>
        ability is { Trigger: TriggerType.OnTappedForMana or TriggerType.OnAnyLandPlayed, NeedsOnBattlefield: true, Costs.Count: 0, Targets.Count: 0,
            Step.Length: 0, Conditions: [LandEventCondition] }
        && TriggerOncePerTurn.IsPrinted(definition.OracleText, ability.Text)
        && (TapLine().Match(ability.Text) is { Success: true } tap ? tap : PlayLine().Match(ability.Text)) is { Success: true } match
        && ExactTriggerBody.Matches(match.Groups["body"].Value, definition.Name, ability.Effects);
}

/// <summary>The land the event names was tapped / played by the named player and is of the named kind.</summary>
internal sealed class LandEventCondition(string who, string kind) : IEventAwareCondition, IEventPlayerCondition
{
    internal string Who { get; } = who;
    internal string Kind { get; } = kind;

    public bool IsMet(EffectContext context) => false;
    public string Describe() => $"{Who} used a {Kind}";

    public bool IsMetFor(EffectContext context, IReadOnlyList<CardInstanceId> subjects) => subjects is [var landId]
        && context.State.Cards.TryGet(landId) is { } land
        && (Kind == "land" ? context.State.Cards.GetDefinition(landId).HasType(MagicCardTypes.Land)
            : MagicRules.HasCurrentLandSubtype(context.State, land, Kind))
        && Who switch
        {
            "you" => land.Controller == context.Controller,
            "an opponent" => land.Controller != context.Controller,
            _ => true,
        };
}

public sealed partial class MagicRules
{
    private void CollectLandEventTriggers(MatchState state, TriggerType trigger, CardInstance land, PlayerId player, IEffectRuntime runtime)
    {
        foreach (var pending in _triggers.Collect(state, runtime, trigger,
                     $"{player} {(trigger == TriggerType.OnTappedForMana ? "tapped" : "played")} {state.Cards.GetDefinition(land.Id).Name}",
                     [land.Id],
                     (definition, ability) => LandEventTriggers.Supports(definition, ability)
                         || HeartbeatManaTriggers.Supports(definition, ability)
                         || EnchantedLandManaTriggers.Supports(definition, ability)))
        {
            _waitingTriggers.Add(pending with { EventController = new EventController(player, land.Id) });
            runtime.Log($"{pending.Controller} has a waiting trigger: {pending.Ability.Name}");
        }
    }
}
