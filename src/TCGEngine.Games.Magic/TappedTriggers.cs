// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>
/// "Whenever ~ / this creature becomes tapped, ..." and "Whenever enchanted creature / land / permanent becomes tapped, ..."
/// with exact bodies: TriggerType.OnTapped, collected by MagicRules.OnCardTapped for the permanent that became tapped.
/// </summary>
internal static partial class TappedTriggers
{
    [System.Text.RegularExpressions.GeneratedRegex(@"\Aput an? (?<kind>[+-]\d+/[+-]\d+) counters? on it\.\z", System.Text.RegularExpressions.RegexOptions.CultureInvariant)]
    private static partial System.Text.RegularExpressions.Regex HostStatCounter();

    private static IEnumerable<(string Head, bool Attached)> Heads(string name) =>
        new[] { name, "this creature", "this artifact", "this land", "this enchantment" }
            .Select(subject => ($"Whenever {subject} becomes tapped, ", false))
            .Concat(new[] { "creature", "land", "permanent", "artifact" }.SelectMany(kind => new[]
            {
                ($"Whenever enchanted {kind} becomes tapped, ", true),
                // The "When enchanted land becomes tapped" printings (Blight, Kudzu).
                ($"When enchanted {kind} becomes tapped, ", true),
            }));

    // "Whenever a Forest an opponent controls becomes tapped, " / "Whenever a Merfolk you control becomes tapped, ": any permanent of
    // the kind, watched (TappedWatchCondition).
    [System.Text.RegularExpressions.GeneratedRegex(@"\AWhenever an? (?<subject>[A-Za-z]+) (?:(?<who>you control|an opponent controls) )?becomes tapped, ",
        System.Text.RegularExpressions.RegexOptions.CultureInvariant)]
    private static partial System.Text.RegularExpressions.Regex WatchHead();

    internal static TriggeredAbility? Read(XmageCard card, string text, string id, Func<string, IReadOnlyList<IEffect>?> body)
    {
        // "Whenever this creature saddles a Mount or crews a Vehicle during your main phase, ..."
        // (Canyon Vaulter, Reckless Velocitaur): collected when the rider taps for the crew cost
        // in a main phase (MagicRules.OnCardTapped); the crewed permanent is named by the stamp.
        foreach (var subject in new[] { card.Name, "this creature" })
        {
            var crewedHead = $"Whenever {subject} saddles a Mount or crews a Vehicle during your main phase, ";
            if (text.StartsWith(crewedHead, StringComparison.Ordinal) && body(text[crewedHead.Length..]) is { } crewedEffects
                && crewedEffects is not [TargetedBody])
                return new TriggeredAbility(id, crewedHead.TrimEnd(' ', ','), TriggerType.OnTapped, [], [], crewedEffects, text,
                    [new CrewedDuringMainPhaseCondition()], needsOnBattlefield: true, step: "");
        }
        // "Whenever this creature becomes tapped during your turn, untap it." (Interface Ace).
        foreach (var subject in new[] { card.Name, "this creature" })
        {
            var duringTurnHead = $"Whenever {subject} becomes tapped during your turn, ";
            if (text.StartsWith(duringTurnHead, StringComparison.Ordinal) && body(text[duringTurnHead.Length..]) is { } duringEffects
                && duringEffects is not [TargetedBody])
                return new TriggeredAbility(id, duringTurnHead.TrimEnd(' ', ','), TriggerType.OnTapped, [], [], duringEffects, text,
                    [new TappedAsItselfDuringTurnCondition()], needsOnBattlefield: true, step: "");
        }
        foreach (var (head, attached) in Heads(card.Name))
        {
            // "Whenever enchanted creature becomes tapped, put a -0/-2 counter on it." (Spirit Shackle):
            // "it" is the host, never the Aura itself.
            if (attached && text.StartsWith(head, StringComparison.Ordinal)
                && HostStatCounter().Match(text[head.Length..].Trim()) is { Success: true } hostCounter)
                return new TriggeredAbility(id, head.TrimEnd(' ', ','), TriggerType.OnTapped, [], [],
                    [new AddCounterToEnchantedEffect(hostCounter.Groups["kind"].Value)], text,
                    [new AttachedTappedCondition()], needsOnBattlefield: true, step: "");
            // "When enchanted land becomes tapped, destroy it. That land's controller
            // may attach this Aura to a land of their choice." (Kudzu): destroy, then reattach.
            if (attached && text.StartsWith(head, StringComparison.Ordinal)
                && KudzuReattachChoiceEffect.ReadBody(text[head.Length..].Trim(), card.Name) is { } reattach)
                return new TriggeredAbility(id, head.TrimEnd(' ', ','), TriggerType.OnTapped, [], [],
                    [new DestroyAttachedHostEffect(), reattach], text,
                    [new AttachedTappedCondition()], needsOnBattlefield: true, step: "");
            // "When enchanted land becomes tapped, destroy it." (Blight): the host is the Aura's own attachment.
            if (attached && text.StartsWith(head, StringComparison.Ordinal)
                && text[head.Length..].Trim() == "destroy it.")
                return new TriggeredAbility(id, head.TrimEnd(' ', ','), TriggerType.OnTapped, [], [],
                    [new DestroyAttachedHostEffect()], text, [new AttachedTappedCondition()], needsOnBattlefield: true, step: "");
            if (text.StartsWith(head, StringComparison.Ordinal) && body(text[head.Length..]) is { } effects
                && (effects is not [TargetedBody] || !attached))
                // A single-target body on the permanent's own tap chooses its target as the trigger is put on the stack.
                return TargetedTriggerBody.Expand(new TriggeredAbility(id, head.TrimEnd(' ', ','), TriggerType.OnTapped, [], [], effects, text,
                    [attached ? new AttachedTappedCondition() : new TappedAsItselfCondition()], needsOnBattlefield: true, step: ""));
        }
        if (WatchHead().Match(text) is { Success: true } watch && TappedWatchCondition.Of(watch.Groups["subject"].Value, watch.Groups["who"].Value) is { } condition
            && body(text[watch.Length..]) is { } watched && watched is not [TargetedBody])
            return new TriggeredAbility(id, watch.Value.TrimEnd(' ', ','), TriggerType.OnTapped, [], [], watched, text, [condition],
                needsOnBattlefield: true, step: "");
        return null;
    }

