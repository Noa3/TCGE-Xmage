// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>
/// "Whenever this creature deals combat damage to a player, draw a card." (Scroll Thief, Stealer of Secrets, Soulknife Spy ...) and the
/// "deals damage to an opponent" wording of Thieving Magpie and Thieving Otter. The creature is the whole subject; every other subject
/// ("a Merfolk you control", "an artifact creature you control") and every other body stays unsupported.
/// </summary>
internal static class OwnCombatDrawRecipe
{
    private static bool TextMatches(string name, string text) =>
        text.Trim() is var sentence
        && (sentence == $"Whenever {name} deals combat damage to a player, draw a card."
            || sentence == $"Whenever {name} deals damage to an opponent, draw a card.");

    internal static bool IsTrigger(ICardAbility ability) => ability is TriggeredAbility
    {
        Trigger: TriggerType.OnCombatDamageDealt, Costs.Count: 0, Targets.Count: 0, NeedsOnBattlefield: true, Step.Length: 0,
        Effects.Count: > 0,
    } trigger && trigger.Text.StartsWith("Whenever ", StringComparison.Ordinal)
        && (trigger.Effects is [DrawCardsEffect { Value: StaticValue { Value: 1 }, Who: null }] || BodyOf(trigger.Text) is not null);

    // "Whenever NAME deals combat damage to a player, <exact body>." Only combat damage is collected here, so "deals damage
    // to an opponent" (any damage) is not this event.
    private static string? BodyOf(string text) => ExactTriggerBody.BodyAfter(text, " deals combat damage to a player, ");

    internal static bool Supports(CardDefinition definition, TriggeredAbility ability) =>
        IsTrigger(ability) && ability.Conditions.Count == 0
        && (TextMatches(definition.Name, ability.Text) && ability.Effects is [DrawCardsEffect]
            || HeadMatches(definition.Name, ability.Text) && BodyOf(ability.Text) is { } body
               && ExactTriggerBody.Matches(body, definition.Name, ability.Effects));

    private static bool HeadMatches(string name, string text) =>
        text.StartsWith($"Whenever {name} deals combat damage to a player, ", StringComparison.Ordinal)
        // A legendary creature's short name ("Garza Zol" for "Garza Zol, Plague Queen").
        || name.Contains(',') && text.StartsWith($"Whenever {name[..name.IndexOf(',')]} deals combat damage to a player, ", StringComparison.Ordinal)
        || text.StartsWith("Whenever this creature deals combat damage to a player, ", StringComparison.Ordinal);
}
