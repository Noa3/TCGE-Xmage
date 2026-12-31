// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using System.Globalization;
using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>
/// "When Disciple of Bolas enters the battlefield, sacrifice another
/// creature. You gain X life and draw X cards, where X is that creature's
/// power." (Disciple of Bolas): the controller chooses another creature they
/// control as the trigger resolves; its power (read before the sacrifice)
/// is both the life gained and the cards drawn.
/// </summary>
internal static class DiscipleOfBolasTriggers
{
    internal static string TextFor(string name) =>
        $"When {name} enters the battlefield, sacrifice another creature. You gain X life and draw X cards, where X is that creature's power.";

    private static string ShortTextFor(string name) =>
        $"When this creature enters, sacrifice another creature. You gain X life and draw X cards, where X is that creature's power.";

    internal static TriggeredAbility? Read(XmageCard card, string text, int index) =>
        text.Trim() == TextFor(card.Name) || text.Trim() == ShortTextFor(card.Name)
            ? new TriggeredAbility($"{card.Id}:event{index}", $"{card.Name} enters", TriggerType.OnEnterBattlefield,
                [], [], [new DiscipleSacrificeChoiceEffect()], text.Trim(), [])
            : null;

    internal static bool Supports(CardDefinition definition, TriggeredAbility ability) =>
        ability is { Trigger: TriggerType.OnEnterBattlefield, Costs.Count: 0, Targets.Count: 0, Conditions.Count: 0,
            NeedsOnBattlefield: true, Step.Length: 0, Effects: [DiscipleSacrificeChoiceEffect] }
        && (ability.Text == TextFor(definition.Name) || ability.Text == ShortTextFor(definition.Name));
}

internal sealed class DiscipleSacrificeChoiceEffect : ResolutionChoiceEffect
{
    public override string Id => "disciple-of-bolas:sacrifice-another";
    public override string Describe() =>
        "sacrifice another creature; gain X life and draw X cards, where X is that creature's power";

    internal override string Prompt(MatchState state, PlayerId controller) =>
        "Sacrifice another creature.";

    internal override DecisionOption[] Options(MatchState state, PlayerId controller, CardInstanceId source) =>
        state.Battlefields
            .Where(card => card.Controller == controller && card.Id != source
                && MagicRules.HasCurrentType(state, card.Id, MagicCardTypes.Creature))
            .OrderBy(card => card.Id.Value)
            .Select(card => new DecisionOption(card.Id.Value.ToString(CultureInfo.InvariantCulture),
                state.Cards.GetDefinition(card.Id).Name, card.Id)).ToArray();

    internal override void Apply(MatchState state, IEffectRuntime runtime, PlayerId controller, IReadOnlyList<string> selected)
    {
        if (selected.Count == 0
            || !long.TryParse(selected[0], NumberStyles.None, CultureInfo.InvariantCulture, out var value)) return;
        var victim = new CardInstanceId(value);
        if (state.Cards.TryGet(victim) is not { Zone.Kind: ZoneKind.Battlefield } card) return;
        var power = Math.Max(0, MagicRules.PowerOf(state, card));
        runtime.SacrificePermanentsTogether([victim]);
        if (power > 0)
        {
            runtime.GainLife(controller, power);
            runtime.DrawCard(controller, power);
        }
        runtime.Log(FormattableString.Invariant($"{controller} sacrifices {state.Cards.GetDefinition(victim).Name}, gains {power} life and draws {power} card(s)."));
    }
}
