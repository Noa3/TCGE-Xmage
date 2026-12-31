// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>
/// Admission of a match that shares team turns (CR 805.1) and the Two-Headed Giant format's deck rule.
/// </summary>
public sealed partial class MagicRules
{
    /// <summary>Whether this format is played as a Two-Headed Giant game (CR 810; <see cref="MagicTwoHeadedGiant.IsVariant"/>).</summary>
    private static bool IsTwoHeadedGiant(MagicFormat? format) =>
        format is not null && MagicTwoHeadedGiant.IsVariant(format.Name);

    /// <summary>
    /// Admission hook of <see cref="PreflightMatch"/> and <see cref="AdmitMatch"/>: a match whose seats
    /// cannot form the teams that share their turns, or a Two-Headed Giant team whose decks hold more
    /// than four copies of one card between them, is refused before a seed is drawn.
    /// </summary>
    /// <remarks>
    /// The teams are the ones <c>Setup</c> will seat: Two-Headed Giant's (CR 810), the Archenemy team setup's with
    /// more than one hero (CR 904.2), or the option a caller switched on directly. Each gets the card gate.
    /// </remarks>
    private MatchAdmission? RefuseSharedTeamTurnMatch(MatchConfig config, IReadOnlyList<SeatDeck> seats)
    {
        var format = MagicFormat.ByName(config.Options.GetValueOrDefault("format"));
        var twoHeadedGiant = IsTwoHeadedGiant(format);
        var order = seats.Select(seat => seat.Seat).ToArray();
        var archenemyTeams = ArchenemyTeamTurns(format, config.Options, order);
        if (!twoHeadedGiant && archenemyTeams is null && TeamTurns is null)
            return null;

        if (twoHeadedGiant && MagicTwoHeadedGiant.SeatError(order.Length) is { } seatError)
            return MatchAdmission.Refuse(seatError, MatchAdmissionDiagnostic.ForMatch(seatError));

        var turns = twoHeadedGiant ? MagicTwoHeadedGiant.For(order, MagicTwoHeadedGiant.StartingLifeOf(format!.Name)) : archenemyTeams ?? TeamTurns!;
        if (turns.Validate(order) is { } invalid)
            return MatchAdmission.Refuse(
                "The match was refused before it started: its seats cannot form the teams that share their turns.",
                MatchAdmissionDiagnostic.ForMatch(invalid));

        if (RefuseTeamUnsupportedCards(turns, seats) is { } unsupported)
            return unsupported;
        return twoHeadedGiant && MagicTwoHeadedGiant.HasTeamCopyLimit(format!.Name) ? RefuseTeamCopies(turns, seats) : null;
    }

    /// <summary>
    /// The official Two-Headed Giant page: "Only four copies of any non-basic land card are allowed to be
    /// shared between teammates." A team's decks together may hold at most four cards of one English name,
    /// basic lands excepted (CR 205.3i/305.8: the Basic supertype).
    /// </summary>
    /// <remarks>
    /// The team limit is the four-of rule across a team, so a card whose own text replaces that rule
    /// (<see cref="MagicDeckCopyLimit"/>, CR 100.2a) replaces it here too: "any number" is not limited, and a number
    /// ("up to seven cards named Seven Dwarves") is what the team may share. This is the engine's reading; the
    /// official page names only the four.
    /// </remarks>
    private MatchAdmission? RefuseTeamCopies(MagicTeamTurns turns, IReadOnlyList<SeatDeck> seats)
    {
        var diagnostics = new List<MatchAdmissionDiagnostic>();
        var printedLimitBroken = false;
        foreach (var team in turns.Teams)
        {
            var decks = seats.Where(seat => team.Players.Contains(seat.Seat)).ToArray();
            var limits = new Dictionary<string, int?>(StringComparer.OrdinalIgnoreCase);
            var perDeck = decks.ToDictionary(seat => seat.Seat, seat => seat.Cards
                .Select(id => _pool.Find(id) is { } definition
                    ? (definition.Name, Basic: MagicBasicLands.Is(definition), Printed: MagicDeckCopyLimit.Of(definition))
                    : (Name: id, Basic: false, Printed: (PrintedCopyLimit?)null))
                .Where(card => !card.Basic)
                .Select(card =>
                {
                    limits.TryAdd(card.Name, card.Printed is { } printed ? printed.Maximum : MagicTwoHeadedGiant.MaxCopiesPerTeam);
                    return card.Name;
                })
                .GroupBy(name => name, StringComparer.OrdinalIgnoreCase)
                .ToDictionary(group => group.Key, group => group.Count(), StringComparer.OrdinalIgnoreCase));
            var totals = perDeck.Values.SelectMany(counts => counts)
                .GroupBy(pair => pair.Key, StringComparer.OrdinalIgnoreCase)
                .Select(group => (Name: group.Key, Copies: group.Sum(pair => pair.Value), Limit: limits[group.Key]))
                .Where(total => total.Limit is { } limit && total.Copies > limit)
                .ToArray();
            foreach (var (name, copies, limit) in totals)
            {
                printedLimitBroken |= limit != MagicTwoHeadedGiant.MaxCopiesPerTeam;
                foreach (var seat in decks)
                    if (perDeck[seat.Seat].GetValueOrDefault(name) is > 0 and var own)
                        diagnostics.Add(MatchAdmissionDiagnostic.ForDeck(seat.Seat, seat.DeckId,
                            $"{seat.Seat} ({seat.DisplayName}) deck '{seat.DeckId}': {own} of the team's {copies} copies of {name}."));
            }
        }

        return diagnostics.Count == 0 ? null : MatchAdmission.Refuse(
            printedLimitBroken
                ? "The match was refused before it started: a Two-Headed Giant team's decks hold more cards of one name between them than that card's own text allows."
                : "The match was refused before it started: a Two-Headed Giant team's decks hold more than four copies of one card between them.",
            diagnostics.ToArray());
    }
}
