// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using System.Text.RegularExpressions;
using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>
/// "Whenever one or more land cards are put into your graveyard from anywhere, draw a card." (The Gitrog Monster; CR 603.2c):
/// one trigger per event however many matching cards arrive with it. Collected by the move hook like the singular
/// GraveyardArrivalTriggers; as for "one or more cards leave your graveyard" (GraveyardDepartureTriggers), while this
/// source's trigger already waits from the same action, further cards arriving with it add nothing.
/// </summary>
internal static partial class GraveyardArrivalBatchTriggers
{
    [GeneratedRegex(@"\A(?<head>Whenever one or more (?<kind>(?:[a-z]+ )?cards) are put into (?<whose>your|an opponent's|a) graveyard from anywhere), (?<body>.+)\z",
        RegexOptions.CultureInvariant)]
    private static partial Regex Line();

    private static string Singular(string kind) => kind[..^1];   // "land cards" -> "land card"

    internal static TriggeredAbility? Read(XmageCard card, string line, int index)
    {
        if (Line().Match(line.Trim()) is not { Success: true } match || GraveyardArrivalTriggers.KindOf(Singular(match.Groups["kind"].Value)) is null)
            return null;
        if (ExactTriggerBody.Read(match.Groups["body"].Value, card.Name) is not { Count: > 0 } effects || ExactTriggerBody.HasUnanswerableScry(effects))
            return null;
        return new TriggeredAbility($"{card.Id}:event{index}", match.Groups["head"].Value, TriggerType.OnLeftGraveyard, [], [], effects, line.Trim(),
            [new CardsPutIntoGraveyardBatchCondition(match.Groups["whose"].Value, Singular(match.Groups["kind"].Value))], needsOnBattlefield: true, step: "");
    }

    internal static bool Supports(CardDefinition definition, TriggeredAbility ability) =>
        ability is { Trigger: TriggerType.OnLeftGraveyard, NeedsOnBattlefield: true, Costs.Count: 0, Targets.Count: 0, Step.Length: 0,
            Conditions: [CardsPutIntoGraveyardBatchCondition] }
        && Line().Match(ability.Text) is { Success: true } match
        && ExactTriggerBody.Matches(match.Groups["body"].Value, definition.Name, ability.Effects)
        && !ExactTriggerBody.HasUnanswerableScry(ability.Effects);
}

/// <summary>A card of the named kind arrived in the named player's graveyard (the batch head; tokens are no cards).</summary>
internal sealed class CardsPutIntoGraveyardBatchCondition(string whose, string kind) : IEventAwareCondition
{
    internal string Whose { get; } = whose;
    internal string Kind { get; } = kind;
    private readonly Func<CardDefinition, bool> _kind = GraveyardArrivalTriggers.KindOf(kind) ?? (_ => false);

    public bool IsMet(EffectContext context) => false;
    public string Describe() => $"one or more {Kind}s were put into {Whose} graveyard";

    public bool IsMetFor(EffectContext context, IReadOnlyList<CardInstanceId> subjects) => subjects is [var arrived]
        && context.State.Cards.TryGet(arrived) is { IsToken: false, Zone.Kind: ZoneKind.Graveyard } card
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
    /// <summary>"Whenever one or more land cards are put into your graveyard from anywhere": one waiting trigger per source and action.</summary>
    private void CollectGraveyardArrivalBatchTriggers(MatchState state, CardInstanceId id, ZoneId from, ZoneId to, IEffectRuntime runtime)
    {
        if (to.Kind != ZoneKind.Graveyard || from.Kind == ZoneKind.Graveyard || state.Cards.TryGet(id) is not { IsToken: false } card) return;
        foreach (var pending in _triggers.Collect(state, runtime, TriggerType.OnLeftGraveyard,
                     $"{state.Cards.GetDefinition(id).Name} was put into a graveyard", [id], GraveyardArrivalBatchTriggers.Supports))
            if (!_waitingTriggers.Any(waiting => waiting.Source == pending.Source && waiting.Ability.Id == pending.Ability.Id))
            {
                _waitingTriggers.Add(pending with { EventController = new EventController(card.Owner, id) });
                runtime.Log($"{pending.Controller} has a waiting trigger: {pending.Ability.Name}");
            }
    }
}
