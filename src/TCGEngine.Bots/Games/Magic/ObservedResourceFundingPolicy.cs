// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Bots;

/// <summary>Bounded funding search over one authorized view and exact offers, never match state.</summary>
public static class ObservedResourceFundingPolicy
{
    private const int MaxSources = 64;
    private const int MaxSearchNodes = 4096;

    /// <summary>Demo caller's entry point: the seat's own, empty main phase only.</summary>
    public static LegalAction? Choose(PlayerView view) => Plan(view, allowResponseWindow: false, eligibleGoal: null, abilityGoals: null);

    internal sealed record AbilityGoal(CardInstanceId Source, string AbilityId, ResourceFundingCost Cost, bool ReserveSource);

    /// <summary>
    /// Bot ordinary entry point: any genuine priority window, with an optional filter over the
    /// goals that may be paid for, and an optional filter over the activations of the seat's own
    /// permanents that may be paid for.
    /// </summary>
    /// <remarks>
    /// The window guard is the same one, minus the sorcery-speed main-phase restriction, and the
    /// filter keeps everything the caller could not resolve out of the search - so an unfundable or
    /// unclassifiable card is never tapped for. The offered action, its ResourceGain values and the
    /// per-source mode grouping are unchanged. Without an activation filter the behaviour is exactly
    /// the card-goal search it was before.
    /// </remarks>
    public static LegalAction? ChooseBotOrdinary(PlayerView view, Func<CardView, bool>? eligibleGoal) =>
        Plan(view, allowResponseWindow: true, eligibleGoal, abilityGoals: null);

    internal static LegalAction? ChooseBotOrdinary(PlayerView view, Func<CardView, bool>? eligibleGoal,
        IReadOnlyList<AbilityGoal>? abilityGoals,
        Func<CardView, ActivationFundingCost, bool>? eligibleActivation) =>
        Plan(view, allowResponseWindow: true, eligibleGoal, abilityGoals, eligibleActivation);

    public static LegalAction? ChooseBotOrdinary(PlayerView view, Func<CardView, bool>? eligibleGoal,
        Func<CardView, ActivationFundingCost, bool>? eligibleActivation) =>
        Plan(view, allowResponseWindow: true, eligibleGoal, abilityGoals: null, eligibleActivation);

