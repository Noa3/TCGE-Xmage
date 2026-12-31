// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>
/// Two-Headed Giant Commander's own loss: "A team loses when they take 21 or more damage from a single commander"
/// (official Two-Headed Giant page, Commander).
/// </summary>
/// <remarks>
/// <para>
/// <b>Per team, per commander.</b> The page counts what the team takes, so the damage one commander dealt to either
/// player of a team is added up; a player who alone took 21 is already part of that sum (and loses for the team by
/// CR 903.10a and 810.8a anyway). Two different commanders are never added together (CR 903.10a "the same
/// commander"; CR 702.124d for partners).
/// </para>
/// <para>
/// <b>Combat damage.</b> The page summarises the Commander rule in one line; CR 903.10a and 704.6c, which define that
/// rule, count combat damage, and <see cref="CommanderRules.RecordDamageTaken"/> records exactly that. A drain from a
/// commander's ability is life loss for the shared total (CR 810.9), not commander damage.
/// </para>
/// <para>
/// A state-based action like CR 704.6c, checked with the others; a player the rules keep from losing keeps the team
/// in the game (<see cref="PreventsTeamLoss"/>, CR 810.8a).
/// </para>
/// </remarks>
public sealed partial class MagicRules
{
    /// <summary>The page's number: 21 damage from a single commander.</summary>
    public const int TeamCommanderDamageLimit = CommanderRules.CommanderDamageLimit;

    /// <summary>Each team's commander damage per commander in a Two-Headed Giant Commander game; empty otherwise.</summary>
    public IReadOnlyList<(IReadOnlyList<PlayerId> Team, CardInstanceId Commander, int Damage)> TeamCommanderDamage()
    {
        if (Commander is null || TeamTurns is not { } turns || !MagicTwoHeadedGiant.IsCommander(Format?.Name))
            return Array.Empty<(IReadOnlyList<PlayerId>, CardInstanceId, int)>();
        var damage = Commander.CommanderDamage.ToArray();
        return turns.Teams
            .SelectMany(team => damage
                .Where(entry => team.Players.Contains(entry.Opfer))
                .GroupBy(entry => entry.Commander)
                .Select(group => (Team: team.Players, Commander: group.Key,
                    Damage: (int)Math.Min(int.MaxValue, group.Sum(entry => (long)entry.Schaden)))))
            .ToArray();
    }

    /// <summary>State-based action hook: every player of a team that took 21 from one commander loses.</summary>
    private void ApplyTeamCommanderDamageLoss(MatchState state, IEffectRuntime runtime, List<string> applied)
    {
        foreach (var (team, _, damage) in TeamCommanderDamage())
        {
            if (damage < TeamCommanderDamageLimit)
                continue;
            if (team.Any(member => state.Player(member).HasLost) || team.Any(member => PreventsTeamLoss(state, member)))
                continue;
            foreach (var member in team)
            {
                var player = state.Player(member);
                runtime.PlayerLost(member, "Their team took 21 or more combat damage from one commander (Two-Headed Giant Commander).");
                applied.Add($"{player.DisplayName} lost (team commander damage).");
            }
        }
    }
}
