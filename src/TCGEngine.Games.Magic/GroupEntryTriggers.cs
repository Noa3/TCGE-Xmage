// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using System.Text.RegularExpressions;
using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>
/// "Whenever one or more &lt;subject&gt; enter, ..." (Caretaker's Talent, Builder's Talent level 2):
/// a group-entry watcher collected by MagicRules.CollectEntryWatchers for every arrival; the arriving
/// permanent must match the printed subject under the trigger controller ("you control" is part of it).
/// Simultaneous arrivals are collected per permanent like every entry watcher; a printed
/// once-each-turn limit is enforced at placement, so a simultaneous batch still triggers once.
/// </summary>
internal static partial class GroupEntryTriggers
{
    [GeneratedRegex(@"\AWhenever one or more (?<subject>.+?) (?:enter|enters)(?: the battlefield)?(?: under your control)?, ", RegexOptions.CultureInvariant)]
    private static partial Regex Head();

    private static readonly string[] Plurals = ["permanents", "creatures", "tokens", "artifacts", "enchantments", "lands", "planeswalkers"];

    // The singular subject the shared PermanentSubject grammar reads ("noncreature, nonland permanents
    // you control" -> "noncreature nonland permanent you control"), or null when it cannot.
    private static string? SingularSubject(string subject)
    {
        var text = subject.Replace(",", "", StringComparison.Ordinal).Trim();
        foreach (var plural in Plurals)
        {
            if (text == plural) return text[..^1];
            if (text.StartsWith(plural + " ", StringComparison.Ordinal))
                text = plural[..^1] + text[plural.Length..];
            else if (text.EndsWith(" " + plural, StringComparison.Ordinal)) return text[..^plural.Length] + plural[..^1];
            else if (text.Contains(" " + plural + " ", StringComparison.Ordinal))
                text = text.Replace(" " + plural + " ", " " + plural[..^1] + " ", StringComparison.Ordinal);
        }
        return PermanentSubject.IsCreatureSubject(text) || PermanentSubject.Read(text) is not null ? text : null;
    }

    internal static TriggeredAbility? Read(XmageCard card, string text, int index)
    {
        var oncePerTurn = TriggerOncePerTurn.Split(text);
        var line = oncePerTurn ?? text;
        if (Head().Match(line) is not { Success: true } head) return null;
        var subject = SingularSubject(head.Groups["subject"].Value);
        // "other creatures": the grammar has no source-relative qualifier, so the exclusion
        // rides on the condition instead of the subject test.
        var other = subject?.StartsWith("other ", StringComparison.Ordinal) == true;
        if (other) subject = subject!["other ".Length..];
        if (subject is null || PermanentSubject.Read(subject) is null) return null;
        var body = line[head.Length..];
        var id = $"{card.Id}:event{index}";
        var name = head.Value.TrimEnd(' ', ',');
        var condition = new GroupEntryCondition(subject, other);
        TriggeredAbility? ability = null;
        // Frantic Scapegoat's transfer: suspect one of the arriving creatures instead of this one.
        if (SuspectEnteringCreatureEffect.TryRead(body, card.Name) is { } transfer)
            ability = new TriggeredAbility(id, name, TriggerType.OnEnterBattlefield, [], [], transfer, text, [condition],
                needsOnBattlefield: true, step: "");
        else if (ExactTriggerBody.Read(body, card.Name) is { Count: > 0 } effects && !ExactTriggerBody.HasUnanswerableScry(effects))
            ability = new TriggeredAbility(id, name, TriggerType.OnEnterBattlefield, [], [], effects, text, [condition],
                needsOnBattlefield: true, step: "");
        else if (TargetedTriggerBody.Read(body, card.Name, another: true) is { } targeted)
            ability = TargetedTriggerBody.Expand(new TriggeredAbility(id, name, TriggerType.OnEnterBattlefield, [], [],
                [targeted], text, [condition], needsOnBattlefield: true, step: ""));
        if (ability is not null && oncePerTurn is not null) TriggerOncePerTurn.Mark(ability);
        return ability;
    }

    internal static bool IsWatcher(TriggeredAbility ability) =>
        ability.Conditions.Any(condition => condition is GroupEntryCondition);

    internal static bool Supports(CardDefinition definition, TriggeredAbility ability)
    {
        if (ability is not { Trigger: TriggerType.OnEnterBattlefield, Costs.Count: 0, NeedsOnBattlefield: true, Step.Length: 0 }
            || ability.Conditions is not [GroupEntryCondition carried]) return false;
        if (!TriggerOncePerTurn.IsPrinted(definition.OracleText, ability.Text)) return false;
        var card = new XmageCard { Name = definition.Name, Types = definition.Types, OracleText = definition.OracleText };
        if (Read(card, ability.Text, 0) is not { Conditions: [GroupEntryCondition expected] } again
            || expected.Subject != carried.Subject) return false;
        return ability.Targets.Count > 0
            ? TargetedTriggerBody.Supports(definition, ability)
            : again.Effects.Count == ability.Effects.Count
                && again.Effects.Zip(ability.Effects).All(pair => pair.First.Id == pair.Second.Id);
    }
}

/// <summary>The arriving permanent matches the printed group subject ("one or more tokens you control");
/// "other" additionally excludes the trigger's own source.</summary>
internal sealed class GroupEntryCondition(string subject, bool other = false) : IEventAwareCondition
{
    internal string Subject { get; } = subject;
    internal bool Other { get; } = other;

    public bool IsMet(EffectContext context) => false;

    public string Describe() => $"one or more {(Other ? "other " : "")}{Subject} entered";

    public bool IsMetFor(EffectContext context, IReadOnlyList<CardInstanceId> arrivals) =>
        arrivals.Count > 0 && arrivals.All(id => context.State.Cards.TryGet(id) is { Zone.Kind: ZoneKind.Battlefield } card
            && PermanentSubject.Read(Subject) is { } test && test(context.State, card, context.Controller)
            && (!Other || id != context.Resolution.Source));
}
