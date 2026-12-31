// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using System.Globalization;
using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>
/// Enlist (CR 702.148): "Whenever this creature attacks, tap another creature you control
/// with power greater than or equal to this creature's power. If you do, put a +1/+1
/// counter on this creature." The tap is chosen as attackers are declared (recorded on
/// <see cref="DeclareAttackersAction.EnlistTaps"/>, like saddle taps), the enlisted
/// attacker is marked for the turn, and single-attacker declarations with each legal tap
/// are offered beside the plain ones.
/// </summary>
internal static class Enlist
{
    internal const string Kind = "magic.enlisted";

    /// <summary>Whether this permanent may enlist: its printed text carries the Enlist keyword line.</summary>
    internal static bool Has(CardDefinition definition) =>
        definition.OracleText.Split('$').Any(field => field.Trim() == "Enlist");

    internal static bool Has(MatchState state, CardInstanceId id) =>
        !state.Cards.TryGet(id).IsFaceDown && Has(state.Cards.GetDefinition(id));

    /// <summary>Whether this creature attacked having enlisted another creature this turn.</summary>
    internal static bool Enlisted(MatchState state, CardInstanceId id) =>
        state.Cards.TryGet(id) is { } card && card.HasTurnBound(Kind);

    /// <summary>Whether this creature may be tapped to enlist: untapped, controlled by the
    /// declaring player, not itself an attacker, with power at least the attacker's.</summary>
    internal static bool CanEnlistWith(MatchState state, PlayerId payer, CardInstanceId attacker, IReadOnlyList<CardInstanceId> attackers, CardInstanceId id) =>
        id != attacker && !attackers.Contains(id)
        && state.Cards.TryGet(id) is { Zone.Kind: ZoneKind.Battlefield, IsTapped: false } card
        && card.Controller == payer && MagicRules.HasCurrentType(state, id, MagicCardTypes.Creature)
        && MagicRules.PowerOf(state, state.Cards.Get(id)) >= MagicRules.PowerOf(state, state.Cards.Get(attacker));

    /// <summary>Validates the declaration's enlist taps, or null when they are legal.</summary>
    internal static string? Error(MatchState state, DeclareAttackersAction attack)
    {
        if (attack.EnlistTaps is not { Count: > 0 } taps) return null;
        var attackers = new HashSet<CardInstanceId>();
        var tappers = new HashSet<CardInstanceId>();
        foreach (var tap in taps)
        {
            if (!attackers.Add(tap.Attacker))
                return "A creature can only enlist once in a declaration.";
            if (!attack.Attackers.Contains(tap.Attacker))
                return "Only a declaring attacker can enlist.";
            if (!Has(state, tap.Attacker))
                return $"{state.Cards.GetDefinition(tap.Attacker).Name} does not have enlist.";
            if (!tappers.Add(tap.Tapped))
                return "A creature can only be tapped to enlist once.";
            if (!CanEnlistWith(state, attack.Player, tap.Attacker, attack.Attackers, tap.Tapped))
                return $"{state.Cards.GetDefinition(tap.Tapped).Name} cannot enlist {state.Cards.GetDefinition(tap.Attacker).Name}.";
        }
        return null;
    }

    /// <summary>Taps the enlisted creature, counters the attacker, and marks it enlisted.</summary>
    internal static void Apply(MatchState state, IEffectRuntime runtime, EnlistTap tap)
    {
        runtime.Tap(tap.Tapped);
        runtime.AddCounter(tap.Attacker, MagicCounters.PlusOnePlusOne, 1);
        if (state.Cards.TryGet(tap.Attacker) is { } attacker)
        {
            var mark = new TurnBoundEffect(Kind, null, state.TurnNumber);
            if (!attacker.TurnBound.Contains(mark)) attacker.TurnBound.Add(mark);
        }
        runtime.Log(FormattableString.Invariant(
            $"{state.Cards.GetDefinition(tap.Attacker).Name} enlisted {state.Cards.GetDefinition(tap.Tapped).Name}."));
    }
}
