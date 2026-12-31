// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>
/// "~ assigns no combat damage this turn." (Ophidian, after its optional draw): a turn-bound
/// stamp on the source; MagicRules.CombatDamagePower reads it as zero for the rest of the turn
/// (CR 510.1c's assignment is then the empty assignment).
/// </summary>
internal static class NoCombatDamageAssignment
{
    internal const string Kind = "magic.no-combat-damage";

    internal static bool Has(CardInstance card) => card.TurnBound.Any(entry => entry.Kind == Kind);
}

internal sealed class AssignNoCombatDamageEffect : EffectComponent
{
    public override string Id => "assign-no-combat-damage";
    public override string Describe() => "assigns no combat damage this turn";

    public override void Resolve(EffectContext context)
    {
        if (context.State.Cards.TryGet(context.Resolution.Source) is { Zone.Kind: ZoneKind.Battlefield } source
            && !NoCombatDamageAssignment.Has(source))
        {
            source.TurnBound.Add(new TurnBoundEffect(NoCombatDamageAssignment.Kind, null, context.State.TurnNumber));
            context.Log($"{MagicCardNames.Name(context, source)} assigns no combat damage this turn.");
        }
    }
}
