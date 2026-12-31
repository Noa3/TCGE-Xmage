// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

public sealed partial class MagicRules
{
    /// <summary>
    /// A saved "until end of turn" control change must still describe a real chain: this turn, ending at a living
    /// player who actually controls the permanent, with each step starting where the previous one ended.
    /// </summary>
    private bool TryValidateControlEffectSnapshot(MatchSnapshot.SnapshotState state, out string? error)
    {
        error = "The Magic snapshot contains an invalid control-until-end-of-turn effect.";
        bool Alive(PlayerId id) => state.Players.Any(player => player.Id == id.Value && !player.HasLost);
        foreach (var card in state.Cards)
        {
            var effects = card.TurnBound.Where(effect => effect.Kind == ControlUntilEndOfTurn.Kind).ToArray();
            if (effects.Length == 0) continue;
            if (card.Zone.Kind != ZoneKind.Battlefield) return false;
            PlayerId? expectedPrevious = null;
            PlayerId last = PlayerId.None;
            foreach (var effect in effects)
            {
                if (effect.ExpiresOnTurn != state.TurnNumber || effect.Objects is not null
                    || !ControlUntilEndOfTurn.TryDecode(effect.Keyword, out var previous, out var thief, out _)
                    || expectedPrevious is { } link && link != previous || !Alive(thief)) return false;
                expectedPrevious = thief;
                last = thief;
            }
            if (card.Controller != last) return false;
        }
        error = null;
        return true;
    }
}
