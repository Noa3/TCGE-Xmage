// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using System.Globalization;
using System.Text.RegularExpressions;
using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>
/// "Whenever you attack, ..." and "Whenever you attack with N or more creatures, ..." (CR 508.1, 603.2): the attack event
/// (<see cref="TriggerType.OnAttacks"/>) once per declaration, when this trigger's controller declared at least N attackers.
/// </summary>
internal static partial class AttackCountTriggers
{
    [GeneratedRegex(@"\AWhenever you attack(?: with (?<n>two|three|four|five|\d+) or more creatures)?, ", RegexOptions.CultureInvariant)]
    private static partial Regex Head();

    private static int? Count(string word) => word switch
    {
        "" => 1, "two" => 2, "three" => 3, "four" => 4, "five" => 5,
        _ => int.TryParse(word, NumberStyles.None, CultureInfo.InvariantCulture, out var n) && n > 0 ? n : null,
    };

    private const string OpponentsAttackedHead = "Whenever one or more of your opponents are attacked, ";

    // "Whenever an opponent attacks one or more planeswalkers you control, ..." (Mila).
    private const string OpponentAttacksPlaneswalkersHead = "Whenever an opponent attacks one or more planeswalkers you control, ";

    // "Whenever one or more creatures attack, ...": any player's declaration (Duelist's Heritage).
    private const string AnyAttackHead = "Whenever one or more creatures attack, ";

    /// <summary>Whether a line is the opponents-attacked head ("Whenever one or more of your opponents are attacked, ...").</summary>
    internal static bool IsOpponentsAttackedLine(string line) => line.Trim().StartsWith(OpponentsAttackedHead, StringComparison.Ordinal);

    internal static TriggeredAbility? Read(XmageCard card, string line, int index)
    {
        var text = line.Trim();
        if (text.StartsWith(AnyAttackHead, StringComparison.Ordinal))
        {
            var anyBody = text[AnyAttackHead.Length..];
            var anyId = $"{card.Id}:event{index}";
            var anyName = AnyAttackHead.TrimEnd(' ', ',');
            if (ExactTriggerBody.Read(anyBody, card.Name) is { Count: > 0 } anyEffects && !ExactTriggerBody.HasUnanswerableScry(anyEffects))
                return new TriggeredAbility(anyId, anyName, TriggerType.OnAttacks, [], [], anyEffects, text,
                    [new AnyAttackCondition()], needsOnBattlefield: true, step: "");
            if (TargetedTriggerBody.Read(anyBody, card.Name, another: true) is { } anyTargeted)
                return TargetedTriggerBody.Expand(new TriggeredAbility(anyId, anyName, TriggerType.OnAttacks, [], [], [anyTargeted], text,
                    [new AnyAttackCondition()], needsOnBattlefield: true, step: ""));
            return null;
        }
        // "Whenever one or more of your opponents are attacked, ...": the declaration attacks an opponent of this permanent's controller.
        if (text.StartsWith(OpponentsAttackedHead, StringComparison.Ordinal))
        {
            var attackedBody = text[OpponentsAttackedHead.Length..];
            var attackedId = $"{card.Id}:event{index}";
            var attackedName = OpponentsAttackedHead.TrimEnd(' ', ',');
            if (ExactTriggerBody.Read(attackedBody, card.Name) is { Count: > 0 } attackedEffects && !ExactTriggerBody.HasUnanswerableScry(attackedEffects))
                return new TriggeredAbility(attackedId, attackedName, TriggerType.OnAttacks, [], [], attackedEffects, text,
                    [new OpponentsAttackedCondition()], needsOnBattlefield: true, step: "");
            if (TargetedTriggerBody.Read(attackedBody, card.Name, another: true) is { } attackedTargeted)
                return TargetedTriggerBody.Expand(new TriggeredAbility(attackedId, attackedName, TriggerType.OnAttacks, [], [], [attackedTargeted], text,
                    [new OpponentsAttackedCondition()], needsOnBattlefield: true, step: ""));
            return null;
        }
        // "Whenever an opponent attacks one or more planeswalkers you control, ...": the
        // declaration aimed at a planeswalker of this permanent's controller.
        if (text.StartsWith(OpponentAttacksPlaneswalkersHead, StringComparison.Ordinal))
        {
            var walkerBody = text[OpponentAttacksPlaneswalkersHead.Length..];
            var walkerId = $"{card.Id}:event{index}";
            var walkerName = OpponentAttacksPlaneswalkersHead.TrimEnd(' ', ',');
            if (ExactTriggerBody.Read(walkerBody, card.Name) is { Count: > 0 } walkerEffects && !ExactTriggerBody.HasUnanswerableScry(walkerEffects))
                return new TriggeredAbility(walkerId, walkerName, TriggerType.OnAttacks, [], [], walkerEffects, text,
                    [new OpponentAttacksYourPlaneswalkerCondition()], needsOnBattlefield: true, step: "");
            if (TargetedTriggerBody.Read(walkerBody, card.Name, another: true) is { } walkerTargeted)
                return TargetedTriggerBody.Expand(new TriggeredAbility(walkerId, walkerName, TriggerType.OnAttacks, [], [], [walkerTargeted], text,
                    [new OpponentAttacksYourPlaneswalkerCondition()], needsOnBattlefield: true, step: ""));
            return null;
        }
        if (Head().Match(text) is not { Success: true } head || Count(head.Groups["n"].Value) is not { } minimum) return null;
        var body = text[head.Length..];
        var id = $"{card.Id}:event{index}";
        var name = head.Value.TrimEnd(' ', ',');
        if (ExactTriggerBody.Read(body, card.Name) is { Count: > 0 } effects && !ExactTriggerBody.HasUnanswerableScry(effects))
            return new TriggeredAbility(id, name, TriggerType.OnAttacks, [], [], effects, text, [new AttackWithAtLeastCondition(minimum)],
                needsOnBattlefield: true, step: "");
        if (TargetedTriggerBody.Read(body, card.Name, another: true) is { } targeted)
            return TargetedTriggerBody.Expand(new TriggeredAbility(id, name, TriggerType.OnAttacks, [], [], [targeted], text,
                [new AttackWithAtLeastCondition(minimum)], needsOnBattlefield: true, step: ""));
        return null;
    }

