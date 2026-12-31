// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using System.Globalization;
using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>
/// "When Sandstone Oracle enters the battlefield, choose an opponent. If that
/// player has more cards in hand than you, draw cards equal to the
/// difference." (Sandstone Oracle): the opponent is chosen as the trigger
/// resolves; the draw is the follow-up reading both hand sizes then.
/// </summary>
internal static class SandstoneOracleTriggers
{
    internal static string TextFor(string name) =>
        $"When {name} enters the battlefield, choose an opponent. If that player has more cards in hand than you, draw cards equal to the difference.";

    internal static TriggeredAbility? Read(XmageCard card, string text, int index) =>
        text.Trim() == TextFor(card.Name)
            ? new TriggeredAbility($"{card.Id}:event{index}", $"{card.Name} enters", TriggerType.OnEnterBattlefield,
                [], [], [new SandstoneChoiceEffect()], text.Trim(), [])
            : null;

    internal static bool Supports(CardDefinition definition, TriggeredAbility ability) =>
        ability is { Trigger: TriggerType.OnEnterBattlefield, Costs.Count: 0, Targets.Count: 0, Conditions.Count: 0,
            NeedsOnBattlefield: true, Step.Length: 0, Effects: [SandstoneChoiceEffect] }
        && ability.Text == TextFor(definition.Name);
}

internal sealed class SandstoneChoiceEffect : ResolutionChoiceEffect
{
    public override string Id => "sandstone-oracle:choose-opponent";
    public override string Describe() => "choose an opponent; draw cards equal to the hand-size difference";

    internal override string Prompt(MatchState state, PlayerId controller) => "Choose an opponent.";

    internal override DecisionOption[] Options(MatchState state, PlayerId controller, CardInstanceId source) =>
        state.Players
            .Where(player => player.Id != controller && !player.HasLost)
            .Select(player => new DecisionOption(
                FormattableString.Invariant($"player:{player.Id.Value}"), player.DisplayName)).ToArray();

    internal override IReadOnlyList<IEffect> FollowUp(IReadOnlyList<string> selected) =>
        selected.Count == 0 ? [] : [new SandstoneDrawEffect(selected[0])];

    internal override void Apply(MatchState state, IEffectRuntime runtime, PlayerId controller, IReadOnlyList<string> selected) { }
}

/// <summary>Draws the hand-size difference against the chosen opponent (the choice's follow-up).</summary>
internal sealed class SandstoneDrawEffect(string selected) : EffectComponent
{
    internal string Selected { get; } = selected;

    public override string Id => $"sandstone-oracle:draw-difference:{Selected}";
    public override string Describe() => "draw cards equal to the hand-size difference";

    public override void Resolve(EffectContext context)
    {
        if (!Selected.StartsWith("player:", StringComparison.Ordinal)
            || !int.TryParse(Selected["player:".Length..], NumberStyles.None, CultureInfo.InvariantCulture, out var value)) return;
        var opponent = new PlayerId(value);
        if (!context.State.TryGetPlayer(opponent, out var chosen) || chosen.HasLost) return;
        var theirs = context.State.Zone(ZoneId.Of(ZoneKind.Hand, opponent)).Order.Count;
        var mine = context.State.Zone(ZoneId.Of(ZoneKind.Hand, context.Controller)).Order.Count;
        var difference = theirs - mine;
        if (difference <= 0)
        {
            context.Log(FormattableString.Invariant($"{chosen.DisplayName} does not have more cards in hand; no draw."));
            return;
        }
        context.Runtime.DrawCard(context.Controller, difference);
        context.Log(FormattableString.Invariant($"{chosen.DisplayName} has {theirs} cards in hand to your {mine}; drawing {difference}."));
    }
}
