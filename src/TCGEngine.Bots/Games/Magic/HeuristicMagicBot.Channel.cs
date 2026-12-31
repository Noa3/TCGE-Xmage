// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;
using TCGEngine.Games.Magic;

namespace TCGEngine.Bots;

public sealed partial class HeuristicMagicBot
{
    private static GameAction? ChooseChannelFunding(PlayerView view, PlayerViewEntry self,
        IReadOnlyList<LegalAction> offers, IReadOnlyDictionary<CardInstanceId, CardView> cards,
        IReadOnlyDictionary<CardInstanceId, CardDefinition> definitions, IReadOnlySet<CardInstanceId> battlefield)
    {
        // Pre-fund at priority: a declined spell returns to hand and would otherwise be offered again.
        var channel = offers.FirstOrDefault(offer => offer.Action is TakeSpecialAction
            { PermissionId: MagicRules.ChannelPayment });
        if (channel is null || self.PrivatePools is null) return null;

        var colorless = MagicColors.Colorless.ResourceKey();
        var pools = new Dictionary<string, int>(StringComparer.Ordinal);
        foreach (var (key, amount) in self.PrivatePools)
            if (amount < 0 || !pools.TryAdd(key, amount)) return null;

        var sources = offers.Where(offer => offer.ResourceGain is { Count: > 0 }
            && offer.Action is ActivateAbilityAction activation && battlefield.Contains(activation.Card)
            && cards.TryGetValue(activation.Card, out var card) && card.Controller == view.Viewer).ToArray();
        LegalAction? best = null;
        var bestLife = (long)self.Life;
        foreach (var offer in offers)
        {
            if (offer.DeferredManaCost is not { } cost || offer.Action is not PlayCardAction play
                || play.ChosenCostCards.Count != 0 || !definitions.ContainsKey(play.Card)) continue;
            var current = LifeNeeded(cost, null);
            if (current is null or <= 0) continue;

            // The ordinary planner already tried a life-free sequence. In the fallback, prefer a
            // fixed-gain source if it reduces the remaining number of conversions for this cast.
            foreach (var source in sources)
            {
                var afterTap = LifeNeeded(cost, source.ResourceGain);
                if (afterTap is not { } life || life >= bestLife || life >= current) continue;
                bestLife = life;
                best = source;
            }
            if (current.Value < bestLife)
            {
                bestLife = current.Value;
                best = channel;
            }
        }
        return best?.Action;

        long? LifeNeeded(ResourceFundingCost cost, IReadOnlyDictionary<string, int>? gain)
        {
            if (gain?.Any(pair => pair.Value <= 0 || !cost.SpendableTypes.Contains(pair.Key)) == true)
                return null;

            long remaining = 0;
            long missingColorless = 0;
            foreach (var type in cost.SpendableTypes)
            {
                var balance = (long)pools.GetValueOrDefault(type) + (gain?.GetValueOrDefault(type) ?? 0);
                if (balance > int.MaxValue) return null;
                var reserved = balance - cost.Specific.GetValueOrDefault(type);
                if (reserved >= 0) remaining += reserved;
                else if (type == colorless) missingColorless = -reserved;
                else return null; // Spending life cannot meet a colored requirement.
            }
            var deficit = missingColorless + Math.Max(0, cost.AnyAmount - remaining);
            var colorlessAfterTap = (long)pools.GetValueOrDefault(colorless) + (gain?.GetValueOrDefault(colorless) ?? 0);
            return deficit <= int.MaxValue - colorlessAfterTap ? deficit : null;
        }
    }
}
