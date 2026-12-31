// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using System.Text.RegularExpressions;
using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>
/// "Whenever equipped creature attacks, ..." and "Whenever enchanted creature attacks, ...": the ordinary attack event
/// (<see cref="TriggerType.OnAttacks"/>) with the creature this Equipment or Aura is attached to as its subject (CR 508.1m,
/// 603.2). Untargeted bodies come from <see cref="ExactTriggerBody"/>, single-target bodies from <see cref="TargetedTriggerBody"/>.
/// </summary>
internal static partial class AttachedAttackTriggers
{
    private static readonly string[] Heads = ["Whenever equipped creature attacks, ", "Whenever enchanted creature attacks, "];

    // "put a +1/+1 counter on it" / "put four +1/+1 counters on it": "it" is the attached creature the trigger is about,
    // not the Equipment or Aura (the trigger's source). The source-self reader would put the counters on the attachment.
    [GeneratedRegex(@"\Aput (?<n>a|an|one|two|three|four|five|six|seven|eight|nine|ten|\d{1,2}) \+1/\+1 counters? on it\.\z", RegexOptions.CultureInvariant)]
    private static partial Regex HostCounterBody();

    [GeneratedRegex(@"\Adouble the number of (?<kind>[+-]\d+/[+-]\d+|[a-z]+) counters? on it\.\z", RegexOptions.CultureInvariant)]
    private static partial Regex HostDoubleCountersBody();

    internal static int HostCounterCount(Match counter) => counter.Groups["n"].Value switch
    {
        "a" or "an" or "one" => 1,
        "two" => 2,
        "three" => 3,
        "four" => 4,
        "five" => 5,
        "six" => 6,
        "seven" => 7,
        "eight" => 8,
        "nine" => 9,
        "ten" => 10,
        var digits => int.Parse(digits, System.Globalization.CultureInfo.InvariantCulture),
    };

    private static string? BodyOf(string text) =>
        Heads.FirstOrDefault(head => text.StartsWith(head, StringComparison.Ordinal)) is { } head ? text[head.Length..] : null;

    internal static TriggeredAbility? Read(XmageCard card, string line, int index)
    {
        var text = line.Trim();
        if (BodyOf(text) is not { } body) return null;
        var id = $"{card.Id}:event{index}";
        if (HostCounterBody().Match(body) is { Success: true } hostCounter)
            return new TriggeredAbility(id, text[..(text.IndexOf(',') )], TriggerType.OnAttacks, [], [],
                [new CounterOnAttachedHostEffect(HostCounterCount(hostCounter))], text,
                [new AttachedAttackerCondition()], needsOnBattlefield: true, step: "");
        if (HostDoubleCountersBody().Match(body) is { Success: true } hostDouble)
            return new TriggeredAbility(id, text[..(text.IndexOf(',') )], TriggerType.OnAttacks, [], [],
                [new DoubleCountersOnHostEffect(CounterDoubling.Kind(hostDouble.Groups["kind"].Value))], text,
                [new AttachedAttackerCondition()], needsOnBattlefield: true, step: "");
        // Mage Slayer: "it deals damage equal to its power to defending player."
        if (body == "it deals damage equal to its power to defending player.")
            return new TriggeredAbility(id, text[..(text.IndexOf(',') )], TriggerType.OnAttacks, [], [],
                [new AttachedHostPowerToDefendingPlayerDamageEffect()], text,
                [new AttachedAttackerCondition()], needsOnBattlefield: true, step: "");
        // Two-Handed Axe: "double its power until end of turn."
        if (body == "double its power until end of turn.")
            return new TriggeredAbility(id, text[..text.IndexOf(',')], TriggerType.OnAttacks, [], [],
                [new AttachedHostEffect(HostAction.DoublePower)], text,
                [new AttachedAttackerCondition()], needsOnBattlefield: true, step: "");
        // "it" in these bodies is the attacking creature, an event object the clause readers do not resolve. A word
        // boundary, not " it ": "put a +1/+1 counter on it." ends the sentence, and the same pronoun must refuse there.
        if (Regex.IsMatch(body, @"\bit\b", RegexOptions.IgnoreCase) && !ExactTriggerBody.PronounIsInternal(body)) return null;
        if (ExactTriggerBody.Read(body, card.Name) is { Count: > 0 } effects && !ExactTriggerBody.HasUnanswerableScry(effects))
            return new TriggeredAbility(id, text[..(text.IndexOf(',') )], TriggerType.OnAttacks, [], [], effects, text,
                [new AttachedAttackerCondition()], needsOnBattlefield: true, step: "");
        if (TargetedTriggerBody.Read(body, card.Name, another: true) is { } targeted)
            return TargetedTriggerBody.Expand(new TriggeredAbility(id, text[..text.IndexOf(',')], TriggerType.OnAttacks, [], [], [targeted],
                text, [new AttachedAttackerCondition()], needsOnBattlefield: true, step: ""));
        return null;
    }

