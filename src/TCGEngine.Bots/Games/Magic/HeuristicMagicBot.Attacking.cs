// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Bots;

public sealed partial class HeuristicMagicBot
{
    /// <summary>Chooses a whole received attack using only disclosed power and the actual defenders' public life.</summary>
    /// <remarks>
    /// An offer may aim its creatures at several players (Magic CR 802: <see cref="DeclareAttackersAction.AttackedPlayers"/>).
    /// Such an attack scores like an attack on the weakest player it attacks, and wins over that attack when it puts a
    /// player in range and lands more of its damage: power beyond a player's life is wasted, power sent to another player
    /// is not. Without a player in range the attack on fewer players wins, so the bot keeps pressing the weakest player as
    /// before. For attacks on one player the score orders the offers exactly as it always did.
    /// </remarks>
    public GameAction? DecideAttacks(PlayerView view)
    {
        ArgumentNullException.ThrowIfNull(view);
        if (view.Outcome is not null || view.PendingDecisions.Count != 0) return null;
        // Ultra: the attack its lookahead chose for exactly these offers, if any (HeuristicMagicBot.Ultra.cs).
        if (_ultraConclusion is not null && TakeUltraConclusion(view) is DeclareAttackersAction ultra) return ultra;
        // Hard, and Normal in a duel, judge the offers against the opponent's public reply
        // (HeuristicMagicBot.Hard.cs). At a larger table DecideHardAttacks returns null and the score below decides.
        if (UsesHardCombat && DecideHardAttacks(view) is { } hardAttack) return hardAttack;
        PlayerViewEntry? Defender(PlayerId? id)
        {
            var entries = view.Players.Where(player => player.Id == id).Take(2).ToArray();
            return entries.Length == 1 && !entries[0].HasLost && entries[0].Id != view.Viewer ? entries[0] : null;
        }
        // The player each creature of an offer attacks: named per creature, else the offer's defender.
        PlayerId TargetOf(DeclareAttackersAction attack, CardInstanceId id) =>
            attack.AttackedPlayers?.FirstOrDefault(entry => entry?.Attacker == id)?.Player ?? attack.Defender;
        var candidates = view.LegalActions.Where(offer => offer.Action is DeclareAttackersAction attack
            && attack.Player == view.Viewer && attack.Attackers is not null
            && attack.Attackers.All(id => id.IsValid) && attack.Attackers.Distinct().Count() == attack.Attackers.Count
            && (attack.Attackers.Count == 0 || attack.Attackers.All(id => Defender(TargetOf(attack, id)) is not null))).ToArray();
        if (candidates.Length == 0) return null;
        var disclosed = view.Zones.Where(zone => zone.Zone.Kind == ZoneKind.Battlefield).SelectMany(zone => zone.Cards)
            .GroupBy(card => card.Id).Where(group => group.All(card => card.Revealed)).Select(group => group.Key).ToHashSet();
        var observed = view.AllKnownCards.GroupBy(card => card.Id).Where(group => disclosed.Contains(group.Key) && group.Count() == 1)
            .ToDictionary(group => group.Key, group => group.Single());
        long PowerOf(CardInstanceId id) => observed.TryGetValue(id, out var card) ? Math.Max(0L, card.Power) : 0;
        (bool Active, bool InRange, long Power, long Pressure, long Spread) Score(DeclareAttackersAction attack)
        {
            if (attack.Attackers.Count == 0) return (false, false, 0, 0, 0);
            var aimed = attack.Attackers.GroupBy(id => TargetOf(attack, id))
                .Select(group => (Defender: Defender(group.Key)!, Power: group.Sum(PowerOf))).ToArray();
            var power = aimed.Sum(target => target.Power);
            // Potential damage is not guaranteed damage: blockers, responses and replacement effects remain authoritative.
            var inRange = aimed.Any(target => target.Power >= target.Defender.Life && target.Power > 0);
            var pressure = -aimed.Min(target => (long)target.Defender.Life);
            var spread = inRange ? aimed.Sum(target => Math.Min(target.Power, Math.Max(0L, target.Defender.Life))) : -aimed.Length;
            return (true, inRange, power, pressure, spread);
        }
        var scored = candidates.Select(offer => (Offer: offer, Score: Score((DeclareAttackersAction)offer.Action))).ToArray();
        var best = scored.Max(entry => entry.Score);
        var comparable = scored.Where(entry => entry.Score == best || (_difficulty == BotDifficulty.Casual
            && entry.Score.Active == best.Active && entry.Score.InRange == best.InRange
            && entry.Score.Pressure == best.Pressure && entry.Score.Power >= best.Power - 2)).ToArray();
        return comparable[_random.Next(comparable.Length)].Offer.Action;
    }
}
