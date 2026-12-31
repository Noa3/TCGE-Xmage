// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using System.Globalization;
using System.Text.RegularExpressions;
using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>
/// Saddle N (CR 702.171): "As you declare attackers, you may tap any number of other creatures you
/// control with total power N or greater. If you do, this creature becomes saddled until end of
/// turn." The taps are recorded on the declaration (<see cref="DeclareAttackersAction.SaddleTaps"/>)
/// and the saddled status is a turn-bound mark on the Mount, with one rider mark per creature that
/// saddled it this turn. Pilot-style bonuses ("saddles Mounts ... as though its power were N
/// greater", Crew.BonusOf) count toward the total.
/// </summary>
internal static partial class Saddle
{
    internal const string Kind = "magic.saddled";
    internal const string RiderPrefix = "magic.saddled-by:";

    [GeneratedRegex(@"\ASaddle (?<n>\d{1,2})(?:\s*(?:<i>)?\([^()]*\)(?:</i>)?)?\z", RegexOptions.CultureInvariant)]
    private static partial Regex Line();

    internal static bool IsLine(string line) => Line().IsMatch(line.Trim());

    /// <summary>The total power needed to saddle this permanent now: printed Saddle, else a granted one (Jandor).</summary>
    internal static int? RequirementOf(MatchState state, CardInstanceId id) =>
        RequirementOf(state.Cards.GetDefinition(id)) ?? JandorMountGrant.GrantedRequirement(state, id);

    /// <summary>The total power needed to saddle this permanent, from its printed Saddle line.</summary>
    internal static int? RequirementOf(CardDefinition definition)
    {
        if (!definition.OracleText.Contains("Saddle ", StringComparison.Ordinal)) return null;
        foreach (var field in definition.OracleText.Split('$'))
            if (Line().Match(field.Trim()) is { Success: true } match
                && int.TryParse(match.Groups["n"].Value, NumberStyles.None, CultureInfo.InvariantCulture, out var n))
                return n;
        return null;
    }

    internal static bool IsSaddled(MatchState state, CardInstanceId id) =>
        state.Cards.TryGet(id) is { Zone.Kind: ZoneKind.Battlefield, IsFaceDown: false } card
        && card.HasTurnBound(Kind);

    /// <summary>The creatures that saddled this Mount this turn, as recorded at declaration.</summary>
    internal static IReadOnlyList<CardInstanceId> SaddledBy(MatchState state, CardInstanceId id)
    {
        if (state.Cards.TryGet(id) is not { } card) return [];
        var riders = new List<CardInstanceId>();
        foreach (var effect in card.TurnBound)
            if (effect.Kind.StartsWith(RiderPrefix, StringComparison.Ordinal)
                && long.TryParse(effect.Kind.AsSpan(RiderPrefix.Length), NumberStyles.None, CultureInfo.InvariantCulture, out var value))
                riders.Add(new CardInstanceId(value));
        return riders;
    }

    /// <summary>Marks the Mount saddled until end of turn and records who saddled it.</summary>
    internal static void MarkSaddled(MatchState state, IEffectRuntime runtime, CardInstanceId mount, IReadOnlyList<CardInstanceId> riders)
    {
        if (state.Cards.TryGet(mount) is not { } card) return;
        var mark = new TurnBoundEffect(Kind, null, state.TurnNumber);
        if (!card.TurnBound.Contains(mark)) card.TurnBound.Add(mark);
        foreach (var rider in riders)
        {
            var riderMark = new TurnBoundEffect(RiderPrefix + rider.Value.ToString(CultureInfo.InvariantCulture), null, state.TurnNumber);
            if (!card.TurnBound.Contains(riderMark)) card.TurnBound.Add(riderMark);
        }
        runtime.Log(FormattableString.Invariant($"{state.Cards.GetDefinition(mount).Name} becomes saddled."));
    }

