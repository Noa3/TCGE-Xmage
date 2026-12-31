// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

public sealed partial class MagicRules
{
    private bool TryValidateNextUntapRestrictions(MatchSnapshot.SnapshotState state, out string? error)
    {
        error = null;
        foreach (var card in state.Cards)
        {
            if (card?.TurnBound is not { Count: > 0 } effects) continue;
            HashSet<(string Kind, string Player)>? seen = null;
            var seenControllerRestriction = false;
            foreach (var effect in effects)
            {
                if (effect?.Kind == SkipTargetsNextUntapEffect.Kind)
                {
                    if (seenControllerRestriction || card.Zone.Kind != ZoneKind.Battlefield
                        || effect.Keyword is not null || effect.ExpiresOnTurn is not null)
                    {
                        error = "The Magic snapshot contains an invalid controller-relative next-untap restriction.";
                        return false;
                    }
                    seenControllerRestriction = true;
                    continue;
                }
                if (effect is null || !NextUntapRestriction.IsKind(effect.Kind)) continue;
                if (card.Zone.Kind == ZoneKind.Battlefield && effect.ExpiresOnTurn is null && effect.Keyword is { } key
                    && state.Players.Any(player => !player.HasLost && state.TurnOrder.Contains(player.Id)
                        && NextUntapRestriction.PlayerKey(new PlayerId(player.Id)) == key)
                    && (seen ??= new()).Add((effect.Kind, key))
                    && (effect.Kind == NextUntapRestriction.SleepKind
                        || _pool.Find(card.DefinitionId) is { } definition && (TempestSkipUntapLandRecipe.Accept(_pool, definition)
                            // An exerted creature (CR 701.43a): the exerting player's next untap step.
                            || Exert.Has(definition) || Exert.HasCost(definition))))
                    continue;
                error = "The Magic snapshot contains an invalid next-untap restriction.";
                return false;
            }
        }
        return true;
    }
}
