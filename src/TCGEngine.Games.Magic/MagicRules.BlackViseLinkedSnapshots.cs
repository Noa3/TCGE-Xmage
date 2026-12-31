// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

public sealed partial class MagicRules
{
    private const string BlackViseLinkedSeatPrefix = "magic.black-vise.linked-seat:";

    private static string BlackViseLinkedSeatKey(long card) => FormattableString.Invariant($"{BlackViseLinkedSeatPrefix}{card}");

    private void CaptureBlackViseLinkedSeats(MatchState state, IDictionary<string, long> counters)
    {
        foreach (var card in state.Battlefields)
        {
            if (card.IsToken || _pool.Find(card.DefinitionId) is not { } definition
                || !BlackViseRecipe.Matches(definition)) continue;
            // Keep the entered object's choice independent of the saved modifier row. Its seat need
            // not remain an opponent (or even an active player) for the link to stay on the object.
            var chosen = state.Players.FirstOrDefault(player => BlackViseRecipe.HasChosen(card, player.Id));
            if (chosen is not null) counters[BlackViseLinkedSeatKey(card.Id.Value)] = (long)chosen.Id.Value + 1;
        }
    }

    private bool TryValidateBlackViseLinkedSeats(MatchSnapshot.SnapshotState state, out string? error)
    {
        var unmatched = state.ModuleCounters.Keys.Where(key => key.StartsWith(BlackViseLinkedSeatPrefix, StringComparison.Ordinal))
            .ToHashSet(StringComparer.Ordinal);
        error = "The Magic snapshot contains an invalid Black Vise opponent link.";
        foreach (var card in state.Cards)
        {
            if (card is null) continue;
            // Every reachable face-up entry of a physical printing chooses a seat.
            // In particular, dropping both the modifier and its witness cannot erase that choice.
            if (card is { IsToken: false, IsFaceDown: false } && card.Zone.Kind == ZoneKind.Battlefield
                && _pool.Find(card.DefinitionId) is { } definition && BlackViseRecipe.Matches(definition)
                && card.TurnBound?.Count(effect => effect?.Kind == BlackViseRecipe.ChoiceKind) != 1)
                return false;
            if (card.TurnBound is not { Count: > 0 } effects) continue;
            foreach (var effect in effects)
            {
                if (effect?.Kind != BlackViseRecipe.ChoiceKind) continue;
                var key = BlackViseLinkedSeatKey(card.Id);
                if (!unmatched.Remove(key) || card.Id <= 0 || card.IsToken || effect.ExpiresOnTurn is not null
                    || _pool.Find(card.DefinitionId) is not { } linkedDefinition || !BlackViseRecipe.Matches(linkedDefinition)
                    || state.Cards.Count(other => other.Id == card.Id) != 1
                    || !SavedBlackViseBattlefieldPlacementMatches(state, card)) return false;
                var seat = state.ModuleCounters[key];
                if (seat <= 0 || seat > (long)int.MaxValue + 1) return false;
                var chosen = new PlayerId((int)(seat - 1));
                if (effect.Keyword != chosen.ToString() || state.Players.Count(player => player.Id == chosen.Value) != 1)
                    return false;
            }
        }
        if (unmatched.Count != 0) return false;
        error = null;
        return true;
    }

    private static bool SavedBlackViseBattlefieldPlacementMatches(MatchSnapshot.SnapshotState state, MatchSnapshot.SnapshotCard card) =>
        card.Zone == ZoneId.Battlefield
        && state.Zones.Where(zone => zone is { Kind: ZoneKind.Battlefield, Owner: null, Slot: 0 }).ToArray() is [var battlefield]
        && battlefield.Order.Count(id => id == card.Id) == 1
        && !state.Zones.Any(zone => !ReferenceEquals(zone, battlefield) && zone.Order.Contains(card.Id));
}
