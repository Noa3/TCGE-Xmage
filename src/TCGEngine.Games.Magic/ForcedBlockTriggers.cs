// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using System.Globalization;
using System.Text.RegularExpressions;
using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>
/// "Whenever a creature you control attacks, up to one target creature blocks it this combat if
/// able." (Fighter Class level 3): one trigger per attacking creature (CR 508.1m), the attacking
/// creature as the event's object. The chosen creature is marked to block that attacker; the
/// requirement itself is enforced by MagicRules.PlanRequiredBlocks while blockers are declared.
/// </summary>
internal static partial class ForcedBlockTriggers
{
    [GeneratedRegex(@"\AWhenever (?<another>another |an? )(?<subject>[^,]+? you control) attacks, ", RegexOptions.CultureInvariant)]
    private static partial Regex Head();

    private const string Body = "up to one target creature blocks it this combat if able.";

    internal static TriggeredAbility? Read(XmageCard card, string text, int index)
    {
        if (Head().Match(text) is not { Success: true } head
            || !PermanentSubject.IsCreatureSubject(head.Groups["subject"].Value)
            || text[head.Length..] != Body) return null;
        return new TriggeredAbility($"{card.Id}:event{index}", head.Value.TrimEnd(' ', ','), TriggerType.OnAttacks, [],
            [new EntryPermanentTargetSpec("creature", upToOne: true)],
            [new MustBlockAttackerEffect()], text,
            [new CreatureAttacksCondition(head.Groups["subject"].Value, head.Groups["another"].Value == "another ")],
            needsOnBattlefield: true, step: "");
    }

    internal static bool Supports(CardDefinition definition, TriggeredAbility ability)
    {
        // The collector's per-attacker predicate sees the unstripped ability, band condition first;
        // the placement gate strips it (ClassEnchantment.SupportsBandTrigger) before judging shapes.
        var carried = ability.Conditions switch
        {
            [CreatureAttacksCondition single] => single,
            [LevelBandCondition, CreatureAttacksCondition banded] => banded,
            _ => null,
        };
        if (carried is null
            || ability is not { Trigger: TriggerType.OnAttacks, Costs.Count: 0, NeedsOnBattlefield: true, Step.Length: 0,
                Effects: [MustBlockAttackerEffect] }
            || ability.Targets is not [EntryPermanentTargetSpec { UpToOne: true }]) return false;
        if (Head().Match(ability.Text) is not { Success: true } head
            || ability.Text[head.Length..] != Body
            || head.Groups["subject"].Value != carried.Subject
            || (head.Groups["another"].Value == "another ") != carried.Another) return false;
        return TriggerOncePerTurn.IsPrinted(definition.OracleText, ability.Text);
    }
}

/// <summary>"... target creature blocks it this combat if able": mark the target against the attacking event creature.</summary>
internal sealed class MustBlockAttackerEffect : EffectComponent
{
    internal const string Kind = "magic.must-block-attacker";

    public override string Id => "must-block-attacker";

    public override string Describe() => "target creature blocks it this combat if able";

    public override void Resolve(EffectContext context)
    {
        if (context.TargetOrNull(0) is not { Zone.Kind: ZoneKind.Battlefield } target) return;
        if (context.Resolution.EventController?.Object is not { IsValid: true } attacker) return;
        var mark = new TurnBoundEffect(Kind, attacker.Value.ToString(CultureInfo.InvariantCulture), context.State.TurnNumber);
        if (!target.TurnBound.Contains(mark)) target.TurnBound.Add(mark);
        context.Log($"{MagicCardNames.Name(context, target)} must block {MagicCardNames.Name(context, context.State.Cards.Get(attacker))} this combat if able.");
    }
}
