// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>
/// "Whenever a creature attacks, ...", "Whenever a creature you control attacks, ..." and "Whenever a creature you
/// control blocks, ...": the printed subject is an <see cref="AttackingSubjectCondition"/> and the body is the one the
/// spell reader already read. MagicRules collects both events with their event subjects, so the legacy shape is exact
/// once the printed sentence re-reads to the same trigger, condition and program.
/// </summary>
internal static class LegacyAttackSubjectTriggers
{
    // Subjects the condition can decide: "this creature" and "another creature" do not narrow to the source or exclude
    // its controller on this event, so they stay with the recipes that already own them.
    private static readonly HashSet<string> Subjects = new(StringComparer.Ordinal)
    {
        "a creature", "a creature you control", "a creature an opponent controls", "one or more creatures",
    };

    internal static bool Supports(CardDefinition definition, TriggeredAbility ability)
    {
        if (ability is not { Trigger: TriggerType.OnAttacks or TriggerType.OnBlocks, Costs.Count: 0, Targets.Count: 0,
                NeedsOnBattlefield: true, Step.Length: 0, Conditions: [AttackingSubjectCondition subject] }
            || !Subjects.Contains(subject.Subject)
            // The legacy shape is the spell reader's body; only a life change is performed unchanged on this path.
            || ability.Effects is not [ChangeLifeEffect]) return false;
        var card = new XmageCard { Name = definition.Name, Types = definition.Types, OracleText = definition.OracleText };
        return OracleInterpreter.ReadAttacksTrigger(card, ability.Text, 0) is { } again
            && again.Trigger == ability.Trigger
            && again.Conditions is [AttackingSubjectCondition expected] && expected.Subject == subject.Subject
            && again.Targets.Count == 0 && again.Costs.Count == 0
            && again.Effects.Count == ability.Effects.Count
            && again.Effects.Zip(ability.Effects).All(pair => pair.First.GetType() == pair.Second.GetType() && pair.First.Id == pair.Second.Id);
    }
}
