// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>Mandatory self-attack trigger for the exact instruction “untap target creature”.</summary>
internal static class AttackCreatureUntapTrigger
{
    private const string Suffix = ":attack-untap-creature";
    private const string Subject = "creature";

    internal static bool MatchesText(string name, string text) =>
        text == $"Whenever {name} attacks, untap target creature.";

    internal static TriggeredAbility Create(string id, string name, string text) =>
        new(id + Suffix, name + " — untap a creature", TriggerType.OnAttacks, [],
            [new EntryPermanentTargetSpec(Subject)], [new UntapTargetEffect()], text,
            [new BattleCryRecipe.SelfDeclaredAttackCondition()]);

    internal static string? Source(ICardAbility ability) => ability is TriggeredAbility { Trigger: TriggerType.OnAttacks }
        && ability.Id.EndsWith(Suffix, StringComparison.Ordinal) ? ability.Id[..^Suffix.Length] : null;

    internal static bool Matches(CardDefinition card, TriggeredAbility ability, string text) =>
        Source(ability) == card.Id && ability.Text == text && MatchesText(card.Name, text)
        && ability is { NeedsOnBattlefield: true, Step: "", Costs.Count: 0,
            Targets: [EntryPermanentTargetSpec { Subject: Subject } target],
            Effects: [UntapTargetEffect { Another: false }], Conditions: [BattleCryRecipe.SelfDeclaredAttackCondition] }
        && target.IsUnqualified;
}
