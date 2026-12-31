// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>
/// "Whenever an opponent / you / a player discards a card, &lt;body&gt;" (CR 701.8): collected when a card moves from its owner's
/// hand to their graveyard; the discarding player is the event's player ("that player") and the card its object.
/// </summary>
internal static class DiscardTriggers
{
    /// <summary>Carried by a card while it moves from hand to graveyard as its own cycling cost.</summary>
    internal const string CycledTag = "magic.cycled";

    /// <summary>Prefix of the tag recording the X announced for a cycling cost ("magic.cycled-x:&lt;N&gt;").</summary>
    internal const string CycledXTagPrefix = "magic.cycled-x:";

    private static readonly (string Head, DiscardWho Who, bool CycledOnly)[] Heads =
    [
        ("Whenever an opponent discards a card, ", DiscardWho.Opponent, false),
        ("Whenever you discard a card, ", DiscardWho.You, false),
        ("Whenever a player discards a card, ", DiscardWho.Anyone, false),
        // "one or more cards": one trigger per discard batch (IsBatch; MagicRules keeps one waiting trigger per batch).
        ("Whenever you discard one or more cards, ", DiscardWho.You, false),
        ("Whenever an opponent discards one or more cards, ", DiscardWho.Opponent, false),
        ("Whenever a player discards one or more cards, ", DiscardWho.Anyone, false),
        ("Whenever you cycle or discard a card, ", DiscardWho.You, false),
        ("Whenever you cycle or discard another card, ", DiscardWho.You, false),
        ("When you cycle or discard a card, ", DiscardWho.You, false),
        // CR 702.29c: cycling a card discards it; these watch only discards that were cycling costs.
        ("Whenever you cycle a card, ", DiscardWho.You, true),
        ("Whenever you cycle another card, ", DiscardWho.You, true),
        ("Whenever a player cycles a card, ", DiscardWho.Anyone, true),
        ("Whenever an opponent cycles a card, ", DiscardWho.Opponent, true),
    ];

    private static IEnumerable<string> SelfCycleHeads(string name) =>
        [$"When you cycle {name}, ", "When you cycle this card, "];

    internal static TriggeredAbility? Read(XmageCard card, string line, int index)
    {
        var text = line.Trim();
        foreach (var (head, who, cycled) in Heads)
            if (text.StartsWith(head, StringComparison.Ordinal)
                && ExactTriggerBody.Read(text[head.Length..], card.Name) is { Count: > 0 } effects && !ExactTriggerBody.HasUnanswerableScry(effects))
                return new TriggeredAbility($"{card.Id}:event{index}", head.TrimEnd(' ', ','), TriggerType.OnDiscard, [], [], effects, text,
                    [new DiscardCondition(who, cycled)], needsOnBattlefield: true, step: "");
        // "Whenever a player cycles a card, you may pay {1}. If you do, ~ deals 2 damage to any target.": a single-target body,
        // chosen as the trigger is put on the stack.
        foreach (var (head, who, cycled) in Heads)
            if (text.StartsWith(head, StringComparison.Ordinal) && TargetedTriggerBody.Read(text[head.Length..], card.Name) is { } watchedTarget)
                return TargetedTriggerBody.Expand(new TriggeredAbility($"{card.Id}:event{index}", head.TrimEnd(' ', ','), TriggerType.OnDiscard,
                    [], [], [watchedTarget], text, [new DiscardCondition(who, cycled)], needsOnBattlefield: true, step: ""));
        // "When you cycle ~, ...": the cycled card's own trigger, bound from its graveyard as it is cycled (MagicRules).
        foreach (var head in SelfCycleHeads(card.Name))
            if (text.StartsWith(head, StringComparison.Ordinal)
                && ExactTriggerBody.Read(text[head.Length..], card.Name) is { Count: > 0 } own && !ExactTriggerBody.HasUnanswerableScry(own))
                return new TriggeredAbility($"{card.Id}:event{index}", head.TrimEnd(' ', ','), TriggerType.OnDiscard, [], [], own, text,
                    [new CycledItselfCondition()], needsOnBattlefield: false, step: "");
        // A single-target body ("When you cycle ~, you may have it deal 1 damage to any target."): chosen as the trigger is put on
        // the stack.
        foreach (var head in SelfCycleHeads(card.Name))
            if (text.StartsWith(head, StringComparison.Ordinal) && TargetedTriggerBody.Read(text[head.Length..], card.Name) is { } targeted)
                return TargetedTriggerBody.Expand(new TriggeredAbility($"{card.Id}:event{index}", head.TrimEnd(' ', ','), TriggerType.OnDiscard,
                    [], [], [targeted], text, [new CycledItselfCondition()], needsOnBattlefield: false, step: ""));
        return null;
    }

    /// <summary>The line is a "When you cycle ~" trigger whose body reads exactly.</summary>
    internal static bool ReadsSelfCycle(string name, string line) =>
        SelfCycleHeads(name).FirstOrDefault(head => line.Trim().StartsWith(head, StringComparison.Ordinal)) is { } head
        && (ExactTriggerBody.Read(line.Trim()[head.Length..], name) is { Count: > 0 } effects && !ExactTriggerBody.HasUnanswerableScry(effects)
            || TargetedTriggerBody.Read(line.Trim()[head.Length..], name) is not null);