    /// <summary>Whether this permanent may be tapped to saddle: an untapped creature the declaring player controls, not an attacker.</summary>
    internal static bool CanSaddleWith(MatchState state, PlayerId payer, CardInstanceId mount, IReadOnlyList<CardInstanceId> attackers, CardInstanceId id) =>
        id != mount && !attackers.Contains(id)
        && state.Cards.TryGet(id) is { Zone.Kind: ZoneKind.Battlefield, IsTapped: false } card
        && card.Controller == payer && MagicRules.HasCurrentType(state, id, MagicCardTypes.Creature);

    /// <summary>Validates the declaration's saddle taps, or null when they are legal.</summary>
    internal static string? Error(MatchState state, DeclareAttackersAction attack)
    {
        if (attack.SaddleTaps is not { Count: > 0 } taps) return null;
        var mounts = new HashSet<CardInstanceId>();
        var tappers = new HashSet<CardInstanceId>();
        foreach (var tap in taps)
        {
            if (!mounts.Add(tap.Mount))
                return "A creature can only be saddled once in a declaration.";
            if (!attack.Attackers.Contains(tap.Mount))
                return "Only a declaring attacker can be saddled.";
            if (state.Cards.TryGet(tap.Mount) is not { } mount) return $"Unknown card {tap.Mount}.";
            if (RequirementOf(state, tap.Mount) is not { } required)
                return $"{state.Cards.GetDefinition(tap.Mount).Name} does not have saddle.";
            var total = 0;
            foreach (var id in tap.Tapped)
            {
                if (!tappers.Add(id))
                    return "A creature can only be tapped to saddle once.";
                if (!CanSaddleWith(state, attack.Player, tap.Mount, attack.Attackers, id))
                    return $"{state.Cards.GetDefinition(id).Name} cannot saddle {state.Cards.GetDefinition(tap.Mount).Name}.";
                total += Crew.CrewPower(state, state.Cards.Get(id));
            }
            if (total < required)
                return $"Saddling {state.Cards.GetDefinition(tap.Mount).Name} needs total power {required}, got {total}.";
            _ = mount;
        }
        return null;
    }

    /// <summary>Minimal tapper subsets meeting the Mount's requirement (no proper subset qualifies).</summary>
    internal static IEnumerable<IReadOnlyList<CardInstanceId>> TapSubsets(MatchState state, PlayerId payer, CardInstanceId mount)
    {
        if (RequirementOf(state, mount) is not { } required) yield break;
        var eligible = state.Battlefields
            .Where(card => CanSaddleWith(state, payer, mount, [mount], card.Id) && Crew.CrewPower(state, card) > 0)
            .OrderBy(card => card.Id.Value)
            .Select(card => (Id: card.Id, Power: Crew.CrewPower(state, card)))
            .ToArray();
        var current = new List<CardInstanceId>();
        IEnumerable<IReadOnlyList<CardInstanceId>> Search(int from, int total)
        {
            if (total >= required)
            {
                yield return [.. current];
                yield break;
            }
            if (current.Count >= 6) yield break;
            for (var i = from; i < eligible.Length; i++)
            {
                current.Add(eligible[i].Id);
                foreach (var subset in Search(i + 1, total + eligible[i].Power))
                    yield return subset;
                current.RemoveAt(current.Count - 1);
            }
        }
        foreach (var subset in Search(0, 0)) yield return subset;
    }

