// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;
using TCGEngine.Games.Magic;

namespace TCGEngine.Bots;

public sealed partial class HeuristicMagicBot
{
    /// <summary>Scores received whole declarations from public battlefield values, not hidden state.</summary>
    public GameAction? DecideBlocks(PlayerView view)
    {
        ArgumentNullException.ThrowIfNull(view);
        if (view.Outcome is not null || view.PendingDecisions.Count != 0) return null;
        // Ultra: the block its lookahead chose for exactly these offers, if any (HeuristicMagicBot.Ultra.cs).
        if (_ultraConclusion is not null && TakeUltraConclusion(view) is DeclareBlockersAction ultra) return ultra;
        // Hard, and Normal in a duel, judge the offers by the combat they produce (HeuristicMagicBot.Hard.cs).
        // At a larger table DecideHardBlocks returns null and the score below decides.
        if (UsesHardCombat && DecideHardBlocks(view) is { } hardBlock) return hardBlock;
        var candidates = view.LegalActions.Where(offer => offer.Action is DeclareBlockersAction block
            && block.Player == view.Viewer && block.Assignments is not null
            && block.Assignments.All(pair => pair is not null && pair.Blocker.IsValid && pair.Attacker.IsValid)
            && block.Assignments.Select(pair => pair.Blocker).Distinct().Count() == block.Assignments.Count).ToArray();
        if (candidates.Length == 0) return null;
        var battlefield = view.Zones.Where(zone => zone.Zone.Kind == ZoneKind.Battlefield).SelectMany(zone => zone.Cards).ToArray();
        var disclosed = battlefield.GroupBy(card => card.Id).Where(group => group.All(card => card.Revealed)).Select(group => group.Key).ToHashSet();
        var observed = view.AllKnownCards.GroupBy(card => card.Id).Where(group => disclosed.Contains(group.Key) && group.Count() == 1)
            .ToDictionary(group => group.Key, group => group.Single());
        CardView? Observed(CardInstanceId id) => observed.GetValueOrDefault(id);
        var attackers = view.AllKnownCards.Where(card => card.DefendingPlayer == view.Viewer
            && Observed(card.Id) is not null).DistinctBy(card => card.Id).ToArray();
        var incoming = attackers.Sum(card => Math.Max(0L, card.Power));
        var life = view.Players.FirstOrDefault(player => player.Id == view.Viewer)?.Life;
        (bool Fatal, long Value) Score(DeclareBlockersAction declaration)
        {
            long score = declaration.Assignments.Count == 0 ? -3 : 0;
            long prevented = 0;
            foreach (var group in declaration.Assignments.GroupBy(pair => pair.Attacker))
            {
                var attacker = Observed(group.Key); var blockers = group.Select(pair => Observed(pair.Blocker)).ToArray();
                if (attacker is not null && attackers.Any(card => card.Id == attacker.Id)
                    && !attacker.Keywords.Contains(MagicKeywords.Trample, StringComparer.Ordinal))
                    prevented += Math.Max(0L, attacker.Power);
                if (attacker is not null && blockers.All(card => card is not null))
                {
                    var attackPower = Math.Max(0L, attacker.Power);
                    var attackToughness = Math.Max(1L, (long)attacker.Toughness - attacker.Damage);
                    var totalPower = blockers.Sum(card => Math.Max(0L, card!.Power));
                    bool Has(CardView card, string keyword) => card.Keywords.Contains(keyword, StringComparer.Ordinal);
                    var deathtouch = Has(attacker, MagicKeywords.Deathtouch);
                    long Lethal(CardView card) => deathtouch ? 1 : Math.Max(1L, (long)card.Toughness - card.Damage);
                    var smallestLethal = blockers.Min(card => Has(card!, MagicKeywords.Indestructible) ? long.MaxValue : Lethal(card!));
                    var canKill = !Has(attacker, MagicKeywords.Indestructible) && (totalPower >= attackToughness
                        || blockers.Any(card => card!.Power > 0 && Has(card, MagicKeywords.Deathtouch)));
                    score += attackPower < smallestLethal ? (canKill ? 10 : 25) : canKill ? 5 : -5;
                    // This is a visible-value heuristic, not a replacement combat rules interpreter.
                    if (attackers.Any(card => card.Id == attacker.Id) && Has(attacker, MagicKeywords.Trample))
                        prevented += Math.Min(attackPower, blockers.Sum(card => Lethal(card!)));
                }
                // Avoid committing additional bodies when the same attack can be stopped by one.
                score -= 4L * (group.Count() - 1);
            }
            return (life is > 0 && incoming - prevented >= life.Value, score);
        }
        var scored = candidates.Select(offer => (Offer: offer, Score: Score((DeclareBlockersAction)offer.Action))).ToArray();
        // Keep visible survival lexicographically ahead of board cost, even on large battlefields.
        var fatal = scored.All(entry => entry.Score.Fatal);
        var best = scored.Where(entry => entry.Score.Fatal == fatal).Max(entry => entry.Score.Value);
        var comparable = scored.Where(entry => entry.Score.Fatal == fatal && (entry.Score.Value == best
            || (_difficulty == BotDifficulty.Casual && entry.Score.Value >= best - 2))).ToArray();
        return comparable[_random.Next(comparable.Length)].Offer.Action;
    }
}