    internal static bool Supports(CardDefinition definition, TriggeredAbility ability) =>
        ability is { Trigger: TriggerType.OnAttacks, Costs.Count: 0, NeedsOnBattlefield: true, Step.Length: 0,
            Conditions: [AnyAttackCondition] }
        && ability.Text.StartsWith(AnyAttackHead, StringComparison.Ordinal)
        && (ability.Targets.Count == 0
            ? ExactTriggerBody.Matches(ability.Text[AnyAttackHead.Length..], definition.Name, ability.Effects)
                && !ExactTriggerBody.HasUnanswerableScry(ability.Effects)
            : TargetedTriggerBody.Supports(definition, ability))
        && TriggerOncePerTurn.IsPrinted(definition.OracleText, ability.Text)
        || ability is { Trigger: TriggerType.OnAttacks, Costs.Count: 0, NeedsOnBattlefield: true, Step.Length: 0,
            Conditions: [OpponentsAttackedCondition] }
        && ability.Text.StartsWith(OpponentsAttackedHead, StringComparison.Ordinal)
        && (ability.Targets.Count == 0
            ? ExactTriggerBody.Matches(ability.Text[OpponentsAttackedHead.Length..], definition.Name, ability.Effects)
                && !ExactTriggerBody.HasUnanswerableScry(ability.Effects)
            : TargetedTriggerBody.Supports(definition, ability))
        && TriggerOncePerTurn.IsPrinted(definition.OracleText, ability.Text)
        || ability is { Trigger: TriggerType.OnAttacks, Costs.Count: 0, NeedsOnBattlefield: true, Step.Length: 0,
            Conditions: [OpponentAttacksYourPlaneswalkerCondition] }
        && ability.Text.StartsWith(OpponentAttacksPlaneswalkersHead, StringComparison.Ordinal)
        && (ability.Targets.Count == 0
            ? ExactTriggerBody.Matches(ability.Text[OpponentAttacksPlaneswalkersHead.Length..], definition.Name, ability.Effects)
                && !ExactTriggerBody.HasUnanswerableScry(ability.Effects)
            : TargetedTriggerBody.Supports(definition, ability))
        && TriggerOncePerTurn.IsPrinted(definition.OracleText, ability.Text)
        || ability is { Trigger: TriggerType.OnAttacks, Targets.Count: 0, Costs.Count: 0, NeedsOnBattlefield: true, Step.Length: 0,
            Conditions: [AttackWithAtLeastCondition condition] }
        && Head().Match(ability.Text) is { Success: true } head && Count(head.Groups["n"].Value) == condition.Minimum
        && ExactTriggerBody.Matches(ability.Text[head.Length..], definition.Name, ability.Effects)
        && !ExactTriggerBody.HasUnanswerableScry(ability.Effects)
        && TriggerOncePerTurn.IsPrinted(definition.OracleText, ability.Text);
}