    internal static bool Supports(CardDefinition definition, TriggeredAbility ability)
    {
        if (ability is not { Trigger: TriggerType.OnTapped, Costs.Count: 0, NeedsOnBattlefield: true, Step.Length: 0 }) return false;
        if (ability.Conditions is [TappedWatchCondition watching])
            return ability.Targets.Count == 0 && WatchHead().Match(ability.Text) is { Success: true } watch
                && TappedWatchCondition.Of(watch.Groups["subject"].Value, watch.Groups["who"].Value) == watching
                && ExactTriggerBody.Matches(ability.Text[watch.Length..], definition.Name, ability.Effects)
                && !ExactTriggerBody.HasUnanswerableScry(ability.Effects)
                && TriggerOncePerTurn.IsPrinted(definition.OracleText, ability.Text);
        if (ability.Conditions is [CrewedDuringMainPhaseCondition]
            && new[] { definition.Name, "this creature" }.Select(subject => $"Whenever {subject} saddles a Mount or crews a Vehicle during your main phase, ")
                .FirstOrDefault(head => ability.Text.StartsWith(head, StringComparison.Ordinal)) is { } crewedHead)
            return ability.Targets.Count == 0
                && ExactTriggerBody.Matches(ability.Text[crewedHead.Length..], definition.Name, ability.Effects)
                && !ExactTriggerBody.HasUnanswerableScry(ability.Effects);
        if (ability.Conditions is [TappedAsItselfDuringTurnCondition]
            && new[] { definition.Name, "this creature" }.Select(subject => $"Whenever {subject} becomes tapped during your turn, ")
                .FirstOrDefault(head => ability.Text.StartsWith(head, StringComparison.Ordinal)) is { } duringHead)
            return ability.Targets.Count == 0
                && ExactTriggerBody.Matches(ability.Text[duringHead.Length..], definition.Name, ability.Effects)
                && !ExactTriggerBody.HasUnanswerableScry(ability.Effects)
                && TriggerOncePerTurn.IsPrinted(definition.OracleText, ability.Text);
        return ability.Conditions is [TappedAsItselfCondition or AttachedTappedCondition]
            && Heads(definition.Name).FirstOrDefault(entry => ability.Text.StartsWith(entry.Head, StringComparison.Ordinal)) is { Head: { } head } match
            && match.Attached == ability.Conditions[0] is AttachedTappedCondition
            && (match.Attached && HostStatCounter().Match(ability.Text[head.Length..].Trim()) is { Success: true } hostCounter
                    ? ability.Effects is [AddCounterToEnchantedEffect hostEffect] && hostEffect.CounterType == hostCounter.Groups["kind"].Value
                : match.Attached && KudzuReattachChoiceEffect.ReadBody(ability.Text[head.Length..].Trim(), definition.Name) is { } reattach
                    ? ability.Effects is [DestroyAttachedHostEffect, KudzuReattachChoiceEffect read] && read.Optional == reattach.Optional
                : match.Attached && ability.Text[head.Length..].Trim() == "destroy it."
                    ? ability.Effects is [DestroyAttachedHostEffect]
                : ability.Targets.Count == 0 && ExactTriggerBody.Matches(ability.Text[head.Length..], definition.Name, ability.Effects)
                    && !ExactTriggerBody.HasUnanswerableScry(ability.Effects)
                || ability.Targets.Count > 0 && !match.Attached && TargetedTriggerBody.Supports(definition, ability));
    }
}

