// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using System.Text.Json.Serialization;
using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

public sealed partial class MagicCombatContext
{
    /// <summary>
    /// Attacker card id to the planeswalker it attacks (CR 506.3, 508.1b); absent attackers attack the defending player.
    /// </summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public Dictionary<long, long>? AttackedPermanents { get; set; }
}

/// <summary>
/// Attacking planeswalkers (CR 506.3, 508.1b, 510.1a). Each attacker may attack the defending player or a planeswalker that
/// player controls; the defender blocks as usual, and an unblocked attacker's combat damage (or trample excess) is dealt to the
/// planeswalker it attacks, which removes loyalty counters (CR 120.3c). An attacker whose planeswalker left the battlefield,
/// stopped being a planeswalker or changed controller assigns no combat damage (CR 510.1a).
/// </summary>
public sealed partial class MagicRules
{
    private static string? ValidateAttackedPermanents(MatchState state, DeclareAttackersAction attack, PlayerId defender,
        HashSet<CardInstanceId> declared)
    {
        if (attack.AttackedPermanents is not { Count: > 0 } aimed) return null;
        var targets = new Dictionary<CardInstanceId, CardInstanceId>();
        foreach (var entry in aimed)
        {
            if (entry is null || !declared.Contains(entry.Attacker) || !targets.TryAdd(entry.Attacker, entry.Permanent))
                return "Each attacked planeswalker must name a different declared attacker.";
            if (state.Cards.TryGet(entry.Permanent) is not { Zone.Kind: ZoneKind.Battlefield, IsFaceDown: false } permanent
                || permanent.Controller != defender || !HasCurrentType(state, permanent.Id, MagicCardTypes.Planeswalker))
                return "A creature can attack only a planeswalker the defending player controls.";
            if (state.Cards.TryGet(entry.Attacker) is { } attacker
                && PromiseOfLoyaltyEffect.VowForbidsAttack(attacker, permanent.Controller))
                return "That creature can't attack you or planeswalkers you control while it has a vow counter.";
        }
        // CR 702.22c: a band attacks one player or planeswalker together.
        foreach (var band in attack.AttackBands ?? [])
            if (band.Select(member => targets.TryGetValue(member, out var walker) ? walker.Value : 0L).Distinct().Count() > 1)
                return "An attack band must attack the same player or planeswalker.";
        return null;
    }

    /// <summary>
    /// Null when the attacker attacks the defending player; otherwise the planeswalker it attacks, or an invalid id when that
    /// planeswalker can no longer be dealt its combat damage.
    /// </summary>
    internal static CardInstanceId? AttackedPlaneswalker(MatchState state, MagicCombatContext combat, CardInstanceId attacker)
    {
        if (combat.AttackedPermanents is null || !combat.AttackedPermanents.TryGetValue(attacker.Value, out var aimed)) return null;
        var id = new CardInstanceId(aimed);
        return state.Cards.TryGet(id) is { Zone.Kind: ZoneKind.Battlefield } permanent && permanent.Controller == combat.DefenderOf(attacker)
            && HasCurrentType(state, id, MagicCardTypes.Planeswalker) ? id : default;
    }

    private int DealCombatDamageToAttackedPlaneswalker(MatchState state, IEffectRuntime runtime, CardInstanceId source,
        PlayerId controller, CardInstanceId walker, int amount)
    {
        if (!walker.IsValid || amount <= 0) return 0;
        if (!DamageCantBePreventedThisTurnEffect.Applies(state)
            && (PreventAllCombatDamageUntilEndOfTurnEffect.Applies(state) || PreventCombatDamageByTargetEffect.Applies(state, source)
            || PreventCombatDamageByCreaturesWithoutPlusOneCounterThisTurnEffect.Prevents(state, source)
                || PreventCombatDamageByGroupThisTurnEffect.Prevents(state, source)
            || PreventCombatDamageByCreaturesOtherThanTargetThisTurnEffect.Prevents(state, source)
            || PreventCombatDamageToAndByTargetEffect.Applies(state, source)
            || PreventCombatDamageToAndByTargetEffect.Applies(state, walker)))
        {
            runtime.Emit(new DamagePreventedEvent(walker, amount, "combat"));
            return 0;
        }
        var dealt = DealCombatDamageToPermanent(state, runtime, source, walker, amount, "combat");
        if (dealt > 0)
        {
            runtime.Emit(new CombatDamageAssignedEvent(controller, source, dealt));
            // Hunter's Insight: combat damage to a planeswalker draws the same way.
            HuntersInsightCombatDraw.DrawFor(state, runtime, source, dealt);
            CollectOwnCombatHitToPlaneswalker(state, runtime, source, controller, dealt);
        }
        return dealt;
    }

    private IEnumerable<LegalAction> PlaneswalkerAttackOffers(MatchState state, PlayerId player, PlayerId defender,
        IReadOnlyList<CardInstanceId> individuallyLegal, string defenderLabel)
    {
        var walkers = state.CardsControlledBy(defender)
            .Where(card => card.Zone.Kind == ZoneKind.Battlefield && !card.IsFaceDown && HasCurrentType(state, card.Id, MagicCardTypes.Planeswalker))
            .ToList();
        foreach (var walker in walkers)
        {
            var walkerName = state.Cards.GetDefinition(walker.Id).Name;
            foreach (var attacker in individuallyLegal)
            {
                var attack = new DeclareAttackersAction
                {
                    Player = player, Defender = defender, Attackers = [attacker],
                    AttackedPermanents = [new AttackedPermanent(attacker, walker.Id)],
                };
                if (!Validate(state, attack).Accepted) continue;
                var card = state.Cards.Get(attacker);
                var name = IsFaceDownObject(card) ? "Face-down creature" : state.Cards.GetDefinition(attacker).Name;
                yield return new LegalAction(attack, $"{name} attacks {walkerName}{defenderLabel}");
            }
            if (individuallyLegal.Count > 1)
            {
                var all = new DeclareAttackersAction
                {
                    Player = player, Defender = defender, Attackers = individuallyLegal,
                    AttackedPermanents = [.. individuallyLegal.Select(attacker => new AttackedPermanent(attacker, walker.Id))],
                };
                if (Validate(state, all).Accepted)
                    yield return new LegalAction(all, $"Attack {walkerName} with {individuallyLegal.Count} creatures{defenderLabel}");
            }
        }
    }
}
