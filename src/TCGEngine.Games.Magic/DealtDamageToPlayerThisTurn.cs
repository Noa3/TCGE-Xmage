// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>Tracks creatures that dealt damage to a player this turn (Reciprocate, Retaliate).</summary>
internal static class DealtDamageToPlayerThisTurn
{
    internal const string Prefix = "magic.dealt-damage-to-player:";

    internal static void Mark(MatchState state, CardInstanceId source, PlayerId player)
    {
        if (!source.IsValid || !player.IsValid || state.TurnNumber <= 0) return;
        if (state.Cards.TryGet(source) is not { Zone.Kind: ZoneKind.Battlefield } card) return;
        var kind = Prefix + player.Value.ToString(System.Globalization.CultureInfo.InvariantCulture);
        if (card.TurnBound.Any(effect => effect.Kind == kind && effect.ExpiresOnTurn == state.TurnNumber)) return;
        card.TurnBound.Add(new TurnBoundEffect(kind, null, state.TurnNumber));
    }

    internal static bool Has(MatchState state, CardInstance card, PlayerId player) =>
        state.TurnNumber > 0 && card.TurnBound.Any(effect =>
            effect.Kind == Prefix + player.Value.ToString(System.Globalization.CultureInfo.InvariantCulture)
            && effect.ExpiresOnTurn == state.TurnNumber);

    internal static bool IsMark(string kind) => kind.StartsWith(Prefix, StringComparison.Ordinal);
}
