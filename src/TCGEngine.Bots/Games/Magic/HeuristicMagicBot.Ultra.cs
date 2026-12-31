// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;
using TCGEngine.Games.Magic;

namespace TCGEngine.Bots;

/// <summary>
/// The <see cref="BotDifficulty.Ultra"/> lookahead: Hard, plus a sandbox of the whole match in which whole lines of
/// play are tried for its own seat while Hard plays the opponent (<see cref="MatchSandbox"/>).
/// </summary>
/// <remarks>
/// <para>
/// <b>Openly a cheat.</b> The sandbox stands on a snapshot of the match: both hands, both libraries in order, the random
/// stream. A line played there is a forecast by the real rules; against Hard it is exact for as long as the opponent
/// plays like Hard, against a person a good guess. The bot never takes that snapshot itself: its driver hands it over
/// (<see cref="IForesightBot"/>), and without one every branch here is skipped and Ultra is Hard.
/// </para>
/// <para>
/// <b>A plan, not a move.</b> Since a forecast is exact, one line that wins anywhere is a won game. The bot keeps the
/// best line found as its plan - every own decision on it with the offer the line played there - and follows it while
/// the match stays on the forecast. While the plan does not win, every searched decision spends its step budget on more
/// whole lines from the current position: first Hard itself, then a portfolio of own-seat styles for the rest of the
/// game (<see cref="UltraStyle"/>), then the same styles with seeded random deviations, likelier in the nearer own
/// turns. A line replaces the plan only when it judges better by <see cref="UltraMargin"/>; a winning plan ends the
/// search.
/// </para>
/// <para>
/// <b>Budget by steps, not by the clock.</b> Every limit counts sandbox steps, so the same seed gives the same game on
/// any machine and thread count. Only real decisions are searched: an offered cast or play, a non-mana activation, a
/// choice of attacks or blocks.
/// </para>
/// </remarks>
public sealed partial class HeuristicMagicBot : IForesightBot
{
    /// <summary>Candidates per decision a random deviation picks from, Hard's own choice included.</summary>
    internal int UltraCandidates { get; init; } = 6;

    /// <summary>Sandbox steps one line may take; a line cut there is judged by <see cref="UltraJudge"/>.</summary>
    public int UltraLineSteps { get; init; } = 1500;

    /// <summary>
    /// Sandbox steps added to the bank at every searched decision. A line starts only while the bank is positive and
    /// then runs out; what it overdraws is repaid by the next decisions, so the mean per searched decision stays near
    /// this number.
    /// </summary>
    public int UltraBudget { get; init; } = 300;

    /// <summary>The bank never holds more than this many decisions' budgets.</summary>
    internal int UltraBankCap { get; init; } = 2;

    /// <summary>How much better a line must judge than the plan to replace it.</summary>
    internal double UltraMargin { get; init; } = 1.0;

    /// <summary>Chance of a random deviation at an own decision in the line's first own turn; it halves, thirds... later.</summary>
    internal double UltraEpsilon { get; init; } = 0.35;

    private const double UltraWin = 10_000;

    private MatchSandbox? _ultraSandbox;
    private MatchSandboxSource? _ultraSource;
    private Dictionary<PlayerId, MagicDeckPlan>? _ultraPlans;
    private UltraConclusion? _ultraConclusion;
    private UltraPlan? _ultraPlan;
    private long _ultraBank;
    private int _ultraLineNumber;
    private int _ultraEpisodeLines;
    private bool _ultraStanding;

    /// <summary>The offer the search chose, bound to the offers it was chosen from.</summary>
    private sealed record UltraConclusion(PlayerId Seat, int Turn, string Phase, string[] Offers, int Chosen);

