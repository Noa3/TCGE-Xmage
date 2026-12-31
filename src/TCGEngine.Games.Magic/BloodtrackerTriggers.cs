// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>
/// "When Bloodtracker leaves the battlefield, draw a card for each +1/+1
/// counter on it." (Bloodtracker): a self-departure trigger whose draw count
/// is the departing permanent's +1/+1 counter total, bound through the
/// counter-source machinery (last-known value recorded as it leaves).
/// </summary>
internal static class BloodtrackerTriggers
{
    internal const string Name = "Bloodtracker";
    internal const string Text =
        "When Bloodtracker leaves the battlefield, draw a card for each +1/+1 counter on it.";

    internal static TriggeredAbility? Read(XmageCard card, string text, int index) =>
        card.Name == Name && text.Trim() == Text
            ? new TriggeredAbility($"{card.Id}:event{index}", "Bloodtracker leaves", TriggerType.OnLeavesBattlefield,
                [], [], [new DrawCardsEffect(new DeathSourceCounterCount(MagicCounters.PlusOnePlusOne))],
                Text, [SelfDeparture.Condition], needsOnBattlefield: false, step: "")
            : null;

    internal static bool Supports(CardDefinition definition, TriggeredAbility ability) =>
        definition.Name == Name
        && ability is { Trigger: TriggerType.OnLeavesBattlefield, NeedsOnBattlefield: false, Costs.Count: 0, Targets.Count: 0,
            Step.Length: 0, Effects: [DrawCardsEffect { Value: DeathSourceCounterCount { Counter: MagicCounters.PlusOnePlusOne } }] }
        && ability.Text == Text
        && ability.Conditions.Count == 1 && ReferenceEquals(ability.Conditions[0], SelfDeparture.Condition);

    /// <summary>Non-null marker that this ability's amount binds from the departing source's counters.</summary>
    internal static string? DrawSource(ICardAbility? ability) =>
        ability is TriggeredAbility { Trigger: TriggerType.OnLeavesBattlefield, Text: Text,
            Effects: [DrawCardsEffect { Value: DeathSourceCounterCount { Counter: MagicCounters.PlusOnePlusOne } }] } trigger
            ? trigger.Id : null;
}
