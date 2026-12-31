// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>Destroys one legal nonland target and all other permanents that share its current name.</summary>
internal sealed class DestroySameNameEffect : EffectComponent
{
    public override string Id => "destroy_target_and_same_name_permanents";
    public override string Describe() => "destroy target nonland permanent and all other permanents with the same name";

    public override void Resolve(EffectContext context)
    {
        if (context.TargetOrNull(0) is not { Zone.Kind: ZoneKind.Battlefield } target) return;
        var state = context.State;
        var name = target.IsFaceDown ? null : state.Cards.GetDefinition(target.Id).Name;
        // CR 201.2a: nameless objects never match. Nonland and targeting protection only constrain
        // the target itself; the rest of the group is fixed before any destruction is attempted.
        var group = state.Battlefields.Where(card => card.Id == target.Id
            || !string.IsNullOrEmpty(name) && !card.IsFaceDown && state.Cards.GetDefinition(card.Id).Name == name)
            .Where(card => !MagicRules.HasBlockingKeyword(state, card, MagicKeywords.Indestructible))
            .Select(card => card.Id).ToArray();
        foreach (var card in group) context.Runtime.DestroyPermanent(card, "same-name destruction");
    }
}

/// <summary>Exiles one legal creature target and all other creatures sharing its current name
/// (Sever the Bloodline), the group fixed before any of them moves.</summary>
internal sealed class ExileSameNameEffect : EffectComponent
{
    public override string Id => "exile_target_and_same_name_creatures";
    public override string Describe() => "exile target creature and all other creatures with the same name as that creature";

    public override void Resolve(EffectContext context)
    {
        if (context.TargetOrNull(0) is not { Zone.Kind: ZoneKind.Battlefield } target) return;
        var state = context.State;
        var name = target.IsFaceDown ? null : state.Cards.GetDefinition(target.Id).Name;
        // CR 201.2a: nameless objects never match, as in DestroySameNameEffect.
        var group = state.Battlefields.Where(card => card.Id == target.Id
            || !string.IsNullOrEmpty(name) && !card.IsFaceDown && state.Cards.GetDefinition(card.Id).Name == name)
            .Select(card => card.Id).ToArray();
        foreach (var card in group)
            context.Runtime.MoveCard(card, ZoneId.Of(ZoneKind.Exile, state.Cards.Get(card).Owner));
        context.Log("Exile target creature and all other creatures with the same name.");
    }
}

/// <summary>Returns one legal nonland target and all other permanents sharing its current name
/// to their owners' hands (Echoing Truth), the group fixed before any of them moves.</summary>
internal sealed class ReturnSameNameEffect : EffectComponent
{
    public override string Id => "return_target_and_same_name_permanents";
    public override string Describe() => "return target nonland permanent and all other permanents with the same name to their owners' hands";

    public override void Resolve(EffectContext context)
    {
        if (context.TargetOrNull(0) is not { Zone.Kind: ZoneKind.Battlefield } target) return;
        var state = context.State;
        var name = target.IsFaceDown ? null : state.Cards.GetDefinition(target.Id).Name;
        // CR 201.2a: nameless objects never match, as in DestroySameNameEffect.
        var group = state.Battlefields.Where(card => card.Id == target.Id
            || !string.IsNullOrEmpty(name) && !card.IsFaceDown && state.Cards.GetDefinition(card.Id).Name == name)
            .Select(card => card.Id).ToArray();
        foreach (var card in group)
            context.Runtime.MoveCard(card, ZoneId.Of(ZoneKind.Hand, state.Cards.Get(card).Owner));
    }
}