    /// <summary>
    /// The own seat's style for the rest of a line. Each departs from Hard in one kind of decision and plays Hard in
    /// every other.
    /// </summary>
    internal enum UltraStyle
    {
        /// <summary>Hard's own choice everywhere.</summary>
        Hard,
        /// <summary>Attacks with the most creatures offered.</summary>
        AllIn,
        /// <summary>Never blocks: races.</summary>
        NoBlocks,
        /// <summary>Blocks with as many creatures as offered.</summary>
        BlockAll,
        /// <summary>Where Hard would pass with a play on offer, plays the first one: spends mana at once.</summary>
        Spend,
        /// <summary>On the opponent's turn passes where Hard would cast: keeps tricks and counters.</summary>
        Keep,
        /// <summary>Never attacks while the opponent has an untapped creature: holds the board back.</summary>
        HoldBack,
    }

    private static readonly UltraStyle[] UltraPortfolio = Enum.GetValues<UltraStyle>();

    /// <summary>What the searches cost and changed, for the measurement tool. Never read by a decision.</summary>
    public sealed class UltraCounters
    {
        public int Searched;
        public int Changed;
        public long Steps;
        public int Lines;
        public int Unstood;
        public int OnForecast;
        /// <summary>Times the bot found itself off a plan it had (the match did not follow the forecast).</summary>
        public int OffForecast;
        /// <summary>Times the bot was off a plan that forecast a win.</summary>
        public int OffWinningForecast;
        /// <summary>Searches that began on a plan that does not win (a lost forecast), counted once per plan.</summary>
        public int LostEpisodes;
        /// <summary>For every lost forecast turned into a winning plan: the lines tried for it.</summary>
        public List<int> TurnedAfterLines { get; } = [];
        /// <summary>Whether a winning plan was ever held in this match.</summary>
        public bool EverWinning;
    }

    /// <summary>Counters of this bot's searches; never read by a decision.</summary>
    public UltraCounters UltraStats { get; } = new();

    /// <summary>Diagnostics only (the probe tool): one line per search. It names hidden cards, so never a session's.</summary>
    public Action<string>? UltraTrace { get; set; }

    /// <inheritdoc />
    public bool WantsForesight => _difficulty == BotDifficulty.Ultra;

    /// <inheritdoc />
    public bool WouldForesee(PlayerView view)
    {
        ArgumentNullException.ThrowIfNull(view);
        if (!WantsForesight || view.Outcome is not null || view.PendingDecisions.Count != 0) return false;
        if (view.Players.Count != 2 || HardSingleOpponent(view) is null) return false;
        return UltraKind(view) is not null;
    }

    /// <summary>The kind of real decision the view's own offers make, or null when there is nothing to search.</summary>
    private static string? UltraKind(PlayerView view)
    {
        var own = view.LegalActions.Where(offer => offer.Action.Player == view.Viewer && offer.Action is not ConcedeAction).ToArray();
        if (own.Any(offer => offer.Action is DeclareAttackersAction))
            return own.Count(offer => offer.Action is DeclareAttackersAction) >= 2 ? "attack" : null;
        if (own.Any(offer => offer.Action is DeclareBlockersAction))
            return own.Count(offer => offer.Action is DeclareBlockersAction) >= 2 ? "block" : null;
        if (own.Any(offer => offer.Action is AssignCombatDamageAction)) return null;
        if (view.PriorityPlayer != view.Viewer) return null;
        return own.Any(UltraRealOffer) ? "action" : null;
    }

    /// <summary>A cast, a play or an activation that makes no mana: something a player decides, not funds.</summary>
    private static bool UltraRealOffer(LegalAction offer) =>
        offer.Action is PlayCardAction || offer.Action is ActivateAbilityAction && offer.ResourceGain is not { Count: > 0 };

