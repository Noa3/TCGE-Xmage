// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>Deals damage, then prohibits regeneration of the damaged creature for the rest of the turn.</summary>
internal sealed class DamageAndPreventRegenerationEffect(int amount) : EffectComponent
{
    internal const string RestrictionKind = "magic:cannot-regenerate-this-turn";
    private readonly DamageTargetEffect _damage = new(amount);

    public override string Id => $"damage:{amount}:no-regeneration-this-turn";
    public override string Describe() => $"deal {amount} damage; a creature dealt damage this way can't be regenerated this turn";

    public override void Resolve(EffectContext context)
    {
        var target = context.TargetOrNull(0);
        // The ordinary damage path returns the amount after prevention; mere targeting is not enough.
        // Damage does not run state-based actions inside the packet, so a lethal hit can bind the
        // object before the subsequent destruction check consults its regeneration shields.
        if (_damage.Deal(context) > 0 && target is { Zone.Kind: ZoneKind.Battlefield }
            && MagicRules.HasCurrentType(context.State, target.Id, MagicCardTypes.Creature)
            && !Applies(context.State, target))
            target.TurnBound.Add(new TurnBoundEffect(RestrictionKind, null, context.State.TurnNumber));
    }

    internal static bool Applies(MatchState state, CardInstance card) => card.TurnBound.Any(effect =>
        effect.Kind == RestrictionKind && effect.Keyword is null && effect.ExpiresOnTurn == state.TurnNumber);
}
