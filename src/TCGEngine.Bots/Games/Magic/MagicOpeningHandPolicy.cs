// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;
using TCGEngine.Games.Magic;

namespace TCGEngine.Bots;

/// <summary>Conservative opening-hand choices using only the acting player's authorized projection.</summary>
public static class MagicOpeningHandPolicy
{
    public static DecisionAnswer? Choose(PlayerView view, DecisionId decisionId)
    {
        ArgumentNullException.ThrowIfNull(view);
        var question = view.PendingDecisions.FirstOrDefault(question => question.Id == decisionId);
        var self = view.Players.FirstOrDefault(player => player.Id == view.Viewer);
        if (question is null || question.MinSelections != 1 || question.MaxSelections != 1 || self?.PrivatePools is null
            || !self.PrivatePools.Any(pool => pool.Key == "mana:opening:mode" && pool.Amount > 0)) return null;
        var options = question.Options.Where(option => option.Enabled).ToArray();
        if (self.PrivatePools.Any(pool => pool.Key == "mana:opening:scry" && pool.Amount == 1)
            && options.FirstOrDefault(option => option.Id == "top") is { } top)
            // The projection supplies no structured top-card details. Preserve order rather than parsing private prompt text.
            return new DecisionAnswer(question.Id, new[] { top.Id });
        var keep = options.FirstOrDefault(option => option.Id == "keep");
        var redraw = options.FirstOrDefault(option => option.Id == "redraw");
        if (keep is not null && redraw is null) return new DecisionAnswer(question.Id, new[] { keep.Id });
        var zone = view.Zones.FirstOrDefault(zone => zone.Zone == ZoneId.Of(ZoneKind.Hand, view.Viewer));
        if (zone is null || zone.Cards.Count != zone.Count || zone.Cards.Any(card => !card.Revealed)) return null;
        var ids = zone.Cards.Select(card => card.Id).ToHashSet();
        var cards = view.AllKnownCards.Where(card => ids.Contains(card.Id)).DistinctBy(card => card.Id).ToArray();
        if (cards.Length != zone.Count) return null;
        var lands = cards.Count(card => card.Types.Contains(MagicCardTypes.Land));
        if (keep is null)
        {
            var remaining = self.PrivatePools.FirstOrDefault(pool => pool.Key == "mana:opening:bottom").Amount;
            if (question.Kind != DecisionKind.ChooseCard || remaining <= 0 || remaining > cards.Length) return null;
            var candidates = options.Where(option => option.Card is { } id && ids.Contains(id))
                .Select(option => (Option: option, Card: cards.First(card => card.Id == option.Card))).ToArray();
            if (candidates.Length == 0) return null;
            var desiredLands = Math.Clamp(cards.Length - remaining - 2, 1, 3);
            var chosen = candidates.FirstOrDefault(candidate => candidate.Card.Types.Contains(MagicCardTypes.Land) == (lands > desiredLands));
            return new DecisionAnswer(question.Id, new[] { (chosen.Option ?? candidates[0].Option).Id });
        }
        // No deck/library lookahead or seed-specific rule. This is a land-based heuristic, not manaless-deck planning.
        var mode = self.PrivatePools.First(pool => pool.Key == "mana:opening:mode").Amount;
        var paid = Math.Max(0L, (long)self.PrivatePools.FirstOrDefault(pool => pool.Key == "mana:opening:count").Amount
            - self.PrivatePools.FirstOrDefault(pool => pool.Key == "mana:opening:free").Amount);
        var keptSize = mode == 1 ? Math.Max(0L, cards.Length - paid) : cards.Length;
        // With Momir Vig, Simic Visionary Avatar every land is mana for X and a card to discard, and a Momir Basic deck
        // holds basic lands only: a hand of lands is the hand every mulligan deals again, so it is kept.
        var landsAreTheHand = PlaysMomirVig(view);
        var takeMulligan = lands == 0 && cards.Length > 0
            || keptSize > 4 && (lands < 2 || lands > cards.Length - 2 && !landsAreTheHand);
        return new DecisionAnswer(question.Id, new[] { takeMulligan ? redraw.Id : keep.Id });
    }

    /// <summary>Whether the viewer's own vanguard card (public, in their command zone) is Momir Vig.</summary>
    private static bool PlaysMomirVig(PlayerView view)
    {
        var own = view.Zones.Where(zone => zone.Zone == ZoneId.Of(ZoneKind.CommandZone, view.Viewer))
            .SelectMany(zone => zone.Cards).Select(card => card.Id).ToHashSet();
        return own.Count > 0 && view.AllKnownCards.Any(card => own.Contains(card.Id) && card.Name == MagicVanguard.MomirVig);
    }
}
