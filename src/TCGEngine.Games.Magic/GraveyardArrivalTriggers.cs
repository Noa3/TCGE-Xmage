// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using System.Text.RegularExpressions;
using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>
/// "Whenever a card is put into an opponent's graveyard from anywhere, put a +1/+1 counter on ~." / "Whenever a land card is
/// put into your graveyard from anywhere, ..." (CR 603.2, 603.6a): a battlefield permanent's trigger on any card (not a token)
/// arriving in the named graveyard from another zone, one trigger per card. Collected by the move hook
/// (MagicRules.CollectGraveyardArrivalTriggers); untargeted bodies the trigger-body reader reads.
/// </summary>
internal static partial class GraveyardArrivalTriggers
{
    [GeneratedRegex(@"\A(?<head>Whenever (?<another>a|an|another) (?<kind>(?:[A-Za-z]+ )?card) is put into (?<whose>your|an opponent's|a) graveyard from anywhere(?<elsewhere> other than the battlefield)?), (?<body>.+)\z",
        RegexOptions.CultureInvariant)]
    private static partial Regex Line();

    private static readonly Dictionary<string, string> Colors = new(StringComparer.OrdinalIgnoreCase)
    {
        ["white"] = "White", ["blue"] = "Blue", ["black"] = "Black", ["red"] = "Red", ["green"] = "Green",
    };

    internal static Func<CardDefinition, bool>? KindOf(string kind)
    {
        if (kind == "card") return _ => true;
        var word = kind[..^" card".Length];
        if (Colors.TryGetValue(word, out var color))
            return definition => HybridMana.WithHybridColors(definition.ManaColors, definition.PrintedManaCost)
                .Contains(color, StringComparer.OrdinalIgnoreCase);
        return TopCardsPickEffect.KindMatcher(word);
    }

    internal static TriggeredAbility? Read(XmageCard card, string line, int index)
    {
        if (Line().Match(line.Trim()) is not { Success: true } match || KindOf(match.Groups["kind"].Value) is null) return null;
        ICondition[] conditions = [new CardPutIntoGraveyardCondition(match.Groups["whose"].Value, match.Groups["kind"].Value, match.Groups["another"].Value == "another", match.Groups["elsewhere"].Success)];
        if (ExactTriggerBody.Read(match.Groups["body"].Value, card.Name) is { Count: > 0 } effects)
            return new TriggeredAbility($"{card.Id}:event{index}", match.Groups["head"].Value, TriggerType.OnLeftGraveyard, [], [], effects, line.Trim(),
                conditions, needsOnBattlefield: true, step: "");
        return TargetedTriggerBody.Read(match.Groups["body"].Value, card.Name) is { } targeted
            ? TargetedTriggerBody.Expand(new TriggeredAbility($"{card.Id}:event{index}", match.Groups["head"].Value, TriggerType.OnLeftGraveyard,
                [], [], [targeted], line.Trim(), conditions, needsOnBattlefield: true, step: ""))
            : null;
    }

    internal static bool Is(TriggeredAbility ability) =>
        ability is { Trigger: TriggerType.OnLeftGraveyard, NeedsOnBattlefield: true, Conditions: [CardPutIntoGraveyardCondition] };

    internal static bool Supports(CardDefinition definition, TriggeredAbility ability) =>
        Is(ability) && (ability.Targets.Count > 0 ? TargetedTriggerBody.Supports(definition, ability)
            : ability is { Costs.Count: 0, Step.Length: 0 }
            && (TriggerOncePerTurn.IsPrinted(definition.OracleText, ability.Text)
                // The middle clause of Syr Konrad's three-event sentence is read as its own ability.
                || ability.Text.StartsWith("Whenever a creature card is put into a graveyard from anywhere other than the battlefield, ", StringComparison.Ordinal))
            && Line().Match(ability.Text) is { Success: true } match
            && ExactTriggerBody.Matches(match.Groups["body"].Value, definition.Name, ability.Effects));
}

/// <summary>The card the event names arrived in the named player's graveyard and is of the named kind.
/// <paramref name="fromElsewhere"/> ("from anywhere other than the battlefield") is enforced by
/// the collector, which alone knows the zone the card came from.</summary>
internal sealed class CardPutIntoGraveyardCondition(string whose, string kind, bool another, bool fromElsewhere = false) : IEventAwareCondition
{
    internal string Whose { get; } = whose;
    internal string Kind { get; } = kind;
    internal bool Another { get; } = another;
    internal bool FromElsewhere { get; } = fromElsewhere;
    private readonly Func<CardDefinition, bool> _kind = GraveyardArrivalTriggers.KindOf(kind) ?? (_ => false);

    public bool IsMet(EffectContext context) => false;
    public string Describe() => $"a {Kind} was put into {Whose} graveyard";

    public bool IsMetFor(EffectContext context, IReadOnlyList<CardInstanceId> subjects) => subjects is [var arrived]
        && context.State.Cards.TryGet(arrived) is { IsToken: false, Zone.Kind: ZoneKind.Graveyard } card
        && (!Another || arrived != context.Resolution.Source)
        && _kind(context.State.Cards.GetDefinition(arrived))
        && Whose switch
        {
            "your" => card.Owner == context.Controller,
            "an opponent's" => card.Owner != context.Controller,
            _ => true,
        };
}

public sealed partial class MagicRules
{
    /// <summary>"Whenever a card is put into an opponent's graveyard from anywhere" (GraveyardArrivalTriggers).</summary>
    private void CollectGraveyardArrivalTriggers(MatchState state, CardInstanceId id, ZoneId from, ZoneId to, IEffectRuntime runtime)
    {
        if (to.Kind != ZoneKind.Graveyard || from.Kind == ZoneKind.Graveyard || state.Cards.TryGet(id) is not { IsToken: false } card) return;
        foreach (var pending in _triggers.Collect(state, runtime, TriggerType.OnLeftGraveyard,
                     $"{state.Cards.GetDefinition(id).Name} was put into a graveyard", [id], GraveyardArrivalTriggers.Supports)
                     // "from anywhere other than the battlefield": battlefield arrivals are deaths, not this event.
                     .Where(pending => pending.Ability.Conditions.OfType<CardPutIntoGraveyardCondition>().FirstOrDefault() is not { FromElsewhere: true }
                         || from.Kind != ZoneKind.Battlefield))
        {
            _waitingTriggers.Add(pending with { EventController = new EventController(card.Owner, id) });
            runtime.Log($"{pending.Controller} has a waiting trigger: {pending.Ability.Name}");
        }
        // Recover (CR 702.79): only a creature leaving the battlefield for its owner's graveyard
        // counts, and its card's own recover trigger is collected from that graveyard.
        if (from.Kind == ZoneKind.Battlefield && state.Cards.GetDefinition(id).HasType(MagicCardTypes.Creature))
            foreach (var pending in _triggers.Collect(state, runtime, TriggerType.OnLeftGraveyard,
                         $"{state.Cards.GetDefinition(id).Name} was put into a graveyard from the battlefield", [id], RecoverTriggers.Supports))
            {
                _waitingTriggers.Add(pending with { EventController = new EventController(card.Owner, id) });
                runtime.Log($"{pending.Controller} has a waiting trigger: {pending.Ability.Name}");
            }
    }
}