/// <summary>One or more creatures were declared as attackers (any player's declaration).</summary>
internal sealed class AnyAttackCondition : IEventAwareCondition
{
    public bool IsMet(EffectContext context) => false;
    public string Describe() => "one or more creatures attacked";
    public bool IsMetFor(EffectContext context, IReadOnlyList<CardInstanceId> attackers) => attackers.Count > 0;
}

/// <summary>One or more of this trigger's controller's opponents were attacked (the combat's defending player).</summary>
internal sealed class OpponentsAttackedCondition : IEventAwareCondition
{
    public bool IsMet(EffectContext context) => false;
    public string Describe() => "one or more of your opponents were attacked";
    public bool IsMetFor(EffectContext context, IReadOnlyList<CardInstanceId> attackers) =>
        attackers.Count > 0 && context.State.PhaseContext is MagicCombatContext combat
        && context.State.OpponentsOf(context.Controller).Any(opponent => opponent.Id == combat.DefendingPlayer);
}

/// <summary>An opponent declared attackers aimed at one or more planeswalkers this trigger's controller controls.</summary>
internal sealed class OpponentAttacksYourPlaneswalkerCondition : IEventAwareCondition
{
    public bool IsMet(EffectContext context) => false;
    public string Describe() => "an opponent attacked one or more planeswalkers you control";
    public bool IsMetFor(EffectContext context, IReadOnlyList<CardInstanceId> attackers) =>
        attackers.Count > 0 && context.State.PhaseContext is MagicCombatContext combat
        && combat.AttackedPermanents is { } aimed
        && context.State.OpponentsOf(context.Controller).Any(opponent => opponent.Id == combat.AttackingPlayer)
        && aimed.Any(pair => attackers.Any(attacker => attacker.Value == pair.Key)
            && context.State.Cards.TryGet(new CardInstanceId(pair.Value)) is { } aimedAt
            && aimedAt.Controller == context.Controller
            && MagicRules.HasCurrentType(context.State, aimedAt.Id, MagicCardTypes.Planeswalker));
}

/// <summary>This trigger's controller declared at least <see cref="Minimum"/> attackers.</summary>
internal sealed class AttackWithAtLeastCondition(int minimum) : IEventAwareCondition
{
    internal int Minimum { get; } = minimum;
    public bool IsMet(EffectContext context) => false;
    public string Describe() => Minimum == 1 ? "you attacked" : $"you attacked with {Minimum} or more creatures";
    public bool IsMetFor(EffectContext context, IReadOnlyList<CardInstanceId> attackers) =>
        attackers.Count >= Minimum && attackers.All(id => context.State.Cards.TryGet(id) is { } card && card.Controller == context.Controller);
}

/// <summary>
/// Battalion: "Whenever ~ and at least two other creatures attack, ..." (an own-attack trigger, CR 508.1m) once per declaration
/// in which this creature and at least two other creatures were declared as attackers.
/// </summary>
internal static class BattalionTriggers
{
    private static IEnumerable<string> Heads(string name) =>
        new[] { name, "this creature" }.Select(subject => $"Whenever {subject} and at least two other creatures attack, ");

    internal static TriggeredAbility? Read(XmageCard card, string text, string id)
    {
        foreach (var head in Heads(card.Name))
        {
            if (!text.StartsWith(head, StringComparison.Ordinal)) continue;
            var body = text[head.Length..];
            var name = head.TrimEnd(' ', ',');
            if (ExactTriggerBody.Read(body, card.Name) is { Count: > 0 } effects && !ExactTriggerBody.HasUnanswerableScry(effects))
                return new TriggeredAbility(id, name, TriggerType.OnAttacks, [], [], effects, text, [new BattalionCondition()],
                    needsOnBattlefield: true, step: "");
            if (TargetedTriggerBody.Read(body, card.Name, another: false) is { } targeted)
                return TargetedTriggerBody.Expand(new TriggeredAbility(id, name, TriggerType.OnAttacks, [], [], [targeted], text,
                    [new BattalionCondition()], needsOnBattlefield: true, step: ""));
        }
        return null;
    }

