// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using System.Globalization;
using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

public sealed partial class MagicRules
{
    private const string TargetedMarker = "magic.became-target";

    /// <summary>
    /// "When ~ becomes the target of a spell or ability, ...": checked with state-based actions, so a spell or ability that
    /// is put on the stack - or gets its targets after being put there - is seen before anyone receives priority. A marker
    /// on the permanent names each stack object already counted, so a check, a snapshot or a restore never fires it twice.
    /// </summary>
    private void CollectBecameTargetTriggers(MatchState state, IEffectRuntime runtime)
    {
        // A watcher ("a permanent you control becomes the target...") watches other permanents
        // being targeted, so its presence anywhere on the battlefield opens the scan.
        var anyWatcher = state.Battlefields.Any(card => TargetedTriggers.HasWatcher(state.Cards.GetDefinition(card.Id)));
        foreach (var card in state.Battlefields)
        {
            if (card.TurnBound.Count > 0)
                card.TurnBound.RemoveAll(effect => effect.Kind == TargetedMarker
                    && !state.Stack.Any(entry => Key(entry.Id) == effect.Keyword));
            // A face-down disguised permanent has ward {2} (CR 702.168a).
            if (card.IsFaceDown && state.Stack.Count > 0 && _pool.Find(card.DefinitionId) is { } hidden && Morph.IsDisguise(hidden))
                foreach (var entry in state.Stack.ToArray())
                {
                    if (entry.Countered || !entry.Resolution.Targets.Contains(card.Id)
                        || card.TurnBound.Any(effect => effect.Kind == TargetedMarker && effect.Keyword == Key(entry.Id))) continue;
                    card.TurnBound.Add(new TurnBoundEffect(TargetedMarker, Key(entry.Id), null));
                    if (!state.OpponentsOf(card.Controller).Any(opponent => opponent.Id == entry.Controller)) continue;
                    var ability = Morph.DisguiseWard(hidden.Id);
                    _waitingTriggers.Add(new TriggerEngine.Pending
                    {
                        Id = FormattableString.Invariant($"{ability.Trigger}:{card.Id}:{_triggers.NextSequence++}"),
                        Ability = ability, Source = card.Id, Controller = card.Controller, Reason = "disguise ward",
                        EventController = new EventController(entry.Controller, entry.SourceCard),
                    });
                    runtime.Log($"{card.Controller} has a waiting trigger: Ward");
                }
            if (card.IsFaceDown || state.Stack.Count == 0) continue;
            var definition = state.Cards.GetDefinition(card.Id);
            var ward = Ward.Has(definition) || SelfAnimation.Of(state, card)?.WardCost is not null
                || WardGrant.ActiveCost(state, card) is not null || WardGranted.Costs(state, card).Any();
            if (!ward && !TargetedTriggers.Has(definition) && !anyWatcher) continue;
            foreach (var entry in state.Stack.ToArray())
            {
                if (entry.Countered || !entry.Resolution.Targets.Contains(card.Id)
                    || card.TurnBound.Any(effect => effect.Kind == TargetedMarker && effect.Keyword == Key(entry.Id))) continue;
                card.TurnBound.Add(new TurnBoundEffect(TargetedMarker, Key(entry.Id), null));
                foreach (var pending in _triggers.Collect(state, runtime, TriggerType.OnBecameTarget,
                             "A permanent became the target of a spell or ability.", [card.Id], TargetedTriggers.Supports)
                             .Where(pending => TargetedTriggers.Qualifies(state, pending.Ability, entry, card)))
                {
                    // Valiant: once each turn per source; the first qualifying targeting uses it up (CR 603.2h).
                    if (TargetedTriggers.FirstTimeEachTurn(pending.Ability) && pending.Ability is TriggeredAbility valiant)
                    {
                        if (TriggerOncePerTurn.UsedThisTurn(state, card, valiant)) continue;
                        TriggerOncePerTurn.Use(state, card, valiant);
                    }
                    // "that player": the controller of the targeting spell or ability is the event's player.
                    _waitingTriggers.Add(EventPlayer.Uses(pending.Ability)
                        ? pending with { EventController = new EventController(entry.Controller, entry.SourceCard) } : pending);
                    runtime.Log($"{pending.Controller} has a waiting trigger: {pending.Ability.Name}");
                }
                // Ward: only a spell or ability an opponent controls; that player and the object's source are the event.
                if (ward && state.OpponentsOf(card.Controller).Any(opponent => opponent.Id == entry.Controller))
                    foreach (var pending in _triggers.Collect(state, runtime, TriggerType.OnBecameTarget,
                                 "A ward permanent became the target of an opponent's spell or ability.", [card.Id],
                                 (wardDefinition, wardAbility) => Ward.Supports(wardDefinition, wardAbility)
                                     || SelfAnimation.SupportsGranted(wardDefinition, wardAbility)
                                     || WardGrant.Supports(wardDefinition, wardAbility))
                                 .Where(pending => pending.Source == card.Id))
                    {
                        _waitingTriggers.Add(pending with { EventController = new EventController(entry.Controller, entry.SourceCard) });
                        runtime.Log($"{pending.Controller} has a waiting trigger: {pending.Ability.Name}");
                    }
            }
        }

        static string Key(StackItemId id) => id.Value.ToString(CultureInfo.InvariantCulture);
    }
}