/// <summary>A permanent of the kind (and controller) became tapped: "a Forest an opponent controls", "a Merfolk you control".</summary>
internal sealed record TappedWatchCondition(string Subject, bool? Yours) : IEventAwareCondition
{
    private static readonly string[] CardTypes = [MagicCardTypes.Creature, MagicCardTypes.Land, MagicCardTypes.Artifact, MagicCardTypes.Enchantment];

    internal static TappedWatchCondition? Of(string subject, string who)
    {
        var known = CardTypes.Any(type => type.Equals(subject, StringComparison.OrdinalIgnoreCase)) || subject == "permanent"
            || subject is "Plains" or "Island" or "Swamp" or "Mountain" or "Forest" || CreatureTypes.Canonical.ContainsKey(CreatureTypes.Normalize(subject));
        return known ? new TappedWatchCondition(subject, who switch { "you control" => true, "an opponent controls" => false, _ => null }) : null;
    }

    public bool IsMet(EffectContext context) => false;
    public string Describe() => $"a {Subject}{(Yours switch { true => " you control", false => " an opponent controls", _ => "" })} became tapped";

    public bool IsMetFor(EffectContext context, IReadOnlyList<CardInstanceId> subjects) => subjects is [var tapped]
        && context.State.Cards.TryGet(tapped) is { Zone.Kind: ZoneKind.Battlefield } card
        && (Yours is not { } yours || (card.Controller == context.Controller) == yours
            && (yours || context.State.OpponentsOf(context.Controller).Any(player => player.Id == card.Controller)))
        && Matches(context.State, tapped);

    private bool Matches(MatchState state, CardInstanceId tapped)
    {
        if (Subject == "permanent") return true;
        var type = CardTypes.FirstOrDefault(candidate => candidate.Equals(Subject, StringComparison.OrdinalIgnoreCase));
        return type is not null ? MagicRules.HasCurrentType(state, tapped, type) : MagicRules.HasCurrentSubtype(state, tapped, Subject);
    }
}

/// <summary>This creature saddled or crewed in its controller's main phase: it became tapped in a main phase of its controller's turn.</summary>
internal sealed class CrewedDuringMainPhaseCondition : IEventAwareCondition
{
    public bool IsMet(EffectContext context) => false;
    public string Describe() => "this creature saddled a Mount or crewed a Vehicle during your main phase";
    public bool IsMetFor(EffectContext context, IReadOnlyList<CardInstanceId> subjects) =>
        subjects.Contains(context.Resolution.Source) && context.State.ActivePlayer == context.Controller
        && context.State.Phase is nameof(MagicPhase.PrecombatMain) or nameof(MagicPhase.PostcombatMain)
        && context.State.Cards.TryGet(context.Resolution.Source) is { Zone.Kind: ZoneKind.Battlefield }
        && ((CardInstance)context.State.Cards.Get(context.Resolution.Source)).TurnBound.Any(mark =>
            mark.Kind.StartsWith(CrewedVehicleMark.Prefix, StringComparison.Ordinal) && mark.ExpiresOnTurn == context.State.TurnNumber);
}

