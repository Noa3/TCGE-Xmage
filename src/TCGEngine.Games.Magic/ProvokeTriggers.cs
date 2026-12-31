// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using System.Text.RegularExpressions;
using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>
/// Provoke (CR 702.42): "When this attacks, you may have target creature defending
/// player controls untap and block it if able." One self-attack trigger with an
/// optional target (choosing none is the "may" declined); the untap and the
/// must-block mark reuse <see cref="UntapTargetEffect"/> and
/// <see cref="MustBlockAttackerEffect"/>.
/// </summary>
internal static partial class ProvokeTriggers
{
    [GeneratedRegex(@"\AProvoke(?:\s*(?:<i>)?\(When this attacks, you may have target creature defending player controls untap and block it if able\.\)(?:</i>)?)?\z", RegexOptions.CultureInvariant)]
    private static partial Regex Line();

    internal const string Subject = "creature defending player controls";

    internal static TriggeredAbility? Read(XmageCard card, string text, int index)
    {
        if (Line().Match(text.Trim()) is not { Success: true }
            || !card.Types.Contains(MagicCardTypes.Creature, StringComparer.OrdinalIgnoreCase))
            return null;
        return new TriggeredAbility($"{card.Id}:event{index}", "Provoke", TriggerType.OnAttacks, [],
            [new EntryPermanentTargetSpec(Subject, upToOne: true)],
            [new UntapTargetEffect(), new MustBlockAttackerEffect()], text.Trim(),
            [new BattleCryRecipe.SelfDeclaredAttackCondition()], needsOnBattlefield: true, step: "");
    }

    internal static bool Supports(CardDefinition definition, TriggeredAbility ability) =>
        ability is { Name: "Provoke", Trigger: TriggerType.OnAttacks, Costs.Count: 0, NeedsOnBattlefield: true, Step.Length: 0,
            Effects: [UntapTargetEffect, MustBlockAttackerEffect],
            Conditions: [BattleCryRecipe.SelfDeclaredAttackCondition],
            Targets: [EntryPermanentTargetSpec { UpToOne: true } target] }
        && target.Subject == Subject && Line().IsMatch(ability.Text)
        && TriggerOncePerTurn.IsPrinted(definition.OracleText, ability.Text);
}
