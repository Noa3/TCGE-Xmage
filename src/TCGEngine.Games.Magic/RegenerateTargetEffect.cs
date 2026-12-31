// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>One resolving "regenerate target creature" instruction (CR 701.19a).</summary>
public sealed class RegenerateTargetEffect : EffectComponent
{
    internal const string ShieldKind = "magic:regeneration-shield";
    public override string Id => "regenerate_target";
    public override string Describe() => "regenerate target creature";

    public override void Resolve(EffectContext ctx)
    {
        if (ctx.TargetOrNull(0) is not { Zone.Kind: ZoneKind.Battlefield } target) return;
        GrantShield(ctx.State, target);
    }

    internal static void GrantShield(MatchState state, CardInstance creature) =>
        creature.TurnBound.Add(new TurnBoundEffect(ShieldKind, null, state.TurnNumber));
}

internal sealed class SpellMasteryRegenerateOtherCreaturesEffect : EffectComponent
{
    private static readonly CountInstantOrSorceryCardsInYourGraveyard SpellCards = new();

    public override string Id => "spell-mastery:regenerate-other-controlled-creatures";
    public override string Describe() => "with spell mastery, regenerate each other creature you control";

    public override void Resolve(EffectContext ctx)
    {
        // This instruction follows the draw attempt (including any replacement). The spell is
        // still on the stack, so it cannot supply the second card in the graveyard itself.
        if (SpellCards.Amount(ctx.State, ctx.Resolution) < 2 || ctx.Resolution.Targets is not [var target]) return;
        foreach (var creature in ctx.State.Battlefields)
            if (creature.Id != target && creature.Controller == ctx.Controller
                && MagicRules.HasCurrentType(ctx.State, creature.Id, MagicCardTypes.Creature))
                RegenerateTargetEffect.GrantShield(ctx.State, creature);
    }
}

public sealed partial class MagicRules
{
    public bool TryReplaceDestruction(MatchState state, IEffectRuntime runtime, CardInstance card, bool allowRegeneration)
    {
        var planned = _plannedCreatureDestruction;
        var isPlanned = planned is not null && ReferenceEquals(planned.Fact.Card, card);
        if (isPlanned)
        {
            if (!allowRegeneration) throw new InvalidOperationException("Unexpected SBA destruction mode.");
            if (!planned!.Regenerate) return false;
        }
        // Totem armor is not regeneration: it replaces a destruction that cannot be regenerated as well (CR 702.89a).
        else if (!allowRegeneration || DamageAndPreventRegenerationEffect.Applies(state, card)) return TryTotemArmor(state, runtime, card);
        var index = card.TurnBound.FindIndex(shield => shield.Kind == RegenerateTargetEffect.ShieldKind
            && shield.Keyword is null && shield.ExpiresOnTurn == state.TurnNumber);
        if (index < 0)
        {
            if (isPlanned && planned!.Regenerate)
                throw new InvalidOperationException("A planned regeneration shield disappeared.");
            return !isPlanned && TryTotemArmor(state, runtime, card);
        }
        card.TurnBound.RemoveAt(index);
        card.Damage = 0;
        card.TurnBound.RemoveAll(effect => effect.Kind == PendingDeathtouchDamageKind);
        MagicRules.RemoveFromCombat(state, card);
        runtime.Tap(card.Id);
        return true;
    }
}