    /// <inheritdoc />
    public void Foresee(MatchForesight foresight)
    {
        ArgumentNullException.ThrowIfNull(foresight);
        _ultraConclusion = null;
        if (!WantsForesight) return;
        var sandbox = UltraSandbox(foresight);
        _ultraStanding = false;
        if (sandbox is null || !sandbox.TryStand(foresight.Snapshot, out _)) { UltraStats.Unstood++; return; }
        _ultraStanding = true;
        var seat = foresight.Seat;
        var view = sandbox.View(seat);
        if (!WouldForesee(view)) { UltraTrace?.Invoke($"turn {view.TurnNumber} {view.Phase}: the sandbox view is no decision"); return; }
        var here = UltraFingerprint(foresight.Snapshot);

        // On the plan: it goes on from here. Off it: the search starts again from here.
        var plan = _ultraPlan;
        var at = plan?.Checkpoints.FindIndex(checkpoint => checkpoint.Fingerprint == here) ?? -1;
        if (plan is not null && at >= 0)
        {
            UltraStats.OnForecast++;
            plan = plan with { Checkpoints = plan.Checkpoints.GetRange(at, plan.Checkpoints.Count - at) };
        }
        else
        {
            // The plan's first checkpoint is the decision it was made at; the next one is where the match was expected.
            if (plan is not null && UltraTrace is not null && plan.Checkpoints.Count > 1 && plan.Checkpoints[1].Json is { } expected)
            {
                // Where the forecast and the match first differ, past the bookkeeping and the event history.
                expected = UltraState(expected);
                var actual = UltraState(SnapshotJson.Serialize(foresight.Snapshot));
                var cut = 0;
                while (cut < expected.Length && cut < actual.Length && expected[cut] == actual[cut]) cut++;
                string Around(string text) => text.Substring(Math.Max(0, cut - 160), Math.Min(text.Length - Math.Max(0, cut - 160), 320));
                UltraTrace($"OFF FORECAST at {cut}/{actual.Length}: expected ...{Around(expected)}... actual ...{Around(actual)}...");
            }
            if (plan is not null)
            {
                UltraStats.OffForecast++;
                if (plan.Value >= UltraWin / 2) UltraStats.OffWinningForecast++;
            }
            plan = null;
            _ultraEpisodeLines = 0;
        }
        _ultraPlan = null;
        if (plan is null || plan.Value < UltraWin / 2)
        {
            _ultraBank = Math.Min(_ultraBank + UltraBudget, (long)UltraBudget * UltraBankCap);
            UltraStats.Searched++;
        }

        var lines = 0;
        // A driver's stop ends the search with the best plan so far (the first line is cut, not skipped).
        while ((plan is null || plan.Value < UltraWin / 2) && (_ultraBank > 0 || plan is null)
            && (plan is null || !foresight.Stop.IsCancellationRequested))
        {
            var k = _ultraEpisodeLines++;
            var style = UltraPortfolio[k % UltraPortfolio.Length];
            var epsilon = k < UltraPortfolio.Length ? 0 : UltraEpsilon;
            var seed = unchecked(foresight.ActionCount * 7919 + _ultraLineNumber++ * 104729 + (int)seat.Value);
            var line = UltraPlayLine(sandbox, foresight.Snapshot, seat, style, epsilon, seed, view.TurnNumber, foresight.Stop);
            _ultraBank -= line.Steps;
            lines++;
            if (k == 0 && line.Value < UltraWin / 2) UltraStats.LostEpisodes++;
            if (line.Checkpoints.Count == 0) { if (plan is null) return; continue; }
            if (UltraReplaces(line.Value, line.Cut, plan?.Value, UltraMargin))
            {
                plan = new UltraPlan(line.Value, line.Checkpoints);
                if (line.Value >= UltraWin / 2)
                {
                    UltraStats.EverWinning = true;
                    if (k > 0) UltraStats.TurnedAfterLines.Add(k + 1);
                }
            }
        }

        var start = plan!.Checkpoints[0];
        UltraTrace?.Invoke($"turn {view.TurnNumber} {view.Phase} {start.Kind}: plan {plan.Value:F1}, {plan.Checkpoints.Count} checkpoints, "
            + $"{lines} lines (episode {_ultraEpisodeLines}), here {start.Offers[start.Choice].GetType().Name} (hard {start.Hard}, choice {start.Choice}), bank {_ultraBank}");
        _ultraPlan = plan;
        if (start.Choice < 0) return;
        if (start.Choice != start.Hard) UltraStats.Changed++;
        // The plan's offer is played even where it is Hard's: the forecast holds only if the line is followed exactly.
        _ultraConclusion = new UltraConclusion(seat, view.TurnNumber, view.Phase, start.Signature, start.Choice);
    }

