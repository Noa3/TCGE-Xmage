// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>
/// Supervillain Rumble (CR 904.12): a free-for-all in which every player is an archenemy with their own scheme deck. The
/// attack multiple players option is used (CR 904.12a, 802; <see cref="AttacksMultiplePlayers"/>) and no other multiplayer
/// option; every player is an archenemy (904.12b) who starts with 40 life (the official Archenemy and Archenemy Commander
/// pages: "Each player starts with 40 life", "40 life as usual for Commander") and sets a scheme in motion at the beginning
/// of each of their precombat main phases (904.9); the starting player is randomly determined (904.12c) and, as in any
/// multiplayer game other than Two-Headed Giant, does not skip their first draw step (CR 103.8c).
/// </summary>
/// <remarks>
/// The seats keep the room's order, which is the turn order (CR 103.1: it proceeds from the starting player); only the
/// starting player is drawn. The draw comes from the match's random source before any library is shuffled, so the same
/// seed starts the same player and a replay starts where the game started.
/// </remarks>
public sealed partial class MagicRules
{
    /// <summary>
    /// Setup hook after the default first player was set: in a Supervillain Rumble game a random player starts
    /// (CR 904.12c, 103.1) and nobody skips their first draw step (CR 103.8c). Every other game is left as it is.
    /// </summary>
    private void BeginSupervillainRumble(MatchState state, MatchConfig config, IRandomSource rng, IEffectRuntime runtime)
    {
        if (!IsArchenemyGame || MagicArchenemy.TrySetupOf(config.Options) != ArchenemySetup.SupervillainRumble
            || MagicArchenemy.SetupRefusal(ArchenemySetup.SupervillainRumble, state.Players.Count) is not null)
            return;
        var first = state.Players[rng.NextUnbiasedInt(state.Players.Count)];
        state.ActivePlayer = first.Id;
        state.PriorityPlayer = first.Id;
        state.PriorityChainStart = first.Id;
        state.StartedWithPriority = first.Id;
        state.SkipFirstDraw = false;
        runtime.Log($"{first.DisplayName} is chosen at random to take the first turn.");
    }
}