    /// <summary>"Whenever you discard one or more cards": the discards of one instruction trigger it once.</summary>
    internal static bool IsBatch(TriggeredAbility ability) => ability.Text.Contains(" discard one or more cards, ", StringComparison.Ordinal)
        || ability.Text.Contains(" discards one or more cards, ", StringComparison.Ordinal);

    internal static bool IsSelfCycle(TriggeredAbility ability) =>
        ability is { Trigger: TriggerType.OnDiscard, NeedsOnBattlefield: false, Conditions: [CycledItselfCondition] };

    internal static bool Supports(CardDefinition definition, TriggeredAbility ability)
    {
        if (IsSelfCycle(ability) && ability.Targets.Count > 0)
            return ability is { Costs.Count: 0, Step.Length: 0 } && TargetedTriggerBody.Supports(definition, ability)
                && SelfCycleHeads(definition.Name).FirstOrDefault(head => ability.Text.StartsWith(head, StringComparison.Ordinal)) is { } targetedOwn
                && definition.OracleText.Split('$').Select(field => PrintedEntities.Fold(field.Trim())).Any(field => field == ability.Text
                    || field == $"When you cycle {definition.Name} or it dies, " + ability.Text[targetedOwn.Length..]
                    || field == "When you cycle this card or it dies, " + ability.Text[targetedOwn.Length..]);
        if (IsSelfCycle(ability))
            return ability is { Costs.Count: 0, Targets.Count: 0, Step.Length: 0 }
                && SelfCycleHeads(definition.Name).FirstOrDefault(head => ability.Text.StartsWith(head, StringComparison.Ordinal)) is { } own
                && ExactTriggerBody.Matches(ability.Text[own.Length..], definition.Name, ability.Effects)
                && !ExactTriggerBody.HasUnanswerableScry(ability.Effects)
                // Printed alone, or as the first half of "When you cycle ~ or it dies, ...".
                && definition.OracleText.Split('$').Select(field => PrintedEntities.Fold(field.Trim())).Any(field => field == ability.Text
                    || field == $"When you cycle {definition.Name} or it dies, " + ability.Text[own.Length..]
                    || field == "When you cycle this card or it dies, " + ability.Text[own.Length..]);
        // The collector's predicate sees the unstripped ability (a Class band condition may lead).
        var conds = ability.Conditions.Count > 0 && ability.Conditions[0] is LevelBandCondition
            ? ability.Conditions.Skip(1).ToArray() : ability.Conditions;
        return ability is { Trigger: TriggerType.OnDiscard, Costs.Count: 0, NeedsOnBattlefield: true, Step.Length: 0 }
            && conds is [DiscardCondition condition]
            && Heads.FirstOrDefault(entry => ability.Text.StartsWith(entry.Head, StringComparison.Ordinal)) is { Head: { } head, Who: var who, CycledOnly: var cycled }
            && who == condition.Who && cycled == condition.CycledOnly
            && (ability.Targets.Count == 0 && ExactTriggerBody.Matches(ability.Text[head.Length..], definition.Name, ability.Effects)
                    && !ExactTriggerBody.HasUnanswerableScry(ability.Effects)
                || ability.Targets.Count > 0 && TargetedTriggerBody.Supports(definition, ability))
            && TriggerOncePerTurn.IsPrinted(definition.OracleText, ability.Text);
    }
}

/// <summary>"When you cycle ~": never collected from a zone walk; MagicRules binds it to the card that was just cycled.</summary>
internal sealed class CycledItselfCondition : IEventAwareCondition
{
    public bool IsMet(EffectContext context) => false;
    public bool IsMetFor(EffectContext context, IReadOnlyList<CardInstanceId> subjects) => false;
    public string Describe() => "you cycled this card";
}

internal enum DiscardWho { Opponent, You, Anyone }

/// <summary>The discarded card's owner is an opponent, this trigger's controller, or anyone.</summary>
internal sealed class DiscardCondition(DiscardWho who, bool cycledOnly = false) : IEventAwareCondition, IEventPlayerCondition
{
    internal DiscardWho Who { get; } = who;
    /// <summary>Only a discard that paid its own card's cycling cost.</summary>
    internal bool CycledOnly { get; } = cycledOnly;
    public bool IsMet(EffectContext context) => false;
    public string Describe() => Who switch
    {
        DiscardWho.Opponent => "an opponent discarded a card", DiscardWho.You => "you discarded a card", _ => "a player discarded a card",
    };
    public bool IsMetFor(EffectContext context, IReadOnlyList<CardInstanceId> subjects) => subjects is [var discarded]
        && context.State.Cards.TryGet(discarded) is { } card && (!CycledOnly || card.Tags.Contains(DiscardTriggers.CycledTag)) && Who switch
        {
            DiscardWho.Opponent => card.Owner != context.Controller,
            DiscardWho.You => card.Owner == context.Controller,
            _ => true,
        };
}
