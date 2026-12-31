// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using System.Text.RegularExpressions;
using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>
/// Recover (CR 702.79): "Whenever a creature is put into your graveyard from the battlefield, you
/// may pay {cost}. If you do, return this card from your graveyard to your hand. Otherwise, exile
/// this card." A graveyard trigger (CR 113.6k): the OptionalPaymentEffect's inner return carries
/// ReturnSourceFromGraveyardEffect, so TriggerEngine.Collect finds it in the owner's graveyard;
/// the exile runs as the program's remaining effect when the payment is declined (or cannot be
/// paid). Collected beside the other graveyard-arrival triggers when the arriving card leaves the
/// battlefield (MagicRules.CollectGraveyardArrivalTriggers).
/// </summary>
internal static partial class RecoverTriggers
{
    // Printed as the keyword with its reminder ("Recover {1}{G} (When a creature is put into your
    // graveyard from the battlefield, you may pay {1}{G}. ...)"), Garza's Assassin's life-cost
    // variant aside (not a mana cost, stays unread).
    [GeneratedRegex(@"\A(?:Whenever a creature is put into your graveyard from the battlefield, you may pay (?<cost>(?:\{\d+\}|\{[WUBRGC]\})+)\. If you do, return this card from your graveyard to your hand\. Otherwise, exile this card\.|Recover (?<cost2>(?:\{\d+\}|\{[WUBRGC]\})+) \(When a creature is put into your graveyard from the battlefield, you may pay (?:\{\d+\}|\{[WUBRGC]\})+\. If you do, return this card from your graveyard to your hand\. Otherwise, exile this card\.\))\z", RegexOptions.CultureInvariant)]
    private static partial Regex Line();

    internal static bool IsLine(string line) => Line().IsMatch(line.Trim());

    internal static TriggeredAbility? Read(XmageCard card, string line, int index)
    {
        if (Line().Match(line.Trim()) is not { Success: true } match) return null;
        var costText = match.Groups["cost"].Success ? match.Groups["cost"].Value : match.Groups["cost2"].Value;
        if (OptionalPaymentEffect.ParseCost(costText) is not { TotalRequired: > 0 } cost) return null;
        return new TriggeredAbility($"{card.Id}:event{index}", "Whenever a creature is put into your graveyard from the battlefield",
            TriggerType.OnLeftGraveyard, [], [],
            [new OptionalPaymentEffect(cost, costText, [new ReturnSourceFromGraveyardEffect(ReturnSourceFromGraveyardEffect.Hand)]),
             new ExileSelfFromGraveyardEffect()],
            line.Trim(), [new CardPutIntoGraveyardCondition("your", "creature card", another: false)],
            needsOnBattlefield: false, step: "");
    }

    internal static bool Supports(CardDefinition definition, TriggeredAbility ability) =>
        ability is { Trigger: TriggerType.OnLeftGraveyard, Costs.Count: 0, Targets.Count: 0, NeedsOnBattlefield: false,
            Step.Length: 0, Conditions: [CardPutIntoGraveyardCondition],
            Effects: [OptionalPaymentEffect, ExileSelfFromGraveyardEffect] }
        && TriggerOncePerTurn.IsPrinted(definition.OracleText, ability.Text)
        && Read(new XmageCard { Name = definition.Name, Types = definition.Types, OracleText = definition.OracleText }, ability.Text, 0) is { } again
        && again.Trigger == ability.Trigger
        && again.Conditions.Select(condition => condition.GetType()).SequenceEqual(ability.Conditions.Select(condition => condition.GetType()))
        && again.Effects.Count == ability.Effects.Count
        && again.Effects.Zip(ability.Effects).All(pair => pair.First.Id == pair.Second.Id);
}

/// <summary>"Otherwise, exile this card." (Recover): exile the source from its owner's graveyard.
/// A no-op when the card has already left the graveyard (the paid return moved it to hand).</summary>
internal sealed class ExileSelfFromGraveyardEffect : EffectComponent
{
    public override string Id => "exile-self-from-graveyard";
    public override string Describe() => "exile this card";

    public override void Resolve(EffectContext context)
    {
        if (context.State.Cards.TryGet(context.Resolution.Source) is not { Zone.Kind: ZoneKind.Graveyard } source) return;
        context.Runtime.MoveCard(source.Id, ZoneId.Of(ZoneKind.Exile, source.Owner));
        context.Log($"{MagicCardNames.Name(context, source)} is exiled.");
    }
}
