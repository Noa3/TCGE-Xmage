// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using System.Globalization;
using System.Text.RegularExpressions;
using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>
/// The Antiquities/Tempest clockworks: a permanent that enters with a fixed number of +1/+0
/// counters (PrintedEntryCounterSentence), loses one at end of combat if it attacked or blocked
/// this combat, and can be reloaded with {X},{T} during its controller's upkeep up to the same
/// total. Both printed trigger shapes read to the same end-of-combat ability: "At end of combat,
/// if ~ attacked or blocked this combat, remove a ... counter from it." and the older "Whenever ~
/// attacks or blocks, remove a ... counter from it at end of combat."
/// </summary>
internal static partial class ClockworkEndOfCombat
{
    [GeneratedRegex(@"\AAt end of combat, if (?<who>.+?) attacked or blocked this combat, remove an? (?<kind>[+-]\d+/[+-]\d+) counter from it\.\z", RegexOptions.CultureInvariant)]
    private static partial Regex EndOfCombatLine();

    [GeneratedRegex(@"\AWhenever (?<who>.+?) attacks or blocks, remove an? (?<kind>[+-]\d+/[+-]\d+) counter from it at end of combat\.\z", RegexOptions.CultureInvariant)]
    private static partial Regex AttacksOrBlocksLine();

    [GeneratedRegex(@"\A\{X\}, \{(?:T|tap)\}: Put up to X (?<kind>[+-]\d+/[+-]\d+) counters? on (?<who>.+?)\. This ability can't cause the total number of (?<kind2>[+-]\d+/[+-]\d+) counters on (?<who2>.+?) to be greater than (?<cap>a|an|one|two|three|four|five|six|seven|eight|nine|ten|\d+)\. Activate (?:this ability )?only during your upkeep\.\z", RegexOptions.CultureInvariant)]
    private static partial Regex ReloadLine();

    private static bool Names(string who, string cardName) =>
        who == cardName || who == "this creature" || who == "this permanent"
        || cardName.Contains(',') && who == cardName[..cardName.IndexOf(',')];

    private static string? KindOf(string cardName, string text)
    {
        foreach (var line in new[] { EndOfCombatLine(), AttacksOrBlocksLine() })
            if (line.Match(text.Trim()) is { Success: true } match && Names(match.Groups["who"].Value, cardName))
                return match.Groups["kind"].Value;
        return null;
    }

    internal static TriggeredAbility? Read(XmageCard card, string text, string id)
    {
        if (KindOf(card.Name, text) is not { } kind) return null;
        var name = text.Trim().StartsWith("At end of combat", StringComparison.Ordinal)
            ? "At end of combat" : $"Whenever {card.Name} attacks or blocks";
        return new TriggeredAbility(id, name, TriggerType.OnEndOfCombat, [], [],
            [new RemoveOneCounterFromSourceEffect(kind)], text.Trim(),
            [AttackedOrBlockedThisCombatCondition.Instance], needsOnBattlefield: true, step: "");
    }

    internal static bool Supports(CardDefinition definition, TriggeredAbility ability) =>
        ability is { Trigger: TriggerType.OnEndOfCombat, Costs.Count: 0, Targets.Count: 0, NeedsOnBattlefield: true,
            Step.Length: 0, Conditions: [AttackedOrBlockedThisCombatCondition],
            Effects: [RemoveOneCounterFromSourceEffect effect] }
        && KindOf(definition.Name, ability.Text) == effect.Kind;

    private static int CapOf(string word) => word switch
    {
        "a" or "an" or "one" => 1, "two" => 2, "three" => 3, "four" => 4, "five" => 5, "six" => 6,
        "seven" => 7, "eight" => 8, "nine" => 9, "ten" => 10,
        _ => int.TryParse(word, NumberStyles.None, CultureInfo.InvariantCulture, out var n) && n is > 0 and < 100 ? n : 0,
    };

