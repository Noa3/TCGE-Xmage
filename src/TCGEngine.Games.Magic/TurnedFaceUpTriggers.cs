// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>
/// "When ~ / this creature is turned face up, ..." with an exact or single-target body (CR 708.8): TriggerType.OnTurnedFaceUp,
/// collected by MagicRules.OnTurnedFaceUp for the permanent that was just turned face up.
/// </summary>
internal static class TurnedFaceUpTriggers
{
    private static IEnumerable<string> Heads(string name) =>
        new[] { name, "this creature", "this permanent" }.Select(subject => $"When {subject} is turned face up, ");

    internal static TriggeredAbility? Read(XmageCard card, string text, string id, Func<string, IReadOnlyList<IEffect>?> body)
    {
        foreach (var head in Heads(card.Name))
            if (text.StartsWith(head, StringComparison.Ordinal) && body(text[head.Length..]) is { } effects)
                return new TriggeredAbility(id, head.TrimEnd(' ', ','), TriggerType.OnTurnedFaceUp, [], [], effects, text,
                    [new TurnedFaceUpAsItselfCondition()], needsOnBattlefield: true, step: "");
        return null;
    }

    internal static bool Supports(CardDefinition definition, TriggeredAbility ability) =>
        ability is { Trigger: TriggerType.OnTurnedFaceUp, Costs.Count: 0, NeedsOnBattlefield: true, Step.Length: 0,
            Conditions: [TurnedFaceUpAsItselfCondition] }
        && Heads(definition.Name).FirstOrDefault(head => ability.Text.StartsWith(head, StringComparison.Ordinal)) is { } head
        && (ability.Targets.Count == 0 && ExactTriggerBody.Matches(ability.Text[head.Length..], definition.Name, ability.Effects)
                && !ExactTriggerBody.HasUnanswerableScry(ability.Effects)
            || ability.Targets.Count > 0 && TargetedTriggerBody.Supports(definition, ability));
}

/// <summary>The permanent turned face up is this ability's source.</summary>
public sealed class TurnedFaceUpAsItselfCondition : IEventAwareCondition
{
    public bool IsMetFor(EffectContext context, IReadOnlyList<CardInstanceId> subjects) => subjects.Contains(context.Resolution.Source);
    public bool IsMet(EffectContext context) => false;
    public string Describe() => "this permanent was turned face up";
}

public sealed partial class MagicRules
{
    private void OnTurnedFaceUp(MatchState state, CardInstanceId card, IEffectRuntime runtime)
    {
        if (state.Cards.TryGet(card) is not { Zone.Kind: ZoneKind.Battlefield, IsFaceDown: false }) return;
        foreach (var pending in _triggers.Collect(state, runtime, TriggerType.OnTurnedFaceUp, "A permanent was turned face up.", [card],
                     TurnedFaceUpTriggers.Supports).Where(pending => pending.Source == card))
        {
            _waitingTriggers.Add(pending);
            runtime.Log($"{pending.Controller} has a waiting trigger: {pending.Ability.Name}");
        }
    }
}
