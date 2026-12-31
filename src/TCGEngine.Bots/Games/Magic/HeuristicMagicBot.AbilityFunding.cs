// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;
using TCGEngine.Games.Magic;

namespace TCGEngine.Bots;

public sealed partial class HeuristicMagicBot
{
    // Only recipes whose costs, timing and beneficial target can be assessed from this view
    // are planned; the engine remains the sole source of executable offers.
    private IReadOnlyList<ObservedResourceFundingPolicy.AbilityGoal> ObservedAbilityGoals(
        PlayerView view, IReadOnlyDictionary<CardInstanceId, CardView> cards,
        IReadOnlyDictionary<CardInstanceId, CardDefinition> definitions, IReadOnlySet<CardInstanceId> battlefield)
    {
        if (view.Phase is not ("Upkeep" or "Draw" or "PrecombatMain" or "PostcombatMain" or "End")
            && !(view.Phase == "Combat" && view.PhaseStep is "BeforeBlockersPriority" or "BeforeDamagePriority")) return [];
        var types = PlanningManaTypes.Select(color => color.ResourceKey()).ToArray();
        var references = view.Zones.Where(zone => zone.Zone.Kind == ZoneKind.Battlefield)
            .SelectMany(zone => zone.Cards).Where(card => card.Revealed)
            .GroupBy(card => card.Id).Where(group => group.Count() == 1)
            .ToDictionary(group => group.Key, group => group.Single());
        var goals = new List<ObservedResourceFundingPolicy.AbilityGoal>();
        foreach (var (id, definition) in definitions)
        {
            if (!battlefield.Contains(id) || !references.TryGetValue(id, out var reference)
                || !cards.TryGetValue(id, out var card) || card.Controller != view.Viewer
                || reference.IsTapped != card.IsTapped) continue;
            foreach (var ability in _planningPool.GetActivatedAbilities(definition))
            {
                if (ability.Costs.OfType<TapCost>().Any()
                    && (card.IsTapped || card.Types.Contains(MagicCardTypes.Creature) && card.CanPayTapCost != true)) continue;
                if (ability.IsManaAbility || ability.Activation.Any(condition => condition is not AlwaysCondition)
                    || !UsefulObservedAbility(view, ability, id, cards, battlefield)
                    || ability.Costs.Any(cost => cost is not (ResourceCost or MagicManaCost or TapCost or SacrificeCost))
                    || ability.Costs.OfType<SacrificeCost>().Any(cost => cost.Count != 1)
                    || ability.Costs.OfType<SacrificeCost>().Count() > 1
                    || ability.Costs.OfType<TapCost>().Count() > 1) continue;
                MagicMana.ManaCost mana;
                try { mana = MagicCardPool.AbilityManaCost(ability); }
                catch (Exception error) when (error is ArgumentException or OverflowException) { continue; }
                if (mana.TotalRequired <= 0 || mana.Colors.Any(color => !PlanningManaTypes.Contains(color))) continue;
                var specific = mana.Colors.GroupBy(color => color.ResourceKey())
                    .ToDictionary(group => group.Key, group => group.Count());
                goals.Add(new(id, ability.Id, new ResourceFundingCost(mana.Value, specific, types),
                    ability.Costs.Any(cost => cost is TapCost or SacrificeCost)));
            }
        }
        return goals;
    }

    private static bool PositiveAbilityBuff(ActivatedAbility ability) =>
        ability.Targets is [var target] && ReferenceEquals(target, MagicTargets.Creature)
        && ability.Effects is [ModifyStatsEffect { Power: >= 0, Toughness: >= 0 } stats]
        && (stats.Power > 0 || stats.Toughness > 0);

    private static bool RemovalAbility(ActivatedAbility ability) =>
        ability.Targets is [var target] && ReferenceEquals(target, MagicTargets.Creature)
        && ability.Effects is [DestroyEffect or ExileEffect];

    private static bool IsObservedOpponent(PlayerView view, PlayerId player) =>
        player.IsValid && player != view.Viewer && view.Opponents is { } opponents && opponents.Contains(player)
        && view.Players.Count(entry => entry.Id == player) == 1
        && view.Players.Any(entry => entry.Id == player && !entry.HasLost);

    private static bool UsefulRemovalTarget(PlayerView view, ActivatedAbility ability, CardInstanceId id,
        IReadOnlyDictionary<CardInstanceId, CardView> cards, IReadOnlySet<CardInstanceId> battlefield) =>
        battlefield.Contains(id) && cards.TryGetValue(id, out var card) && card.Controller is { } controller
        && IsObservedOpponent(view, controller) && card.Types.Contains(MagicCardTypes.Creature)
        && !card.Keywords.Any(keyword => string.Equals(keyword, MagicKeywords.Shroud, StringComparison.OrdinalIgnoreCase)
            || string.Equals(keyword, MagicKeywords.Hexproof, StringComparison.OrdinalIgnoreCase)
            || ability.Effects[0] is DestroyEffect && string.Equals(keyword, MagicKeywords.Indestructible, StringComparison.OrdinalIgnoreCase));

    private bool UsefulObservedAbility(PlayerView view, ActivatedAbility ability, CardInstanceId source,
        IReadOnlyDictionary<CardInstanceId, CardView> cards, IReadOnlySet<CardInstanceId> battlefield) =>
        ability.Targets.Count == 0 && ability.Effects is [DrawCardsEffect { Count: > 0, Who: null } draw]
            && MagicPublicPlanning.CanReserveDraw(view, draw.Count, 0)
        || ability.Targets is [DamageTargetSpec] && ability.Effects is [DamageTargetEffect { Amount: StaticValue { Value: > 0 } }]
            && view.Players.Any(player => IsObservedOpponent(view, player.Id))
        || ability.Targets is [PlayerTargetSpec { OpponentsOnly: false }]
            && ability.Effects is [GainLifeTargetPlayerEffect { Amount: > 0 }]
        || ability.Targets.Count == 0 && ability.Effects is [CreateTokenEffect { Amount: StaticValue { Value: > 0 } } token]
            && (_planningPool.Find(token.TokenDefinitionId) is not null
                || _planningPool.HasRuntimeTokenDefinition(token.TokenDefinitionId))
        || ability.Targets.Count == 0 && ability.Effects is [ChangeLifeEffect { Who: null, Value: StaticValue { Value: > 0 } }]
        || ability.Targets is [PlayerTargetSpec { OpponentsOnly: false }] && ability.Effects is [DrawTargetPlayerEffect { Count: > 0 } targetedDraw]
            && MagicPublicPlanning.CanReserveDraw(view, targetedDraw.Count, 0)
        || RemovalAbility(ability) && cards.Keys.Any(target => UsefulRemovalTarget(view, ability, target, cards, battlefield))
        || PositiveAbilityBuff(ability) && cards.Keys.Any(target =>
            (!ability.Costs.OfType<SacrificeCost>().Any() || target != source)
            && IsOwnObservedCreature(view.Viewer, target, cards, battlefield));
}