/// <summary>This creature became tapped during its controller's turn ("becomes tapped during your turn").</summary>
internal sealed class TappedAsItselfDuringTurnCondition : IEventAwareCondition
{
    public bool IsMet(EffectContext context) => false;
    public string Describe() => "this creature became tapped during your turn";
    public bool IsMetFor(EffectContext context, IReadOnlyList<CardInstanceId> subjects) =>
        subjects.Contains(context.Resolution.Source) && context.State.ActivePlayer == context.Controller
        && context.State.Cards.TryGet(context.Resolution.Source) is { Zone.Kind: ZoneKind.Battlefield };
}

/// <summary>The permanent that became tapped is the one this Aura is attached to.</summary>
internal sealed class AttachedTappedCondition : IEventAwareCondition
{
    public bool IsMet(EffectContext context) => false;
    public string Describe() => "the enchanted permanent became tapped";
    public bool IsMetFor(EffectContext context, IReadOnlyList<CardInstanceId> subjects) => subjects is [var tapped]
        && context.State.Cards.TryGet(context.Resolution.Source) is { } aura && aura.AttachedTo == tapped;
}

/// <summary>
/// "Whenever ~ / this creature becomes untapped, ..." (Inspired) with an exact or single-target body: TriggerType.OnUntapped,
/// collected by MagicRules.OnCardUntapped for the permanent that became untapped (during the untap step they wait for upkeep).
/// </summary>
internal static class UntappedTriggers
{
    private static IEnumerable<string> Heads(string name) =>
        new[] { name, "this creature", "this artifact", "this land", "this permanent" }.Select(subject => $"Whenever {subject} becomes untapped, ");

    internal static TriggeredAbility? Read(XmageCard card, string text, string id, Func<string, IReadOnlyList<IEffect>?> body)
    {
        foreach (var head in Heads(card.Name))
            if (text.StartsWith(head, StringComparison.Ordinal) && body(text[head.Length..]) is { } effects)
                return TargetedTriggerBody.Expand(new TriggeredAbility(id, head.TrimEnd(' ', ','), TriggerType.OnUntapped, [], [], effects, text,
                    [new UntappedAsItselfCondition()], needsOnBattlefield: true, step: ""));
        return null;
    }

    internal static bool Supports(CardDefinition definition, TriggeredAbility ability) =>
        ability is { Trigger: TriggerType.OnUntapped, Costs.Count: 0, NeedsOnBattlefield: true, Step.Length: 0,
            Conditions: [UntappedAsItselfCondition] }
        && Heads(definition.Name).FirstOrDefault(head => ability.Text.StartsWith(head, StringComparison.Ordinal)) is { } head
        && (ability.Targets.Count == 0 && ExactTriggerBody.Matches(ability.Text[head.Length..], definition.Name, ability.Effects)
                && !ExactTriggerBody.HasUnanswerableScry(ability.Effects)
            || ability.Targets.Count > 0 && TargetedTriggerBody.Supports(definition, ability));
}

/// <summary>The permanent that became untapped is this ability's source.</summary>
public sealed class UntappedAsItselfCondition : IEventAwareCondition
{
    public bool IsMetFor(EffectContext context, IReadOnlyList<CardInstanceId> subjects) => subjects.Contains(context.Resolution.Source);
    public bool IsMet(EffectContext context) => false;
    public string Describe() => "this permanent became untapped";
}

public sealed partial class MagicRules
{
    public void OnCardUntapped(MatchState state, CardInstanceId card, IEffectRuntime runtime)
    {
        if (state.Cards.TryGet(card) is { Zone.Kind: ZoneKind.Battlefield }) WhileSourceTappedEffects.RemoveForSource(state, card);
        if (state.Cards.TryGet(card) is not { Zone.Kind: ZoneKind.Battlefield, IsFaceDown: false }) return;
        foreach (var pending in _triggers.Collect(state, runtime, TriggerType.OnUntapped, "A permanent became untapped.", [card],
                     UntappedTriggers.Supports).Where(pending => pending.Source == card))
            _waitingTriggers.Add(pending);
    }
}
