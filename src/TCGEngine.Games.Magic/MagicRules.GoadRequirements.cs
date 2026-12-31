// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>
/// Goad combat requirement (CR 701.15b, 508.1d): a goaded creature attacks each combat if able and attacks a
/// player other than the player who caused it to be goaded if able. The "attacks each combat if able" half
/// joins <see cref="AttackRequirement"/> and encore tokens in the declaration loops; the target restriction
/// is checked per declared goaded attacker against every defender it could legally attack without a cost.
/// </summary>
public sealed partial class MagicRules
{
    private bool RequiresAttackDeclaration(MatchState state, CardInstance creature) =>
        AttackRequirement.Of(state.Cards.GetDefinition(creature.Id))
        || StaticCreatureGrants.Restricts(state, creature, program => program.MustAttack)
        || GraveyardTokenCopyEffect.MustAttack(state, creature)
        || Goad.RequiresAttack(state, creature)
        || NextCombatAttack.Requires(state, creature);

    /// <summary>
    /// CR 508.1d / 701.15b: a declared goaded attacker must choose a player that satisfies as many of its
    /// goaders as possible. Each goader is satisfied by attacking any player other than that goader; when
    /// several goaders exist and no single defender satisfies all, a defender satisfying the most is required.
    /// A planeswalker attack satisfies none of those "attacks a player other than ..." requirements, but is
    /// allowed when no legal player attack satisfies one either.
    /// </summary>
    private string? GoadTargetRequirementError(MatchState state, DeclareAttackersAction attack,
        IReadOnlyDictionary<CardInstanceId, PlayerId> targets, IEnumerable<PlayerId> defenders)
    {
        var aimedAtPermanents = (attack.AttackedPermanents ?? []).Where(entry => entry is not null)
            .Select(entry => entry.Attacker).ToHashSet();
        foreach (var id in attack.Attackers)
        {
            if (state.Cards.TryGet(id) is not { } creature || !Goad.RequiresAttack(state, creature))
                continue;
            var goaders = Goad.Goaders(state, creature);
            var best = int.MinValue;
            foreach (var defender in defenders)
            {
                bool taxed;
                try { taxed = AttackTaxOf(state, defender) is not null; }
                catch (OverflowException) { taxed = true; }
                if (taxed)
                    continue;
                var alone = new DeclareAttackersAction
                {
                    Player = attack.Player,
                    Defender = defender,
                    Attackers = [creature.Id],
                };
                if (!ValidateAttack(state, alone, requirements: false).Accepted)
                    continue;
                best = Math.Max(best, goaders.Count(goader => goader != defender));
            }
            if (best == int.MinValue)
                continue;
            var current = aimedAtPermanents.Contains(creature.Id)
                ? -1
                : targets.TryGetValue(creature.Id, out var targetPlayer)
                    ? goaders.Count(goader => goader != targetPlayer)
                    : -1;
            if (current >= 0 ? best > current : best > 0)
                return $"{state.Cards.GetDefinition(creature.Id).Name} must attack a player other than its goader if able.";
        }
        return null;
    }
}