    /// <summary>"{X}, {T}: Put up to X ... counters on ~. ... can't cause ... greater than N. Activate only during your upkeep."</summary>
    internal static ActivatedAbility? ReadReload(XmageCard card, string line)
    {
        if (ReloadLine().Match(line.Trim()) is not { Success: true } match) return null;
        var kind = match.Groups["kind"].Value;
        var cap = CapOf(match.Groups["cap"].Value);
        if (cap <= 0 || match.Groups["kind2"].Value != kind
            || !Names(match.Groups["who"].Value, card.Name) || !Names(match.Groups["who2"].Value, card.Name))
            return null;
        var effect = new ClockworkPutCountersEffect(kind, cap);
        return new ActivatedAbility($"{card.Id}:ability", effect.Describe(),
            [new XManaCost(1), new TapCost()], [], [effect], line.Trim(),
            activation: [new ActivationWindowCondition("during your upkeep")]);
    }
}

/// <summary>"It attacked or blocked this combat": the source is among this combat's declared attackers or blockers.</summary>
internal sealed class AttackedOrBlockedThisCombatCondition : IEventAwareCondition
{
    internal static readonly AttackedOrBlockedThisCombatCondition Instance = new();

    public bool IsMet(EffectContext context) =>
        context.State.Cards.TryGet(context.Resolution.Source) is { } card
        && (card.IsAttacking || card.BlockedBy.Count > 0);
    public string Describe() => "it attacked or blocked this combat";
    public bool IsMetFor(EffectContext context, IReadOnlyList<CardInstanceId> subjects) =>
        subjects.Contains(context.Resolution.Source);
}

/// <summary>Removes one counter of a kind from the source permanent (the clockwork's end-of-combat loss).</summary>
internal sealed class RemoveOneCounterFromSourceEffect(string kind) : EffectComponent
{
    internal string Kind { get; } = kind;
    public override string Id => "remove-one-counter-from-source:" + Kind;
    public override string Describe() => $"remove a {Kind} counter from this permanent";

    public override void Resolve(EffectContext context)
    {
        if (context.State.Cards.TryGet(context.Resolution.Source) is not { Zone.Kind: ZoneKind.Battlefield } source) return;
        if (source.CounterTotal(Kind) <= 0) return;
        context.Runtime.AddCounter(source.Id, Kind, -1);
        context.Log($"Removed a {Kind} counter from {MagicCardNames.Name(context, source)}.");
    }
}

/// <summary>"Put up to X counters on ~" capped so the total never exceeds the printed ceiling.</summary>
internal sealed class ClockworkPutCountersEffect(string kind, int cap) : EffectComponent
{
    internal string Kind { get; } = kind;
    internal int Cap { get; } = cap;
    public override string Id => $"clockwork-put-counters:{Kind}:{Cap.ToString(CultureInfo.InvariantCulture)}";
    public override string Describe() => $"put up to X {Kind} counters on this permanent (at most {Cap.ToString(CultureInfo.InvariantCulture)} in total)";

    public override void Resolve(EffectContext context)
    {
        if (context.State.Cards.TryGet(context.Resolution.Source) is not { Zone.Kind: ZoneKind.Battlefield } source) return;
        if (!XCostActivation.TryRead(context.Resolution.ChosenModes, out var x)) return;
        var room = Cap - source.CounterTotal(Kind);
        var amount = Math.Min(x, room);
        if (amount <= 0) return;
        context.Runtime.AddCounter(source.Id, Kind, amount);
    }
}

public sealed partial class MagicRules
{
    /// <summary>CR 511.2: the clockwork end-of-combat abilities trigger as the end of combat step begins,
    /// for each permanent that attacked or blocked in this combat.</summary>
    private void CollectClockworkEndOfCombatTriggers(MatchState state, MagicCombatContext combat, IEffectRuntime runtime)
    {
        var combatants = combat.Attackers.Concat(combat.BlockingCreatures ?? []).Distinct().ToArray();
        if (combatants.Length == 0) return;
        foreach (var pending in _triggers.Collect(state, runtime, TriggerType.OnEndOfCombat,
                     "the end of combat step", combatants,
                     (definition, ability) => ClockworkEndOfCombat.Supports(definition, ability)))
        {
            _waitingTriggers.Add(pending);
            runtime.Log($"{pending.Controller} has a waiting trigger: {pending.Ability.Name}");
        }
    }
}
