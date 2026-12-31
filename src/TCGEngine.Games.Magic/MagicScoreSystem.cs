// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>
/// Magic's score: a life total that is public, starts where the format says, falls at 0, and
/// rises when an effect says so.
/// </summary>
/// <remarks>
/// The whole of Magic's scoring is here, which sounds too small to be a type until the next game
/// asks for a different answer. One game counts life points *and* prizes and a deck-out that is not a
/// loss; another has prizes and no life at all. None of that belongs in the core, and all of
/// it belongs in a place the engine can ask.
/// </remarks>
public sealed class MagicScoreSystem : IScoreSystem
{
    /// <summary>User-requested house-rule limit; excess life gain is discarded.</summary>
    public const int MaximumLife = 1_000_000;

    private readonly int _defaultStarting;

    /// <param name="defaultStarting">Used when a config gives no starting total: 20 for a duel (CR 210.1).</param>
    public MagicScoreSystem(int defaultStarting = 20)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(defaultStarting);
        _defaultStarting = Math.Min(defaultStarting, MaximumLife);
    }

    public string Id => "magic.life";

    public string DisplayName => "Life total";

    /// <summary>Every player can see every other life total, and always has been able to (CR 210.3).</summary>
    public bool IsPublic => true;
    public bool SupportsLifeGainPresentation => true;

    public int StartingScore => _defaultStarting;

    public int ScoreOf(MatchState state, PlayerId player) => state.Player(player).Life;

    public int ChangeScore(MatchState state, PlayerId player, int delta)
    {
        var p = state.Player(player);
        var before = p.Life;

        // Keep negative life; widened arithmetic prevents wraparound in either direction.
        // The lower bound is the existing signed storage limit, not a zero-life floor.
        p.Life = (int)Math.Clamp((long)before + delta, int.MinValue, MaximumLife);
        return p.Life;
    }

    /// <summary>CR 704.5a, subject to active effects that prohibit losing at zero or negative life.</summary>
    public bool IsDefeated(MatchState state, PlayerId player) =>
        (state.Player(player).Life <= 0 || PoisonDamage.PoisonOf(state, player) >= PoisonDamage.LosingPoison)
        && !MagicLossProtection.PreventsGameLoss(state, player);

    public string? DefeatReason(MatchState state, PlayerId player) =>
        !IsDefeated(state, player) ? null
        : state.Player(player).Life <= 0 ? "Life total reached 0 or less"
        : "Ten or more poison counters"; // CR 704.5c
}