/// <summary>
/// "When ~ becomes the target of a spell or ability, &lt;exact body&gt;." and its qualified forms: "of a spell", "... an
/// opponent controls", "... you control" (the targeting object's kind and controller, checked against the stack object that
/// targeted it). "that player" in the body is the targeting object's controller.
/// </summary>
internal static class TargetedTriggers
{
    private static readonly string[] Subjects = ["this creature", "this permanent", "this artifact", "this enchantment"];
    private static readonly (string Phrase, bool SpellOnly, int Whose)[] Qualifiers =
    [
        ("a spell or ability", false, 0), ("a spell or ability an opponent controls", false, 1), ("a spell or ability you control", false, 2),
        ("a spell", true, 0), ("a spell an opponent controls", true, 1), ("a spell you control", true, 2),
    ];

    // Valiant: "... for the first time each turn" is the once-each-turn limit of the same event (TriggerOncePerTurn, CR 603.2h).
    private static IEnumerable<(string Head, TargetedItselfCondition Condition)> Heads(string name) =>
        from subject in Subjects.Prepend(name)
        from word in new[] { "When", "Whenever" }
        from qualifier in Qualifiers
        from first in new[] { "", " for the first time each turn" }
        select ($"{word} {subject} becomes the target of {qualifier.Phrase}{first}, ", new TargetedItselfCondition(qualifier.SpellOnly, qualifier.Whose));

    // "Whenever a permanent you control becomes the target of ...": the watcher variant, whose
    // subject is any permanent its controller controls (Battle Mammoth, Mila).
    private static IEnumerable<(string Head, ControlledPermanentTargetedCondition Condition)> WatcherHeads() =>
        from word in new[] { "When", "Whenever" }
        from qualifier in Qualifiers
        select ($"{word} a permanent you control becomes the target of {qualifier.Phrase}, ",
            new ControlledPermanentTargetedCondition(qualifier.SpellOnly, qualifier.Whose));

    internal static TriggeredAbility? Read(XmageCard card, string text, string id, Func<string, IReadOnlyList<IEffect>?> body)
    {
        if (!text.Contains(" becomes the target of a spell", StringComparison.Ordinal)) return null; // part of every head below
        if (WatcherHeads().FirstOrDefault(head => text.StartsWith(head.Head, StringComparison.Ordinal)) is { Head: not null } watcher
            && body(text[watcher.Head.Length..]) is { } watcherEffects)
            return new TriggeredAbility(id, watcher.Head.TrimEnd(' ', ','), TriggerType.OnBecameTarget, [], [], watcherEffects, text,
                [watcher.Condition], needsOnBattlefield: true, step: "");
        if (Heads(card.Name).FirstOrDefault(head => text.StartsWith(head.Head, StringComparison.Ordinal)) is not { Head: not null } header
            || body(text[header.Head.Length..]) is not { } effects) return null;
        return new TriggeredAbility(id, header.Head.TrimEnd(' ', ','), TriggerType.OnBecameTarget, [], [], effects, text,
            [header.Condition], needsOnBattlefield: true, step: "");
    }

    /// <summary>Valiant: "... for the first time each turn" (MagicRules.CollectBecameTargetTriggers records each use).</summary>
    internal static bool FirstTimeEachTurn(ICardAbility ability) =>
        ability is TriggeredAbility { Trigger: TriggerType.OnBecameTarget } triggered
        && triggered.Text.Contains(" for the first time each turn, ", StringComparison.Ordinal);

