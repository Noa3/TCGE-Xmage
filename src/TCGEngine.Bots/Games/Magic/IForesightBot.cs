// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using System.Runtime.CompilerServices;
using TCGEngine.Core;
using TCGEngine.Games.Magic;

namespace TCGEngine.Bots;

/// <summary>
/// A bot that may be handed the whole match to think ahead with: both hands, the order of every library, the random
/// stream. Only a deliberately cheating level declares it (<see cref="BotDifficulty.Ultra"/>).
/// </summary>
/// <remarks>
/// <para>
/// <b>The bot never peeks; its driver decides.</b> A bot's callbacks receive only its own <see cref="PlayerView"/>.
/// A driver (<see cref="BotMatchRunner"/>, the server's match room) asks <see cref="WantsForesight"/> and
/// <see cref="WouldForesee"/>, captures the position with <see cref="MatchForesight.TryCapture"/> and hands it over
/// through <see cref="Foresee"/> right before the ordinary callback for the same position. A bot that is never handed
/// one plays exactly as the level it extends.
/// </para>
/// <para>
/// <b>Server-side only.</b> A <see cref="MatchForesight"/> is never serialised, never put into a view, a replay, a log
/// or a network message, and never handed to anything but the bot seat it was captured for.
/// </para>
/// <para>
/// A wrapper around a bot (a timing or logging decorator) must forward this interface, or its bot silently plays
/// without it.
/// </para>
/// </remarks>
public interface IForesightBot
{
    /// <summary>Whether this bot is to be handed the match at all. Only a deliberately cheating level answers true.</summary>
    bool WantsForesight { get; }

    /// <summary>
    /// Whether the position in this ordinary view is one the bot thinks about. Cheap and read-only: a driver asks it
    /// before it pays for a capture.
    /// </summary>
    bool WouldForesee(PlayerView view);

    /// <summary>
    /// Thinks about the captured position. May run on another thread than the match and outside the driver's lock:
    /// it reads only <paramref name="foresight"/>, never the live match. The conclusion is used by the next ordinary
    /// callback for the same seat, and only when that callback's view still shows the same offers.
    /// </summary>
    void Foresee(MatchForesight foresight);
}

/// <summary>
/// One position of a match, taken for the seat that is about to decide: a snapshot of everything, and where a sandbox
/// for it comes from.
/// </summary>
/// <remarks>
/// Taking one costs a snapshot (about 1-4 ms); the sandbox it is played in is opened once per bot and match
/// (<see cref="MatchSandbox"/>), not per position.
/// </remarks>
public sealed class MatchForesight
{
    private static readonly ConditionalWeakTable<MatchEngine, MatchSandboxSource> Sources = new();

    private MatchForesight(PlayerId seat, int actionCount, MatchSnapshot snapshot, MatchSandboxSource source, CancellationToken stop)
    {
        Seat = seat;
        ActionCount = actionCount;
        Snapshot = snapshot;
        Source = source;
        Stop = stop;
    }

    /// <summary>
    /// Ends the thinking early: the bot plays the best it found so far. A driver that waits on a person (the server's
    /// room) sets a wall-clock limit here; the measuring tools do not, so their games stay the same on every machine.
    /// </summary>
    public CancellationToken Stop { get; }

    /// <summary>The seat this position was captured for.</summary>
    public PlayerId Seat { get; }

    /// <summary>The match's submitted-action count when it was captured; the position's identity for its driver.</summary>
    public int ActionCount { get; }

    internal MatchSnapshot Snapshot { get; }

    internal MatchSandboxSource Source { get; }

    /// <summary>
    /// Captures the current position of <paramref name="match"/> for <paramref name="seat"/>, or returns false when
    /// the match cannot be played out in a sandbox: not a Magic duel, a rules module without isolated snapshots, a view
    /// policy of its own (an XMage table), or a table of more than two players. The caller must hold whatever lock
    /// keeps the match still while this runs.
    /// </summary>
    public static bool TryCapture(MatchEngine match, PlayerId seat, out MatchForesight? foresight) =>
        TryCapture(match, seat, default, out foresight);

    /// <inheritdoc cref="TryCapture(MatchEngine, PlayerId, out MatchForesight?)"/>
    /// <param name="stop">Ends the thinking about this position early (<see cref="Stop"/>).</param>
    public static bool TryCapture(MatchEngine match, PlayerId seat, CancellationToken stop, out MatchForesight? foresight)
    {
        ArgumentNullException.ThrowIfNull(match);
        foresight = null;
        if (match.Rules is not MagicRules || match.State.Players.Count != 2 || match.Outcome is not null) return false;
        if (!match.State.TryGetPlayer(seat, out _)) return false;
        var source = Sources.GetValue(match, MatchSandboxSource.Of);
        if (!source.Usable) return false;
        foresight = new MatchForesight(seat, match.SubmittedActionCount, MatchSnapshotter.Capture(match), source, stop);
        return true;
    }
}