    /// <summary>Whether a played line becomes the plan.</summary>
    /// <remarks>
    /// A line the driver's clock <paramref name="cut"/> is judged by the position it happened to reach, and any such
    /// judgement beats a plan that was played out and lost: the bot would leave a known line for one nobody finished. So it
    /// counts only where there is no plan at all, and that first line of a search is Hard's own play.
    /// </remarks>
    public static bool UltraReplaces(double line, bool cut, double? plan, double margin) =>
        plan is not { } known || !cut && line > known + margin;

    /// <summary>
    /// The live offer the last search chose, when <paramref name="view"/> shows the very offers it was chosen from;
    /// null otherwise. Consumed by every callback, so a conclusion never outlives its position.
    /// </summary>
    private GameAction? TakeUltraConclusion(PlayerView view)
    {
        var conclusion = _ultraConclusion;
        _ultraConclusion = null;
        if (conclusion is null || _difficulty != BotDifficulty.Ultra) return null;
        if (conclusion.Seat != view.Viewer || conclusion.Turn != view.TurnNumber || conclusion.Phase != view.Phase) return null;
        var offers = view.LegalActions;
        if (!Signature(offers).SequenceEqual(conclusion.Offers, StringComparer.Ordinal)) return null;
        var chosen = offers[conclusion.Chosen].Action;
        return chosen.Player == view.Viewer ? chosen : null;
    }

    private static string[] Signature(IReadOnlyList<LegalAction> offers) =>
        offers.Select(offer => offer.Action.GetType().Name + "|" + offer.Label).ToArray();

    private static int IndexOf(IReadOnlyList<LegalAction> offers, GameAction? action)
    {
        for (var i = 0; i < offers.Count; i++)
            if (ReferenceEquals(offers[i].Action, action)) return i;
        return -1;
    }

    /// <summary>What Hard plays in this view, by the same entry points a driver calls.</summary>
    private GameAction? UltraHardChoice(PlayerView view, string kind) => kind switch
    {
        "attack" => DecideAttacks(view),
        "block" => DecideBlocks(view),
        _ => DecideAction(view),
    };

    /// <summary>
    /// Hard's choice first, then the pass (no attack, no block), then the other offers worth a line, in offer order,
    /// up to <see cref="UltraCandidates"/>.
    /// </summary>
    private List<int> UltraCandidateIndexes(PlayerView view, string kind, int hardIndex)
    {
        var offers = view.LegalActions;
        var list = new List<int>();
        void Add(int index)
        {
            if (index >= 0 && list.Count < UltraCandidates && !list.Contains(index)) list.Add(index);
        }
        Add(hardIndex);
        var own = Enumerable.Range(0, offers.Count).Where(i => offers[i].Action.Player == view.Viewer).ToArray();
        switch (kind)
        {
            case "attack":
            {
                var attacks = own.Where(i => offers[i].Action is DeclareAttackersAction a && a.Attackers is not null
                    && (a.AttackedPlayers is null || a.AttackedPlayers.Count == 0)
                    && a.SaddleTaps is not { Count: > 0 } && a.EnlistTaps is not { Count: > 0 }).ToArray();
                int Size(int i) => ((DeclareAttackersAction)offers[i].Action).Attackers.Count;
                Add(attacks.FirstOrDefault(i => Size(i) == 0, -1));
                if (attacks.Length > 0) Add(attacks.OrderByDescending(Size).ThenBy(i => i).First());
                foreach (var i in attacks.Where(i => Size(i) == 1)) Add(i);
                break;
            }
            case "block":
            {
                var blocks = own.Where(i => offers[i].Action is DeclareBlockersAction b && b.Assignments is not null).ToArray();
                int Size(int i) => ((DeclareBlockersAction)offers[i].Action).Assignments.Count;
                Add(blocks.FirstOrDefault(i => Size(i) == 0, -1));
                foreach (var i in blocks.Where(i => Size(i) >= 1).OrderBy(Size).ThenBy(i => i)) Add(i);
                break;
            }
            default:
            {
                Add(own.FirstOrDefault(i => offers[i].Action is PassPriorityAction, -1));
                // One line per card: the first offer of each, which is what the planner would cast first.
                var seen = new HashSet<CardInstanceId>();
                if (hardIndex >= 0 && offers[hardIndex].Action is PlayCardAction hardPlay) seen.Add(hardPlay.Card);
                foreach (var i in own.Where(i => UltraRealOffer(offers[i])))
                {
                    var card = offers[i].Action switch
                    {
                        PlayCardAction play => play.Card,
                        ActivateAbilityAction activation => activation.Card,
                        _ => default,
                    };
                    if (seen.Add(card)) Add(i);
                }
                break;
            }
        }
        return list;
    }

