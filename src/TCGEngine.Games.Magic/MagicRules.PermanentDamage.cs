// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

public sealed partial class MagicRules
{
    public bool PreventsAllPermanentDamage(MatchState state, CardInstance card) =>
        card is { Zone.Kind: ZoneKind.Battlefield, IsFaceDown: false }
        // "Prevent all damage that would be dealt to ~." printed on the permanent itself (Glittering Lion can turn its own off).
        && (GlitteringCatRecipe.Accept(_pool, state.Cards.GetDefinition(card.Id)) || SelfDamagePrevention.Prints(state.Cards.GetDefinition(card.Id)))
        && !card.HasTurnBound(DisableOwnDamagePreventionEffect.Kind)
        // Delight in the Hunt: "prevent all damage that would be dealt to creatures you control this turn".
        || SchemePreventsDamageTo(state, card)
        // Safe Passage: "prevent all damage that would be dealt to you and creatures you control this turn."
        || PreventAllDamageToYouAndControlledCreaturesEffect.PreventsCreatureDamage(state, card)
        // Redeem: "prevent all damage that would be dealt this turn to up to two target creatures."
        || PreventAllDamageToTargetCreaturesEffect.Prevents(state, card.Id);

    // The Phantom wording: each prevented packet removes one +1/+1 counter from it (if it has one).
    public void OnPermanentDamagePrevented(MatchState state, IEffectRuntime runtime, CardInstanceId id, int amount)
    {
        if (amount <= 0 || state.Cards.TryGet(id) is not { Zone.Kind: ZoneKind.Battlefield, IsFaceDown: false } card
            || card.HasTurnBound(DisableOwnDamagePreventionEffect.Kind) || !SelfDamagePrevention.PrintsPhantom(state.Cards.GetDefinition(id))
            || card.CounterTotal(MagicCounters.PlusOnePlusOne) <= 0) return;
        RemoveDamageCounters(card, MagicCounters.PlusOnePlusOne, 1, runtime);
        runtime.Log($"{state.Cards.GetDefinition(id).Name}: remove a +1/+1 counter.");
    }

    public bool TryApplyPermanentDamage(MatchState state, IEffectRuntime runtime, CardInstanceId id, int amount)
    {
        var card = state.Cards.Get(id);
        if (card.Zone.Kind != ZoneKind.Battlefield) return false;
        if (amount > 0) MagicTurnDamage.Record(card);
        var definition = card.IsFaceDown ? null : state.Cards.GetDefinition(id);
        // CR 120.3c/e/h: a hybrid receives every applicable consequence, not just the first type.
        if (HasCurrentType(state, id, MagicCardTypes.Creature))
            card.Damage = (int)Math.Min((long)card.Damage + amount, int.MaxValue);
        if (definition?.HasType(MagicCardTypes.Planeswalker) == true)
            RemoveDamageCounters(card, MagicCounters.Loyalty, amount, runtime);
        if (definition?.HasType(MagicCardTypes.Battle) == true)
            RemoveDamageCounters(card, "defense", amount, runtime);
        if (amount > 0 && definition is not null && FungusaurRecipe.IsPrintingId(definition.Id))
            CollectFungusaurDamage(state, runtime, card, definition);
        return true;
    }

    private void CollectFungusaurDamage(MatchState state, IEffectRuntime runtime, CardInstance card, CardDefinition definition)
    {
        if (_pool.GetAbilities(definition) is not [TriggeredAbility trigger]
            || !FungusaurRecipe.Supports(definition, trigger)) return;
        // Positive damage has survived prevention. Several packets in one simultaneous damage
        // batch are one event for this recipient; separate instructions or strike steps are not.
        if (_damageLifelinkBatch is { } batch && !batch.FirstDamageTo(card.Id, IncarnationOf(card.Id))) return;
        var pending = new TriggerEngine.Pending
        {
            Id = FormattableString.Invariant($"{trigger.Trigger}:{card.Id}:{_triggers.NextSequence++}"),
            Ability = trigger, Source = card.Id, Controller = card.Controller, Reason = "the creature was dealt damage",
        };
        _waitingTriggers.Add(CaptureCounterSource(state, pending));
        runtime.Log($"{pending.Controller} has a waiting trigger: {trigger.Name}");
    }

    private static void RemoveDamageCounters(CardInstance card, string type, int amount, IEffectRuntime runtime)
    {
        var remaining = amount;
        foreach (var counter in card.Counters.Where(counter => counter.Type == type && counter.Amount > 0))
        {
            var removed = Math.Min(remaining, counter.Amount);
            counter.Add(-removed); remaining -= removed;
            if (remaining == 0) break;
        }
        if (remaining == amount) return;
        card.Counters.RemoveAll(counter => counter.Type == type && counter.Amount == 0);
        // Like stun-counter removal, use an identity-neutral event-bearing log; never reveal a definition.
        runtime.Log($"{amount - remaining} {type} counter(s) removed by damage.");
    }

    private static CardInstance[] CaptureZeroLoyaltyDepartures(MatchState state) =>
        state.Cards.All().Where(card => card.Zone.Kind == ZoneKind.Battlefield && !card.IsFaceDown
            && state.Cards.GetDefinition(card.Id).HasType(MagicCardTypes.Planeswalker)
            && !card.Counters.Any(counter => counter.Type == MagicCounters.Loyalty && counter.Amount > 0)).ToArray();

    private static void ApplyZeroLoyaltyStateBasedActions(IEffectRuntime runtime,
        IEnumerable<CardInstance> recipients, List<string> applied)
    {
        // CR 704.5i is a zone move, not destruction or an immediate part of damage resolution.
        foreach (var card in recipients)
        {
            if (card.Zone.Kind != ZoneKind.Battlefield) continue;
            runtime.MoveCard(card.Id, ZoneId.Of(ZoneKind.Graveyard, card.Owner));
            applied.Add("A planeswalker was put into its owner's graveyard (zero loyalty).");
        }
    }
}