    private static LegalAction? Plan(PlayerView view, bool allowResponseWindow, Func<CardView, bool>? eligibleGoal,
        IReadOnlyList<AbilityGoal>? abilityGoals,
        Func<CardView, ActivationFundingCost, bool>? eligibleActivation = null)
    {
        if (view.Outcome is not null || !view.Viewer.IsValid || view.PriorityPlayer != view.Viewer
            || view.PendingDecisions.Count != 0) return null;
        // A land drop and a sorcery-speed plan both need the seat's own, empty main phase: mana
        // produced in any other step dies at the end of that step (CR 202.2). The demo entry point
        // stops here, which is exactly its documented behaviour.
        var ownEmptyMain = view.ActivePlayer == view.Viewer && view.Stack.Count == 0
            && view.Phase is "PrecombatMain" or "PostcombatMain";
        if (!allowResponseWindow && !ownEmptyMain) return null;
        var self = view.Players.Where(player => player.Id == view.Viewer).ToArray();
        if (self.Length != 1 || self[0].HasLost) return null;
        var ownCards = view.Zones.Where(zone => zone.Zone.Owner == view.Viewer
            && zone.Zone.Kind is ZoneKind.Hand or ZoneKind.CommandZone)
            .SelectMany(zone => zone.Cards).Where(card => card.Revealed).Select(card => card.Id).ToHashSet();
        var goals = view.AllKnownCards.Where(card => ownCards.Contains(card.Id)
            && card.ResourceCost is { Specific: not null, SpendableTypes: not null }
            && !card.Types.Contains("Land")
            && (eligibleGoal is null || eligibleGoal(card)))
            .Select(card => new AbilityGoal(card.Id, "", card.ResourceCost!, false))
            .Concat(allowResponseWindow ? abilityGoals ?? [] : []).ToArray();
        var offers = view.LegalActions.Where(offer => offer.Action.Player == view.Viewer).ToArray();
        // Activations of this seat's own permanents are a second goal family: the price of an
        // ability in play is published on the card the controller already sees, never derived from
        // the casting cost, and only the caller decides which of them are worth saving mana for.
        var ownField = view.Zones.Where(zone => zone.Zone.Kind == ZoneKind.Battlefield)
            .SelectMany(zone => zone.Cards).Where(zoneCard => zoneCard.Revealed).Select(zoneCard => zoneCard.Id).ToHashSet();
        var activationGoals = eligibleActivation is null
            ? Array.Empty<AbilityGoal>()
            : view.AllKnownCards
                .Where(card => card.Controller == view.Viewer && ownField.Contains(card.Id)
                    && card.ActivationCosts is { Count: > 0 })
                .SelectMany(card => card.ActivationCosts!.Select(activation => (card, activation)))
                .Where(pair => eligibleActivation(pair.card, pair.activation))
                .Select(pair => new AbilityGoal(pair.card.Id, pair.activation.AbilityId,
                    pair.activation.Cost, false))
                .ToArray();
        // The land drop costs nothing and may supply the missing source. Never classify by label.
        var landIds = view.AllKnownCards.Where(card => ownCards.Contains(card.Id) && card.Types.Contains("Land"))
            .Select(card => card.Id).ToHashSet();
        if (ownEmptyMain
            && offers.FirstOrDefault(offer => offer.Action is PlayCardAction play && landIds.Contains(play.Card)) is { } land) return land;
        var disclosed = view.Zones.Where(zone => zone.Zone.Kind == ZoneKind.Battlefield)
            .SelectMany(zone => zone.Cards).Where(card => card.Revealed && !card.IsTapped).Select(card => card.Id).ToHashSet();
        var sources = view.AllKnownCards.Where(card => disclosed.Contains(card.Id) && card.Controller == view.Viewer
            && (allowResponseWindow || view.Phase == "PostcombatMain" || !card.Types.Contains("Creature"))).Select(card => card.Id).ToHashSet();
        var groups = offers.Where(offer => offer.Action is ActivateAbilityAction activation && sources.Contains(activation.Card)
            && offer.ResourceGain is { Count: > 0 }).GroupBy(offer => ((ActivateAbilityAction)offer.Action).Card)
            .Select(group => group.ToArray()).OrderBy(group => group.Length).ToArray();
        if (groups.Length > MaxSources) return null;
        var visits = 0;
        // Retain both goal families and the broader planner's source reservation restrictions.
        foreach (var goal in goals.Concat(activationGoals).DistinctBy(goal => (goal.Source, goal.AbilityId))
            .OrderBy(goal => (long)goal.Cost.AnyAmount + goal.Cost.Specific.Values.Sum(value => (long)value)))
        {
            var cost = goal.Cost;
            var types = cost.SpendableTypes.ToArray();
            if (cost.AnyAmount < 0 || types.Length is 0 or > 16 || types.Distinct().Count() != types.Length
                || cost.Specific.Any(pair => pair.Value < 0 || !types.Contains(pair.Key))) continue;
            var pools = self[0].PrivatePools?.Where(pool => types.Contains(pool.Key)).ToArray() ?? [];
            if (pools.GroupBy(pool => pool.Key).Any(group => group.Count() != 1) || pools.Any(pool => pool.Amount < 0)) continue;
            var available = types.Select(type => (long)(pools.FirstOrDefault(pool => pool.Key == type).Amount)).ToArray();
            long Missing(long[] inventory)
            {
                long specificMissing = 0, remaining = 0;
                for (var i = 0; i < types.Length; i++)
                {
                    var required = cost.Specific.GetValueOrDefault(types[i]);
                    specificMissing += Math.Max(0, required - inventory[i]);
                    remaining += Math.Max(0, inventory[i] - required);
                }
                return specificMissing + Math.Max(0, cost.AnyAmount - remaining);
            }
            if (Missing(available) == 0)
            {
                if (offers.FirstOrDefault(offer => goal.AbilityId.Length == 0
                    ? offer.Action is PlayCardAction play && play.Card == goal.Source
                    : offer.Action is ActivateAbilityAction activation && activation.Card == goal.Source && activation.AbilityId == goal.AbilityId) is { } cast) return cast;

                continue;
            }
            var seen = new HashSet<string>();
            bool Search(int index, long[] inventory, out LegalAction? first)
            {
                first = null;
                var missing = Missing(inventory);
                if (missing == 0) return true;
                if (++visits > MaxSearchNodes || index >= groups.Length
                    || !seen.Add(index + ":" + string.Join(",", inventory))) return false;
                foreach (var offer in groups[index])
                {
                    if (goal.ReserveSource && ((ActivateAbilityAction)offer.Action).Card == goal.Source) continue;
                    var gain = offer.ResourceGain!;
                    if (gain.Any(pair => pair.Value <= 0 || !types.Contains(pair.Key))) continue;
                    var next = inventory.Select((value, i) => value + gain.GetValueOrDefault(types[i])).ToArray();
                    if (Missing(next) >= missing) continue;
                    if (Search(index + 1, next, out _)) { first = offer; return true; }
                }
                return Search(index + 1, inventory, out first);
            }
            if (Search(0, available, out var selected) && selected is not null) return selected;
            if (visits > MaxSearchNodes) break;
        }
        return null;
    }
}
