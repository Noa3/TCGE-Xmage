// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Bots;

/// <summary>
/// Hard's race judgement for attacks: the clocks each way, read from public power, life and blockers, and
/// what the own deck plan does with them.
/// </summary>
/// <remarks>
/// <para>
/// A clock is the number of turns a side needs to take the other side's life with the creatures it has on
/// the battlefield now, if nothing were blocked. The seat that attacks this turn is ahead when its clock is
/// not longer than the opponent's, because it strikes first.
/// </para>
/// <para>
/// The plan only reweighs the attack judgement of <see cref="DecideHardAttacks"/>: an aggro plan that is
/// ahead values damage more and its own attacker less (a trade keeps its lead); a control plan that is
/// behind values the swing back more (it keeps its blockers home). Midrange, and every level without a
/// plan, keeps the neutral weights.
/// </para>
/// </remarks>
public sealed partial class HeuristicMagicBot
{
    // Aggro ahead in the race: a point of damage counts half again as much...
    private const double AggroAheadDamage = 1.5;
    // ...and losing an attacker in a trade costs three quarters of its value.
    private const double AggroAheadLoss = 0.75;
    // Control behind in the race: the swing back it would face counts twice.
    private const double ControlBehindSwing = 2.0;
    // A side without power on the battlefield never kills: its clock is this many turns.
    private const int NoClock = 99;

    /// <summary>Multipliers on the attack judgement: damage dealt, own attacker lost, swing back taken.</summary>
    private readonly record struct HardRace(double Damage, double Loss, double Swing)
    {
        public static HardRace Neutral => new(1, 1, 1);
    }

    /// <summary>Turns to take <paramref name="life"/> with this power each turn.</summary>
    private static int HardClock(int life, int power) =>
        life <= 0 ? 0 : power <= 0 ? NoClock : (life + power - 1) / power;

    /// <summary>The plan's weights for this board.</summary>
    private HardRace HardRaceWeights(IReadOnlyList<HardUnit> mine, IReadOnlyList<HardUnit> theirs, PlayerViewEntry me,
        PlayerViewEntry opponent)
    {
        var plan = _ownDeckPlan!.Kind;
        if (plan == MagicDeckPlanKind.Midrange) return HardRace.Neutral;
        var myClock = HardClock(opponent.Life, mine.Where(unit => !unit.Defender).Sum(unit => unit.Hit));
        var theirClock = HardClock(me.Life, theirs.Where(unit => !unit.Defender).Sum(unit => unit.Hit));
        var ahead = myClock <= theirClock;
        return plan switch
        {
            MagicDeckPlanKind.Aggro when ahead => new HardRace(AggroAheadDamage, AggroAheadLoss, 1),
            MagicDeckPlanKind.Control when !ahead => new HardRace(1, 1, ControlBehindSwing),
            _ => HardRace.Neutral,
        };
    }
}