    internal static bool Supports(CardDefinition definition, TriggeredAbility ability) =>
        ability is { Trigger: TriggerType.OnAttacks, Costs.Count: 0, NeedsOnBattlefield: true, Step.Length: 0, Conditions: [BattalionCondition] }
        && Heads(definition.Name).FirstOrDefault(head => ability.Text.StartsWith(head, StringComparison.Ordinal)) is { } head
        && (ability.Targets.Count == 0 && ExactTriggerBody.Matches(ability.Text[head.Length..], definition.Name, ability.Effects)
                && !ExactTriggerBody.HasUnanswerableScry(ability.Effects)
            || ability.Targets.Count > 0 && TargetedTriggerBody.Supports(definition, ability))
        && definition.OracleText.Split('$').Any(field => AbilityWords.Strip(field.Trim()) == ability.Text);
}

/// <summary>This creature was declared as an attacker together with at least two other creatures.</summary>
internal sealed class BattalionCondition : IEventAwareCondition
{
    public bool IsMet(EffectContext context) => false;
    public string Describe() => "this creature and at least two other creatures attacked";
    public bool IsMetFor(EffectContext context, IReadOnlyList<CardInstanceId> attackers) =>
        attackers.Contains(context.Resolution.Source) && attackers.Distinct().Count() >= 3;
}

/// <summary>
/// "Whenever a creature you control with a +1/+1 counter on it attacks, ..." (Elite Scaleguard):
/// one trigger per declaration in which at least one of the controller's attackers carries a
/// +1/+1 counter (CR 508.1, 603.2), collected with every declared attacker like Battalion's.
/// </summary>
internal static partial class CounterAttackTriggers
{
    [GeneratedRegex(@"\AWhenever a creature you control with a \+1/\+1 counter on it attacks, ", RegexOptions.CultureInvariant)]
    private static partial Regex Head();

    internal static TriggeredAbility? Read(XmageCard card, string text, string id)
    {
        if (Head().Match(text) is not { Success: true } head) return null;
        var body = text[head.Length..];
        var name = head.Value.TrimEnd(' ', ',');
        if (ExactTriggerBody.Read(body, card.Name) is { Count: > 0 } effects && !ExactTriggerBody.HasUnanswerableScry(effects))
            return new TriggeredAbility(id, name, TriggerType.OnAttacks, [], [], effects, text, [new CounteredAttackerCondition()],
                needsOnBattlefield: true, step: "");
        if (TargetedTriggerBody.Read(body, card.Name, another: true) is { } targeted)
            return TargetedTriggerBody.Expand(new TriggeredAbility(id, name, TriggerType.OnAttacks, [], [], [targeted], text,
                [new CounteredAttackerCondition()], needsOnBattlefield: true, step: ""));
        return null;
    }

    internal static bool Supports(CardDefinition definition, TriggeredAbility ability) =>
        ability is { Trigger: TriggerType.OnAttacks, Costs.Count: 0, NeedsOnBattlefield: true, Step.Length: 0, Conditions: [CounteredAttackerCondition] }
        && Head().Match(ability.Text) is { Success: true } head
        && (ability.Targets.Count == 0 && ExactTriggerBody.Matches(ability.Text[head.Length..], definition.Name, ability.Effects)
                && !ExactTriggerBody.HasUnanswerableScry(ability.Effects)
            || ability.Targets.Count > 0 && TargetedTriggerBody.Supports(definition, ability))
        && definition.OracleText.Split('$').Any(field => AbilityWords.Strip(field.Trim()) == ability.Text);
}

/// <summary>The attacking creature (collected once per attacker, MagicRules' declaration) is controlled by this trigger's controller
/// and carries a +1/+1 counter.</summary>
internal sealed class CounteredAttackerCondition : IEventAwareCondition
{
    public bool IsMet(EffectContext context) => false;
    public string Describe() => "a creature you control with a +1/+1 counter on it attacks";
    public bool IsMetFor(EffectContext context, IReadOnlyList<CardInstanceId> attackers) =>
        attackers.Any(id => context.State.Cards.TryGet(id) is { } card && card.Controller == context.Controller
            && card.CounterTotal(MagicCounters.PlusOnePlusOne) > 0);
}
