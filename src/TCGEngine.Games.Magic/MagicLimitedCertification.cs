// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>
/// Which printings a Magic match would admit, asked of the module's own admission rather than of a list.
/// </summary>
/// <remarks>
/// <para>
/// <b>Why Limited needs this.</b> A constructed player chooses their cards and learns at the lobby when one is
/// not implemented. A booster is dealt at random: a pack that contained a card the module refuses would hand the
/// player a pool from which no legal match can be built. So a pack may only be drawn from cards this module
/// certifies, and "certifies" has exactly one meaning in this module - what
/// <see cref="ClosedDomainAdmission"/> admits before a match starts.
/// </para>
/// <para>
/// <b>The verdict is the admission's own, per card.</b> Every candidate becomes a one-card seat deck whose deck
/// id is the card id, and the admission is run once over all of them. A refused card is the deck id of a
/// diagnostic - the structured field the admission already fills for every deck it refuses, never a parse of
/// its prose. A card that is certified but can bring in a card outside the domain (a token generator whose token
/// is not admitted) is refused here exactly as it would be at the table.
/// </para>
/// <para>
/// The answer depends on the pool and on the rules this build implements, not on data: a later build that runs
/// more cards offers more of each set, and the same seed then deals different packs. That is stated to the
/// player with the pack (<see cref="MagicBoosters.CollationNotice"/>).
/// </para>
/// </remarks>
public static class MagicLimitedCertification
{
    /// <summary>The ids among <paramref name="definitionIds"/> that a match on this pool would admit.</summary>
    public static IReadOnlySet<string> Admissible(MagicCardPool pool, IEnumerable<string> definitionIds)
    {
        ArgumentNullException.ThrowIfNull(pool);
        ArgumentNullException.ThrowIfNull(definitionIds);

        var ids = definitionIds.Where(id => !string.IsNullOrWhiteSpace(id)).Distinct(StringComparer.Ordinal).ToArray();
        if (ids.Length == 0)
            return new HashSet<string>(StringComparer.Ordinal);

        // One seat per card: the diagnostics name the deck they are about, and the deck is the card.
        var seats = ids.Select((id, index) => new SeatDeck(new PlayerId(index), "limited-certification", id, new[] { id }))
            .ToArray();
        var config = new MatchConfig { Players = Array.Empty<PlayerConfig>() };
        var verdict = ClosedDomainAdmission.Certify(pool.SharedPool, config, seats).Verdict;

        var refused = verdict.Diagnostics
            .Select(diagnostic => diagnostic.DeckId)
            .OfType<string>()
            .ToHashSet(StringComparer.Ordinal);
        return ids.Where(id => !refused.Contains(id)).ToHashSet(StringComparer.Ordinal);
    }

    private static readonly MagicTeamTurns TwoHeadedGiantTeams =
        MagicTwoHeadedGiant.For(Enumerable.Range(0, MagicTwoHeadedGiant.Teams * MagicTwoHeadedGiant.PlayersPerTeam).Select(seat => new PlayerId(seat)).ToArray());

    /// <summary>
    /// Whether a certified card is also run at this table: a Two-Headed Giant match refuses the cards the shared team
    /// turns card gate names (<see cref="MagicTeamCardGate"/>, CR 805/810), so its packs never hold one.
    /// </summary>
    /// <remarks>
    /// The duel table is the one-card admission itself. At the Commander free-for-all table a card also needs a known
    /// colour identity (<see cref="MagicColorIdentity"/>), because every Commander Draft deck is checked against its
    /// commander's (CR 903.5c-d) and a card without one could never be played; and it must pass the free-for-all admission
    /// gate of the attack multiple players option (<see cref="MagicMultiplayerAttackCardGate"/>, CR 802), because a pod of
    /// three to five plays that option and refuses such a card when its match is admitted - a pack holding one would deal a
    /// pod that never starts.
    /// </remarks>
    public static bool PassesTable(MagicCardPool pool, string definitionId, LimitedTable table)
    {
        ArgumentNullException.ThrowIfNull(pool);
        return table switch
        {
            LimitedTable.TwoHeadedGiant => pool.Find(definitionId) is { } definition
                && MagicTeamCardGate.RefusedPhrase(definition, TwoHeadedGiantTeams) is null,
            LimitedTable.CommanderFreeForAll => pool.Find(definitionId) is { } definition
                && MagicColorIdentity.Of(definition.Name) is not null
                && MagicMultiplayerAttackCardGate.RefusedPhrase(definition) is null,
            _ => true,
        };
    }
}
