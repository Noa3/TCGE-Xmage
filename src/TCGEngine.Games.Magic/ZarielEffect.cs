// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>
/// "At the end of the first combat phase on your turn, untap target creature you control.
/// After this phase, there is an additional combat phase." (Zariel, Archduke of Avernus's
/// emblem): collected manually at the first combat phase's end (the beginning of the
/// postcombat main phase while a combat context is still up), gated on the combats-this-turn
/// count the step collector keeps. The additional combat rides the ordinary pending-extra-combat
/// machinery (AdditionalCombatEffect), taken after this postcombat main phase.
/// </summary>
internal static class ZarielEmblemTriggers
{
    internal const string Text = "At the end of the first combat phase on your turn, untap target creature you control. After this phase, there is an additional combat phase.";
    internal const string Head = "At the end of the first combat phase on your turn, ";
    internal const string CombatsKey = "magic.combats-this-turn";

    internal static TriggeredAbility? Read(XmageCard card, string text, string id) =>
        text.Trim() == Text
            ? new TriggeredAbility(id, Head.TrimEnd(' ', ','), TriggerType.OnEndOfCombat, [],
                [new EntryPermanentTargetSpec("creature you control")],
                [new UntapTargetEffect(), new AdditionalCombatEffect()], text.Trim(), [],
                needsOnBattlefield: true, step: nameof(MagicPhase.PostcombatMain))
            : null;

    internal static bool Supports(CardDefinition definition, TriggeredAbility ability) => IsAbility(ability);

    /// <summary>The ability shape alone (placement's targeted-protocol recognition).</summary>
    internal static bool IsAbility(TriggeredAbility ability) =>
        ability is { Trigger: TriggerType.OnEndOfCombat, Costs.Count: 0, NeedsOnBattlefield: true,
            Step: nameof(MagicPhase.PostcombatMain), Conditions.Count: 0,
            Targets: [EntryPermanentTargetSpec], Effects: [UntapTargetEffect, AdditionalCombatEffect] }
        && ability.Text == Text;
}