    /// <summary>A plan: its judgement and the own decisions on it from the current position on, the current one first.</summary>
    private sealed record UltraPlan(double Value, List<UltraCheckpoint> Checkpoints);

    /// <summary>
    /// A position where this seat decides: its identity, its offers, and Hard's and the line's choice there (indexes
    /// into <see cref="Offers"/>).
    /// </summary>
    private sealed record UltraCheckpoint(string Fingerprint, string Kind, string[] Signature, GameAction[] Offers, int Hard, int Choice)
    {
        /// <summary>The whole snapshot, kept only while <see cref="UltraTrace"/> is set, to show where a forecast broke.</summary>
        public string? Json { get; init; }
    }

    /// <summary>A played line: its judgement, its length, the own decisions in it, and whether the driver's clock ended it.</summary>
    private sealed record UltraLine(double Value, int Steps, List<UltraCheckpoint> Checkpoints, bool Cut = false);

    /// <summary>
    /// Stands the sandbox on the snapshot and plays the game on: Hard for the opponent, <paramref name="style"/> with
    /// random deviations of <paramref name="epsilon"/> for this seat, to the end or <see cref="UltraLineSteps"/>; then
    /// judges. Every own decision is recorded with the offer played there.
    /// </summary>
    private UltraLine UltraPlayLine(MatchSandbox sandbox, MatchSnapshot snapshot, PlayerId seat, UltraStyle style, double epsilon,
        int seed, int startTurn, CancellationToken stop)
    {
        UltraStats.Lines++;
        var checkpoints = new List<UltraCheckpoint>();
        // The first line of a search starts where Foresee put the sandbox: nothing was submitted there since.
        var standing = _ultraStanding;
        _ultraStanding = false;
        if (!standing && !sandbox.TryStand(snapshot, out _)) return new UltraLine(double.NegativeInfinity, 1, checkpoints);
        var random = new Random(seed);
        var bots = UltraLineBots();
        var steps = 0;
        GameAction? Choose(PlayerView view, HeuristicMagicBot bot)
        {
            if (view.Viewer != seat || !WouldForesee(view)) return null;
            var kind = UltraKind(view)!;
            var offers = view.LegalActions;
            var hardChoice = bot.UltraHardChoice(view, kind);
            var hard = hardChoice is null ? -1 : IndexOf(offers, hardChoice);
            if (hard < 0) hard = IndexOf(offers, offers.FirstOrDefault(offer => offer.Action is PassPriorityAction)?.Action);
            var choice = UltraStyled(style, view, kind, hard);
            var ownTurnsAhead = Math.Max(0, view.TurnNumber - startTurn) / 2;
            if (epsilon > 0 && random.NextDouble() < epsilon / (1 + ownTurnsAhead))
            {
                var candidates = UltraCandidateIndexes(view, kind, hard);
                if (candidates.Count > 0) choice = candidates[random.Next(candidates.Count)];
            }
            if (choice < 0) return null;
            var json = SnapshotJson.Serialize(MatchSnapshotter.Capture(sandbox.Engine));
            checkpoints.Add(new UltraCheckpoint(UltraFingerprint(json), kind, Signature(offers), offers.Select(offer => offer.Action).ToArray(), hard, choice)
            {
                Json = UltraTrace is null ? null : json,
            });
            return offers[choice].Action;
        }
        while (!sandbox.Concluded && steps < UltraLineSteps && !stop.IsCancellationRequested && sandbox.Step(bots, Choose)) steps++;
        UltraStats.Steps += steps;
        var cut = stop.IsCancellationRequested && !sandbox.Concluded && steps < UltraLineSteps;
        return new UltraLine(UltraJudge(sandbox, seat, steps), Math.Max(1, steps), checkpoints, cut);
    }

