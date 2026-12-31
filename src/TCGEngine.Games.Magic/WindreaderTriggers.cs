// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using System.Text.RegularExpressions;
using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>
/// "Whenever a creature with flying attacks, you may draw a card." (Windreader Sphinx):
/// collected per attacker at declaration (the CreatureAttackTriggers loop) with that
/// attacker as the event object; the printed subject names no controller, so any player's
/// flying attacker counts.
/// </summary>
internal static partial class FlyingAttackerTriggers
{
    [GeneratedRegex(@"\AWhenever a creature with flying attacks, ", RegexOptions.CultureInvariant)]
    private static partial Regex Head();

    internal static TriggeredAbility? Read(XmageCard card, string text, string id)
    {
        if (Head().Match(text) is not { Success: true } head) return null;
        var body = text[head.Length..];
        if (ExactTriggerBody.Read(body, card.Name) is not { Count: > 0 } exact
            || exact.Any(effect => ExactTriggerBody.IsQuestion(effect) && effect is not OptionalTriggerEffect))
            return null;
        return new TriggeredAbility(id, head.Value.TrimEnd(' ', ','), TriggerType.OnAttacks, [], [], exact, text,
            [new FlyingAttackerCondition()], needsOnBattlefield: true, step: "");
    }

    internal static bool Supports(CardDefinition definition, TriggeredAbility ability) =>
        ability is { Trigger: TriggerType.OnAttacks, Costs.Count: 0, Targets.Count: 0, NeedsOnBattlefield: true, Step.Length: 0,
            Conditions: [FlyingAttackerCondition] }
        && Read(new XmageCard { Name = definition.Name, Types = definition.Types, OracleText = definition.OracleText }, ability.Text, ability.Id)
            is { } again
        && again.Text == ability.Text
        && again.Effects.Count == ability.Effects.Count
        && again.Effects.Zip(ability.Effects).All(pair => pair.First.GetType() == pair.Second.GetType() && pair.First.Id == pair.Second.Id)
        && TriggerOncePerTurn.IsPrinted(definition.OracleText, ability.Text);
}

/// <summary>The one attacking creature of this event has flying.</summary>
internal sealed class FlyingAttackerCondition : IEventAwareCondition, IEventPlayerCondition
{
    public bool IsMet(EffectContext context) => false;
    public string Describe() => "a creature with flying attacked";

    public bool IsMetFor(EffectContext context, IReadOnlyList<CardInstanceId> attackers) => attackers is [var attacker]
        && context.State.Cards.TryGet(attacker) is { } card
        && MagicRules.HasBlockingKeyword(context.State, card, MagicKeywords.Flying);
}