    /// <summary>A saddled self-attack trigger ("Whenever ~ attacks while saddled, ..."), exactly as re-read.</summary>
    internal static bool Supports(CardDefinition definition, TriggeredAbility ability)
    {
        var conds = ability.Conditions.Count > 0 && ability.Conditions[0] is LevelBandCondition
            ? ability.Conditions.Skip(1).ToArray() : ability.Conditions;
        // "Whenever ~ becomes saddled (for the first time each turn), ...": collected at the marking.
        if (ability is { Trigger: TriggerType.OnSaddled, Costs.Count: 0, Targets.Count: 0, NeedsOnBattlefield: true, Step.Length: 0 }
            && conds is [SaddledItselfCondition])
        {
            var becomesHeads = BecomesHeads(definition.Name);
            var becomesHead = becomesHeads.FirstOrDefault(h => ability.Text.StartsWith(h, StringComparison.Ordinal));
            return becomesHead is not null
                && ExactTriggerBody.Matches(ability.Text[becomesHead.Length..], definition.Name, ability.Effects)
                && !ExactTriggerBody.HasUnanswerableScry(ability.Effects);
        }
        if (ability is not { Trigger: TriggerType.OnAttacks, Costs.Count: 0, NeedsOnBattlefield: true, Step.Length: 0 }) return false;
        var heads = SaddledHeads(definition.Name);
        var head = heads.FirstOrDefault(h => ability.Text.StartsWith(h, StringComparison.Ordinal));
        if (head is null) return false;
        if (ability.Targets.Count > 0)
            return conds is [SaddledAttackerCondition] && TargetedTriggerBody.Supports(definition, ability);
        return conds is [SaddledAttackerCondition]
            && ExactTriggerBody.Matches(ability.Text[head.Length..], definition.Name, ability.Effects)
            && !ExactTriggerBody.HasUnanswerableScry(ability.Effects);
    }

    internal static string[] BecomesHeads(string name)
    {
        var subjects = name.Contains(',')
            ? new[] { name, name[..name.IndexOf(',')], "this creature" }
            : new[] { name, "this creature" };
        return [.. subjects.SelectMany(subject => new[]
        {
            $"Whenever {subject} becomes saddled, ",
            $"Whenever {subject} becomes saddled for the first time each turn, ",
        })];
    }

    internal static string[] SaddledHeads(string name) =>
        name.Contains(',')
            ? [$"Whenever {name} attacks while saddled, ", $"Whenever {name[..name.IndexOf(',')]} attacks while saddled, ", "Whenever this creature attacks while saddled, "]
            : [$"Whenever {name} attacks while saddled, ", "Whenever this creature attacks while saddled, "];
}

/// <summary>"Whenever ~ becomes saddled": the saddled Mount is this trigger's source.</summary>
internal sealed class SaddledItselfCondition : IEventAwareCondition
{
    public bool IsMet(EffectContext context) => false;
    public string Describe() => "this creature became saddled";
    public bool IsMetFor(EffectContext context, IReadOnlyList<CardInstanceId> subjects) =>
        subjects is [var mount] && mount == context.Resolution.Source && Saddle.IsSaddled(context.State, mount);
}

/// <summary>"Whenever this creature attacks while saddled": the source is among the declared attackers and saddled.</summary>
internal sealed class SaddledAttackerCondition : IEventAwareCondition
{
    public bool IsMet(EffectContext context) => false;
    public string Describe() => "this creature attacks while saddled";
    public bool IsMetFor(EffectContext context, IReadOnlyList<CardInstanceId> attackers) =>
        attackers.Contains(context.Resolution.Source) && Saddle.IsSaddled(context.State, context.Resolution.Source);
}

public sealed partial class MagicRules
{
    /// <summary>"Whenever ~ becomes saddled" triggers for a Mount that just gained the saddled status.</summary>
    private void CollectSaddledTriggers(MatchState state, IEffectRuntime runtime, CardInstanceId mount)
    {
        if (state.Cards.TryGet(mount) is not { } card) return;
        foreach (var pending in _triggers.Collect(state, runtime, TriggerType.OnSaddled,
                     $"{state.Cards.GetDefinition(mount).Name} became saddled", [mount],
                     (definition, ability) => Saddle.Supports(definition, ability), controller: card.Controller))
        {
            _waitingTriggers.Add(pending);
            runtime.Log($"{pending.Controller} has a waiting trigger: {pending.Ability.Name}");
        }
    }
}

/// <summary>"Whenever a saddled creature you control attacks": some declared attacker of the controller is saddled.</summary>
internal sealed class SaddledCreatureAttackCondition : IEventAwareCondition
{
    public bool IsMet(EffectContext context) => false;
    public string Describe() => "a saddled creature you control attacks";
    public bool IsMetFor(EffectContext context, IReadOnlyList<CardInstanceId> attackers) =>
        attackers.Any(id => context.State.Cards.TryGet(id) is { } card && card.Controller == context.Controller
            && Saddle.IsSaddled(context.State, id));
}