    internal static bool Has(CardDefinition definition) =>
        definition.OracleText.Contains(" becomes the target of a spell", StringComparison.Ordinal);

    internal static bool HasWatcher(CardDefinition definition) =>
        definition.OracleText.Contains("a permanent you control becomes the target of a spell", StringComparison.Ordinal);

    internal static bool Supports(CardDefinition definition, TriggeredAbility ability) =>
        ability is { Trigger: TriggerType.OnBecameTarget, Costs.Count: 0, Targets.Count: > 0, NeedsOnBattlefield: true, Step.Length: 0,
            Conditions: [TargetedItselfCondition] }
        && TargetedTriggerBody.Supports(definition, ability)
        || ability is { Trigger: TriggerType.OnBecameTarget, Costs.Count: 0, Targets.Count: 0, NeedsOnBattlefield: true, Step.Length: 0,
            Conditions: [TargetedItselfCondition carried] }
        && Heads(definition.Name).FirstOrDefault(head => ability.Text.StartsWith(head.Head, StringComparison.Ordinal)) is { Head: not null } header
        && header.Condition.SpellOnly == carried.SpellOnly && header.Condition.Whose == carried.Whose
        && ExactTriggerBody.Matches(ability.Text[header.Head.Length..], definition.Name, ability.Effects)
        || ability is { Trigger: TriggerType.OnBecameTarget, Costs.Count: 0, Targets.Count: 0, NeedsOnBattlefield: true, Step.Length: 0,
            Conditions: [ControlledPermanentTargetedCondition watcherCarried] }
        && WatcherHeads().FirstOrDefault(head => ability.Text.StartsWith(head.Head, StringComparison.Ordinal)
            && head.Condition.SpellOnly == watcherCarried.SpellOnly && head.Condition.Whose == watcherCarried.Whose) is { Head: not null } watcherHead
        && ExactTriggerBody.Matches(ability.Text[watcherHead.Head.Length..], definition.Name, ability.Effects);

    /// <summary>The targeting stack object is of the printed kind and controller.</summary>
    internal static bool Qualifies(MatchState state, TriggeredAbility ability, StackEntry targeting, CardInstance permanent) =>
        ability.Conditions is [TargetedItselfCondition condition] ? QualifiesCore(state, condition.SpellOnly, condition.Whose, targeting, permanent)
        : ability.Conditions is [ControlledPermanentTargetedCondition watcher] ? QualifiesCore(state, watcher.SpellOnly, watcher.Whose, targeting, permanent)
        : true;

    private static bool QualifiesCore(MatchState state, bool spellOnly, int whose, StackEntry targeting, CardInstance permanent) =>
        (!spellOnly || targeting.Kind == StackItemKind.Spell)
        && whose switch
        {
            1 => state.OpponentsOf(permanent.Controller).Any(opponent => opponent.Id == targeting.Controller),
            2 => targeting.Controller == permanent.Controller,
            _ => true,
        };
}

/// <summary>The event's subject is this permanent: it is the one that became a target (of a spell only; of an opponent's or
/// its controller's object, when <see cref="Whose"/> is 1 or 2).</summary>
internal sealed class TargetedItselfCondition(bool spellOnly = false, int whose = 0) : IEventAwareCondition
{
    internal bool SpellOnly { get; } = spellOnly;
    internal int Whose { get; } = whose;
    public bool IsMet(EffectContext context) => false;
    public bool IsMetFor(EffectContext context, IReadOnlyList<CardInstanceId> targeted) => targeted.Contains(context.Resolution.Source);
    public string Describe() => "this permanent became a target";
}

/// <summary>The watcher form: a permanent this permanent's controller controls became a target.</summary>
internal sealed class ControlledPermanentTargetedCondition(bool spellOnly = false, int whose = 0) : IEventAwareCondition
{
    internal bool SpellOnly { get; } = spellOnly;
    internal int Whose { get; } = whose;
    public bool IsMet(EffectContext context) => false;
    public bool IsMetFor(EffectContext context, IReadOnlyList<CardInstanceId> targeted) =>
        targeted.Any(id => context.State.Cards.TryGet(id) is { } card && card.Controller == context.Controller);
    public string Describe() => "a permanent you control became a target";
}
