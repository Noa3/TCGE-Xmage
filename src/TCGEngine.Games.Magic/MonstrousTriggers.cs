// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>
/// "When ~ / this creature becomes monstrous, ..." with an exact or single-target body (CR 701.37b): TriggerType.OnBecameMonstrous.
/// GrowSourceEffect marks the permanent as it becomes monstrous; MagicRules collects the trigger before the next priority.
/// </summary>
internal static class MonstrousTriggers
{
    internal const string PendingTag = "magic.became-monstrous";

    private static IEnumerable<string> Heads(string name) =>
        new[] { name, "this creature" }.Concat(name.Contains(',') ? [name[..name.IndexOf(',')]] : [])
            .Select(subject => $"When {subject} becomes monstrous, ");

    internal static TriggeredAbility? Read(XmageCard card, string text, string id, Func<string, IReadOnlyList<IEffect>?> body)
    {
        foreach (var head in Heads(card.Name))
            if (text.StartsWith(head, StringComparison.Ordinal) && body(text[head.Length..]) is { } effects)
                return new TriggeredAbility(id, head.TrimEnd(' ', ','), TriggerType.OnBecameMonstrous, [], [], effects, text,
                    [new BecameMonstrousAsItselfCondition()], needsOnBattlefield: true, step: "");
        return null;
    }

    internal static bool Supports(CardDefinition definition, TriggeredAbility ability) =>
        ability is { Trigger: TriggerType.OnBecameMonstrous, Costs.Count: 0, NeedsOnBattlefield: true, Step.Length: 0,
            Conditions: [BecameMonstrousAsItselfCondition] }
        && Heads(definition.Name).FirstOrDefault(head => ability.Text.StartsWith(head, StringComparison.Ordinal)) is { } head
        && (ability.Targets.Count == 0 && ExactTriggerBody.Matches(ability.Text[head.Length..], definition.Name, ability.Effects)
                && !ExactTriggerBody.HasUnanswerableScry(ability.Effects)
            || ability.Targets.Count > 0 && TargetedTriggerBody.Supports(definition, ability));
}

/// <summary>The permanent that became monstrous is this ability's source.</summary>
public sealed class BecameMonstrousAsItselfCondition : IEventAwareCondition
{
    public bool IsMetFor(EffectContext context, IReadOnlyList<CardInstanceId> subjects) => subjects.Contains(context.Resolution.Source);
    public bool IsMet(EffectContext context) => false;
    public string Describe() => "this permanent became monstrous";
}

public sealed partial class MagicRules
{
    private void CollectMonstrousTriggers(MatchState state, IEffectRuntime runtime)
    {
        foreach (var card in state.Battlefields.Where(card => card.Tags.Contains(MonstrousTriggers.PendingTag)).ToArray())
        {
            card.Tags.Remove(MonstrousTriggers.PendingTag);
            if (card.IsFaceDown) continue;
            foreach (var pending in _triggers.Collect(state, runtime, TriggerType.OnBecameMonstrous, "A permanent became monstrous.", [card.Id],
                         MonstrousTriggers.Supports).Where(pending => pending.Source == card.Id))
            {
                _waitingTriggers.Add(pending);
                runtime.Log($"{pending.Controller} has a waiting trigger: {pending.Ability.Name}");
            }
        }
    }
}
