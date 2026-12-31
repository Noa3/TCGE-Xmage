// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

namespace TCGEngine.Games.Magic;

/// <summary>
/// One booster draft as the rules describe it: three rounds, each player opens a pack, takes cards, passes the rest,
/// left in the first and third round and right in the second (CR 905.1a-b, 903.13b-c; the Booster Draft and
/// Pick-Two Draft pages).
/// </summary>
/// <remarks>
/// <para>
/// <b>Seats and directions.</b> Seat indexes run clockwise around the table, so "left" is the next seat
/// (<c>seat + 1</c>) and "right" the previous one. A pack someone passed waits in the receiving seat's queue until
/// that seat has finished the pack in front of it - the order every player sees their packs in is the same as at a
/// table where everybody picks at once, so a fast player never changes what a slow one is offered.
/// </para>
/// <para>
/// <b>Picks per pass.</b> One for a booster draft, two for Pick-Two and Commander Draft ("drafts two cards ...
/// then passes the remaining cards"). A pack with fewer cards left than that is taken whole by the player it reaches.
/// A round ends when every pack of it is empty; the next round's packs are opened only then.
/// </para>
/// <para>
/// <b>Hidden information (CR 905.1c, 903.13d).</b> A player may look only at the pack they are drafting from and
/// at the cards they have drafted. The class keeps that boundary by construction: the only reads are per seat
/// (<see cref="PackInFrontOf"/>, <see cref="Picks"/>), and what anyone else may learn is a count
/// (<see cref="PacksWaiting"/>).
/// </para>
/// <para>
/// Not thread-safe; the owning event serialises access.
/// </para>
/// </remarks>
public sealed class MagicDraft
{
    private readonly IReadOnlyList<IReadOnlyList<IReadOnlyList<LimitedCard>>> _packs;
    private readonly List<List<LimitedCard>>[] _queues;
    private readonly List<LimitedCard>[] _picks;
    private readonly int[] _roundPicks;

    /// <param name="packs">The pack each seat opens, per round: <c>packs[round][seat]</c>.</param>
    /// <param name="picksPerPass">Cards taken from a pack before it is passed.</param>
    public MagicDraft(IReadOnlyList<IReadOnlyList<IReadOnlyList<LimitedCard>>> packs, int picksPerPass)
    {
        ArgumentNullException.ThrowIfNull(packs);
        if (packs.Count == 0 || packs[0].Count < 2)
            throw new ArgumentException("A draft needs at least one round and two seats.", nameof(packs));
        if (packs.Any(round => round.Count != packs[0].Count))
            throw new ArgumentException("Every round needs one pack per seat.", nameof(packs));
        ArgumentOutOfRangeException.ThrowIfLessThan(picksPerPass, 1);

        _packs = packs;
        PicksPerPass = picksPerPass;
        Seats = packs[0].Count;
        _queues = Enumerable.Range(0, Seats).Select(_ => new List<List<LimitedCard>>()).ToArray();
        _picks = Enumerable.Range(0, Seats).Select(_ => new List<LimitedCard>()).ToArray();
        _roundPicks = new int[Seats];
        Round = 0;
        OpenNextRound();
    }

    public int Seats { get; }
    public int Rounds => _packs.Count;
    public int PicksPerPass { get; }

    /// <summary>The round being drafted, from 1; <see cref="Rounds"/> + 1 once the draft is complete.</summary>
    public int Round { get; private set; }

    public bool IsComplete => Round > Rounds;

    /// <summary>Picks so far, over the whole draft.</summary>
    public int PickNumber { get; private set; }

    /// <summary>Whether packs move to the next seat (left) in the current round: rounds 1 and 3 (CR 905.1b).</summary>
    public bool PassesLeft => Round % 2 == 1;

    /// <summary>The seat a pack goes to from <paramref name="seat"/> in <paramref name="round"/>.</summary>
    public static int PassTarget(int seat, int round, int seats) =>
        round % 2 == 1 ? (seat + 1) % seats : (seat - 1 + seats) % seats;

    /// <summary>The pack this seat drafts from now, or null while it waits for one.</summary>
    public IReadOnlyList<LimitedCard>? PackInFrontOf(int seat) =>
        _queues[seat].Count == 0 ? null : _queues[seat][0];

    /// <summary>Packs waiting for this seat, the one in front of it included. Public: a table can see the piles.</summary>
    public int PacksWaiting(int seat) => _queues[seat].Count;

    /// <summary>
    /// Which pick of the current round the pack in front of this seat is (from 1), or 0 while the seat waits for a pack.
    /// A seat sees its packs in the order the whole table would (see the class remarks), so this is also how many
    /// times the pack has been picked from before, plus one. Read only, for the table's caption ("Pack 1 · Pick 2").
    /// </summary>
    public int PickInRound(int seat) => PackInFrontOf(seat) is null ? 0 : _roundPicks[seat] + 1;

    /// <summary>Cards this seat has drafted, in pick order.</summary>
    public IReadOnlyList<LimitedCard> Picks(int seat) => _picks[seat];

    /// <summary>How many cards this seat must take from the pack in front of it, zero while it has none.</summary>
    public int PicksRequired(int seat) =>
        PackInFrontOf(seat) is { } pack ? Math.Min(PicksPerPass, pack.Count) : 0;

    /// <summary>Takes cards from the pack in front of a seat and passes the rest; returns why not, or null.</summary>
    public string? TryPick(int seat, IReadOnlyList<string> cardIds)
    {
        ArgumentNullException.ThrowIfNull(cardIds);
        if (PickRefusal(seat, cardIds) is { } refusal)
            return refusal;

        var chosen = cardIds.Select(id => _queues[seat][0].First(card => string.Equals(card.CardId, id, StringComparison.Ordinal))).ToList();
        var queue = _queues[seat];
        var current = queue[0];
        queue.RemoveAt(0);
        foreach (var card in chosen)
            current.Remove(card);
        _picks[seat].AddRange(chosen);
        _roundPicks[seat]++;
        PickNumber++;

        if (current.Count > 0)
            _queues[PassTarget(seat, Round, Seats)].Add(current);

        if (_queues.All(waiting => waiting.Count == 0))
            OpenNextRound();
        return null;
    }

    /// <summary>Why this pick is not legal now (CR 905.1a, 903.13b), or null when it is.</summary>
    public string? PickRefusal(int seat, IReadOnlyList<string> cardIds)
    {
        ArgumentNullException.ThrowIfNull(cardIds);
        if (seat < 0 || seat >= Seats)
            return "There is no such seat at this draft.";
        if (IsComplete)
            return "The draft is over.";
        if (PackInFrontOf(seat) is not { } pack)
            return "You have no pack in front of you yet.";

        var required = Math.Min(PicksPerPass, pack.Count);
        if (cardIds.Count != required)
        {
            if (required == 1)
                return "Pick exactly one card from the pack in front of you.";
            return $"Pick exactly {required} cards from the pack in front of you.";
        }

        if (cardIds.Distinct(StringComparer.Ordinal).Count() != cardIds.Count)
            return "The same card cannot be picked twice.";
        if (cardIds.Any(id => pack.All(card => !string.Equals(card.CardId, id, StringComparison.Ordinal))))
            return "That card is not in the pack in front of you.";
        return null;
    }

    private void OpenNextRound()
    {
        Round++;
        Array.Clear(_roundPicks);
        if (IsComplete)
            return;
        for (var seat = 0; seat < Seats; seat++)
            _queues[seat].Add(_packs[Round - 1][seat].ToList());
    }
}
