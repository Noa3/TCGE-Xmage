// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using System.Globalization;
using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>
/// "Choose target creature you control. Whenever that creature deals combat damage to a
/// player or planeswalker this turn, draw that many cards." (Hunter's Insight): the spell
/// marks the creature for this turn; the combat-damage hooks draw for the marking player
/// (MagicRules.CollectOwnCombatHit for players, DealCombatDamageToAttackedPlaneswalker
/// for planeswalkers). The mark rides the card's TurnBound list, so it survives snapshots.
/// </summary>
internal sealed class MarkCombatDamageDrawEffect : EffectComponent
{
    internal const string Kind = "magic.hunters-insight-draw";

    public override string Id => "mark-combat-damage-draw";
    public override string Describe() => "whenever that creature deals combat damage this turn, draw that many cards";

    public override void Resolve(EffectContext context)
    {
        if (context.TargetOrNull(0) is not { Zone.Kind: ZoneKind.Battlefield } target) return;
        target.TurnBound.Add(new TurnBoundEffect(Kind,
            context.Controller.Value.ToString(CultureInfo.InvariantCulture), context.State.TurnNumber));
    }
}

internal static class HuntersInsightCombatDraw
{
    internal static void DrawFor(MatchState state, IEffectRuntime runtime, CardInstanceId creature, long dealt)
    {
        if (dealt <= 0 || state.Cards.TryGet(creature) is not { } card) return;
        foreach (var stamp in card.TurnBound
                     .Where(effect => effect.Kind == MarkCombatDamageDrawEffect.Kind
                         && effect.ExpiresOnTurn == state.TurnNumber).ToArray())
        {
            if (!long.TryParse(stamp.Keyword, NumberStyles.None, CultureInfo.InvariantCulture, out var seat)
                || seat < 0 || seat >= state.Players.Count) continue;
            var drawer = state.Players[(int)seat].Id;
            if (state.Player(drawer).HasLost) continue;
            runtime.DrawCard(drawer, (int)Math.Min(dealt, int.MaxValue));
            runtime.Log($"{drawer} draws {dealt} card(s) (Hunter's Insight).");
        }
    }
}