    /// <summary>The offer <paramref name="style"/> plays where Hard plays <paramref name="hard"/>.</summary>
    private static int UltraStyled(UltraStyle style, PlayerView view, string kind, int hard)
    {
        var offers = view.LegalActions;
        var own = Enumerable.Range(0, offers.Count).Where(i => offers[i].Action.Player == view.Viewer).ToArray();
        int Attackers(int i) => offers[i].Action is DeclareAttackersAction { Attackers: { } attackers } a
            && a.AttackedPlayers is not { Count: > 0 } && a.SaddleTaps is not { Count: > 0 } && a.EnlistTaps is not { Count: > 0 }
            ? attackers.Count : -1;
        int Blockers(int i) => offers[i].Action is DeclareBlockersAction { Assignments: { } assignments } ? assignments.Count : -1;
        switch (style)
        {
            case UltraStyle.AllIn when kind == "attack":
                return own.Where(i => Attackers(i) >= 0).OrderByDescending(Attackers).ThenBy(i => i).DefaultIfEmpty(hard).First();
            case UltraStyle.HoldBack when kind == "attack":
            {
                var opponent = HardSingleOpponent(view)?.Id;
                var ready = HardUnits(view).Values.Any(unit => unit.Controller == opponent && !unit.Tapped);
                return ready ? own.Where(i => Attackers(i) == 0).DefaultIfEmpty(hard).First() : hard;
            }
            case UltraStyle.NoBlocks when kind == "block":
                return own.Where(i => Blockers(i) == 0).DefaultIfEmpty(hard).First();
            case UltraStyle.BlockAll when kind == "block":
                return own.Where(i => Blockers(i) >= 0).OrderByDescending(Blockers).ThenBy(i => i).DefaultIfEmpty(hard).First();
            case UltraStyle.Spend when kind == "action" && hard >= 0 && offers[hard].Action is PassPriorityAction:
                return own.Where(i => UltraRealOffer(offers[i])).DefaultIfEmpty(hard).First();
            case UltraStyle.Keep when kind == "action" && view.ActivePlayer != view.Viewer && hard >= 0
                && offers[hard].Action is PlayCardAction:
                return own.Where(i => offers[i].Action is PassPriorityAction).DefaultIfEmpty(hard).First();
            default:
                return hard;
        }
    }

    /// <summary>A position's identity: the hash of its whole snapshot.</summary>
    private static string UltraFingerprint(MatchSnapshot snapshot) => UltraFingerprint(SnapshotJson.Serialize(snapshot));

