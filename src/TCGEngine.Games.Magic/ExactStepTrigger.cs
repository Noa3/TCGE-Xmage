// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>
/// "At the beginning of your upkeep, &lt;exact body&gt;." and the end-step and each-player forms of it. Collected by
/// MagicRules.CollectStepTriggers, which keeps "your" to its controller's own turn. The body is the strict clause list of
/// <see cref="ExactTriggerBody"/>; every clause it knows names the controller or each player/opponent, never the player
/// whose step it is, so the same body is right in "your" and in "each player's" steps.
/// </summary>
internal static class ExactStepTrigger
{
    private static readonly (string Prefix, TriggerType Trigger, string Phase)[] Heads =
    [
        ("At the beginning of your upkeep, ", TriggerType.OnTurnStart, nameof(MagicPhase.Upkeep)),
        // This catalogue prints Scrounging Bandar's upkeep head with "you" for "your".
        ("At the beginning of you upkeep, ", TriggerType.OnTurnStart, nameof(MagicPhase.Upkeep)),
        ("At the beginning of each player's upkeep, ", TriggerType.OnTurnStart, nameof(MagicPhase.Upkeep)),
        // Only on the opponents' turns (MagicRules.CollectStepTriggers); "that player" is the player whose step it is.
        ("At the beginning of each opponent's upkeep, ", TriggerType.OnTurnStart, nameof(MagicPhase.Upkeep)),
        ("At the beginning of each opponent's end step, ", TriggerType.OnTurnEnd, nameof(MagicPhase.End)),
        ("At the beginning of the upkeep, ", TriggerType.OnTurnStart, nameof(MagicPhase.Upkeep)),
        ("At the beginning of your end step, ", TriggerType.OnTurnEnd, nameof(MagicPhase.End)),
        ("At the beginning of each player's end step, ", TriggerType.OnTurnEnd, nameof(MagicPhase.End)),
        ("At the beginning of the end step, ", TriggerType.OnTurnEnd, nameof(MagicPhase.End)),
        ("At the beginning of each upkeep, ", TriggerType.OnTurnStart, nameof(MagicPhase.Upkeep)),
        ("At the beginning of each end step, ", TriggerType.OnTurnEnd, nameof(MagicPhase.End)),
        // CR 507.1: the beginning-of-combat step; "on your turn" keeps it to the controller's own turn.
        ("At the beginning of combat on your turn, ", TriggerType.OnCombatDamageDealt, nameof(MagicPhase.Combat)),
        // The two main phases, by their older and current names (CollectStepTriggers keeps "your" to the controller's turn).
        ("At the beginning of your precombat main phase, ", TriggerType.OnTurnEnd, nameof(MagicPhase.PrecombatMain)),
        ("At the beginning of your first main phase, ", TriggerType.OnTurnEnd, nameof(MagicPhase.PrecombatMain)),
        ("At the beginning of your postcombat main phase, ", TriggerType.OnTurnEnd, nameof(MagicPhase.PostcombatMain)),
        ("At the beginning of each of your postcombat main phases, ", TriggerType.OnTurnEnd, nameof(MagicPhase.PostcombatMain)),
        ("At the beginning of your second main phase, ", TriggerType.OnTurnEnd, nameof(MagicPhase.PostcombatMain)),
        ("At the beginning of each combat, ", TriggerType.OnCombatDamageDealt, nameof(MagicPhase.Combat)),
        // CR 504: the draw step (after the turn-based draw); "that player" is the player whose draw step it is.
        ("At the beginning of your draw step, ", TriggerType.OnTurnEnd, nameof(MagicPhase.Draw)),
        ("At the beginning of each player's draw step, ", TriggerType.OnTurnEnd, nameof(MagicPhase.Draw)),
        ("At the beginning of each opponent's draw step, ", TriggerType.OnTurnEnd, nameof(MagicPhase.Draw)),
    ];

    /// <summary>"At the beginning of your upkeep", "at the beginning of each of your postcombat main phases": only on its controller's own turn.</summary>
    internal static bool NamesYourStep(string text) =>
        text.StartsWith("At the beginning of your ", StringComparison.OrdinalIgnoreCase)
        || text.StartsWith("At the beginning of each of your ", StringComparison.OrdinalIgnoreCase);

    internal static (string Header, TriggerType Trigger, string Phase)? Head(string text)
    {
        foreach (var (prefix, trigger, phase) in Heads)
            if (text.StartsWith(prefix, StringComparison.Ordinal)
                && OracleInterpreter.StepTriggerOf(text) is { } read && read.Trigger == trigger && read.Phase == phase)
                return (prefix, trigger, phase);
        return null;
    }

    internal static bool Supports(CardDefinition definition, TriggeredAbility ability)
    {
        var text = ability.Text.StartsWith("Max speed -- ", StringComparison.Ordinal) ? ability.Text["Max speed -- ".Length..]
            : ability.Text.StartsWith("Max speed — ", StringComparison.Ordinal) ? ability.Text["Max speed — ".Length..] : ability.Text;
        return ability is { Targets.Count: 0, Costs.Count: 0, NeedsOnBattlefield: true }
            && (ability.Conditions.Count == 0 || ability.Conditions is [MaxSpeedCondition])
            && Head(text) is { } head && head.Trigger == ability.Trigger && head.Phase == ability.Step
            && ExactTriggerBody.Matches(text[head.Header.Length..], definition.Name, ability.Effects);
    }
}
