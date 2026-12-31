// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

public static partial class OracleInterpreter
{
    /// <summary>
    /// "When ~ enters the battlefield, if it was kicked, &lt;body&gt;": the ordinary entry trigger of the same head and body with
    /// the intervening condition <see cref="KickedCondition"/> (CR 603.4). Untargeted bodies only.
    /// </summary>
    internal static TriggeredAbility? ReadKickedEntryTrigger(XmageCard card, string line, int index)
    {
        if (Kicker.EntryTriggerTwinText(line) is not { } twin) return null;
        if ((ExactCompoundBody(card, ReadTrigger(card, twin, index)) ?? ExactTriggerFallback.Read(card, twin, index))
            is not TriggeredAbility { Trigger: TriggerType.OnEnterBattlefield, Targets.Count: 0 } shape) return null;
        return new TriggeredAbility(shape.Id, shape.Name, shape.Trigger, shape.Costs, [], shape.Effects, line.Trim(),
            [.. shape.Conditions, new KickedCondition()], shape.NeedsOnBattlefield, shape.Step);
    }

    internal static bool SupportsKickedEntryTrigger(CardDefinition definition, TriggeredAbility ability)
    {
        if (ability is not { Trigger: TriggerType.OnEnterBattlefield, Targets.Count: 0 } || ability.Conditions.Count == 0
            || ability.Conditions[^1] is not KickedCondition || ability.Conditions.Take(ability.Conditions.Count - 1).Any(c => c is KickedCondition)
            || Kicker.EntryTriggerTwinText(ability.Text) is not { } twin
            || !TriggerOncePerTurn.IsPrinted(definition.OracleText, ability.Text)) return false;
        var plain = new TriggeredAbility(ability.Id, ability.Name, ability.Trigger, ability.Costs, ability.Targets, ability.Effects, twin,
            ability.Conditions.Take(ability.Conditions.Count - 1).ToArray(), ability.NeedsOnBattlefield, ability.Step);
        return MagicRules.SupportsAutomaticTrigger(definition, plain);
    }
}