    /// <remarks>
    /// Bookkeeping and history are left out: the replay's entry count (the match and the sandbox count differently: 54
    /// where the forecast read 49) and the event history (the same position reached with other object ids in its past
    /// events). Measured with the private Ultra probe: with both in, 3 of 20 forecasts of a game broke on them alone.
    /// </remarks>
    private static string UltraFingerprint(string json) =>
        Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(UltraState(json))));

    private static string UltraState(string json) => UltraHistory.Replace(UltraBookkeeping.Replace(json, string.Empty), string.Empty);

    private static readonly System.Text.RegularExpressions.Regex UltraBookkeeping =
        new("\"ReplayEntryCount\": *[0-9]+,?", System.Text.RegularExpressions.RegexOptions.Compiled);

    private static readonly System.Text.RegularExpressions.Regex UltraHistory =
        new("\"GameEventId \\{[^\n]*\n", System.Text.RegularExpressions.RegexOptions.Compiled);

    /// <summary>Won or lost (sooner wins and later losses are better), else a plain evaluation of the position.</summary>
    private double UltraJudge(MatchSandbox sandbox, PlayerId seat, int steps)
    {
        if (sandbox.Engine.Outcome is { } outcome)
        {
            var winner = outcome switch { MatchOutcome.PlayerAWin => 0, MatchOutcome.PlayerBWin => 1, _ => -1 };
            if (winner < 0) return 0;
            return winner == (int)seat.Value ? UltraWin - steps : -UltraWin + steps;
        }
        var view = sandbox.View(seat);
        var me = view.Players.FirstOrDefault(player => player.Id == seat);
        var them = view.Players.FirstOrDefault(player => player.Id != seat);
        if (me is null || them is null) return 0;
        if (me.HasLost) return -UltraWin + steps;
        if (them.HasLost) return UltraWin - steps;
        static double Life(int life) => life - 1.5 * Math.Max(0, 6 - life);
        var units = HardUnits(view).Values;
        var board = units.Where(unit => unit.Controller == seat).Sum(unit => unit.Value)
            - units.Where(unit => unit.Controller == them.Id).Sum(unit => unit.Value);
        var battlefield = view.Zones.Where(zone => zone.Zone.Kind == ZoneKind.Battlefield).SelectMany(zone => zone.Cards)
            .Select(card => card.Id).ToHashSet();
        var lands = view.AllKnownCards.Where(card => battlefield.Contains(card.Id) && card.Types.Contains(MagicCardTypes.Land))
            .DistinctBy(card => card.Id).ToArray();
        var landDiff = lands.Count(card => card.Controller == seat) - lands.Count(card => card.Controller == them.Id);
        return Life(me.Life) - Life(them.Life) + board + 0.8 * (me.HandSize - them.HandSize) + 0.5 * landDiff;
    }

    /// <summary>This bot's own sandbox for the match the foresight comes from; opened once per match.</summary>
    private MatchSandbox? UltraSandbox(MatchForesight foresight)
    {
        if (!ReferenceEquals(_ultraSource, foresight.Source))
        {
            _ultraSource = foresight.Source;
            _ultraSandbox = foresight.Source.OpenFor(foresight.Seat);
            _ultraPlans = foresight.Source.Decks.ToDictionary(pair => pair.Key, pair => ClassifyDeck(pair.Value));
        }
        return _ultraSandbox;
    }

    /// <summary>Hard for both seats of a line, each told its own seat's list and sharing this bot's printing index.</summary>
    /// <remarks>Fresh for every line with fixed seeds, so every candidate is judged against the same replies.</remarks>
    private Dictionary<PlayerId, HeuristicMagicBot> UltraLineBots()
    {
        var bots = new Dictionary<PlayerId, HeuristicMagicBot>();
        foreach (var seat in new[] { new PlayerId(0), new PlayerId(1) }) bots[seat] = UltraLineBot(seat);
        return bots;
    }

    private HeuristicMagicBot UltraLineBot(PlayerId seat)
    {
        var bot = new HeuristicMagicBot(BotDifficulty.Hard, 7919 + (int)seat.Value, _planningPool)
        {
            _observedPrintings = ObservedPrintings,
        };
        if (_ultraPlans is not null && _ultraPlans.TryGetValue(seat, out var plan)) bot._ownDeckPlan = plan;
        return bot;
    }
}