    internal static bool Supports(CardDefinition definition, TriggeredAbility ability) =>
        ability is { Trigger: TriggerType.OnAttacks, Targets.Count: 0, Costs.Count: 0, NeedsOnBattlefield: true, Step.Length: 0,
            Conditions: [AttachedAttackerCondition] }
        && BodyOf(ability.Text) is { } body
        && (HostCounterBody().Match(body) is { Success: true } hostCounter
            ? ability.Effects is [CounterOnAttachedHostEffect host] && host.Count == HostCounterCount(hostCounter)
            : HostDoubleCountersBody().Match(body) is { Success: true } hostDouble
                ? ability.Effects is [DoubleCountersOnHostEffect doubled] && doubled.CounterType == CounterDoubling.Kind(hostDouble.Groups["kind"].Value)
            : body == "it deals damage equal to its power to defending player."
                ? ability.Effects is [AttachedHostPowerToDefendingPlayerDamageEffect]
                : body == "double its power until end of turn."
                    ? ability.Effects is [AttachedHostEffect { Action: HostAction.DoublePower }]
                : ExactTriggerBody.Matches(body, definition.Name, ability.Effects)
                    && !ExactTriggerBody.HasUnanswerableScry(ability.Effects))
        && (TriggerOncePerTurn.IsPrinted(definition.OracleText, ability.Text)
            || definition.OracleText.Split('$').Any(field => field.Trim() is var printed
                && printed.Replace(" attacks or blocks, ", " attacks, ", StringComparison.Ordinal) == ability.Text));
}

/// <summary>"put N +1/+1 counters on it" on an attached-attack trigger: the attached creature, not the Equipment or Aura.</summary>
internal sealed class CounterOnAttachedHostEffect(int count) : EffectComponent
{
    internal int Count { get; } = count;
    public override string Id => $"counter-host:{MagicCounters.PlusOnePlusOne}:{Count}";
    public override string Describe() => $"put {Count} +1/+1 counter(s) on the equipped or enchanted creature";

    public override void Resolve(EffectContext context)
    {
        if (context.State.Cards.TryGet(context.Resolution.Source) is not { AttachedTo: { } host }
            || context.State.Cards.TryGet(host) is not { Zone.Kind: ZoneKind.Battlefield } creature) return;
        context.Runtime.AddCounter(host, MagicCounters.PlusOnePlusOne, Count);
        context.Log($"{MagicCardNames.Name(context, creature)} gets {Count} +1/+1 counter(s).");
    }
}

/// <summary>The creature this Equipment or Aura is attached to is among the declared attackers.</summary>
internal sealed class AttachedAttackerCondition : IEventAwareCondition
{
    public bool IsMet(EffectContext context) => false;
    public string Describe() => "the equipped or enchanted creature attacks";
    public bool IsMetFor(EffectContext context, IReadOnlyList<CardInstanceId> attackers) =>
        context.State.Cards.TryGet(context.Resolution.Source) is { AttachedTo: { } host } && attackers.Contains(host);
}

/// <summary>Mage Slayer: "it deals damage equal to its power to defending player."</summary>
internal sealed class AttachedHostPowerToDefendingPlayerDamageEffect : EffectComponent
{
    public override string Id => "attached-host-power-to-defending-player";
    public override string Describe() => "it deals damage equal to its power to defending player";

    public override void Resolve(EffectContext context)
    {
        if (context.State.Cards.TryGet(context.Resolution.Source) is not { AttachedTo: { } host }
            || context.State.Cards.TryGet(host) is not { Zone.Kind: ZoneKind.Battlefield } creature) return;
        var defending = DefendingPlayer.Of(context);
        if (defending is null || defending == PlayerId.None) return;
        var power = MagicRules.PowerOf(context.State, creature);
        if (power <= 0) return;
        // "it deals damage": the equipped creature is the source (lifelink, infect and the like are its own, CR 120.3).
        context.Runtime.DealDamageToPlayer(new PlayerDamage(creature.Id, creature.Controller, defending.Value, power));
        context.Log($"{MagicCardNames.Name(context, creature)} deals {power} damage to the defending player.");
    }
}
