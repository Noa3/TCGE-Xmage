// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;
using TCGEngine.Games.Magic;

namespace TCGEngine.Bots;

/// <summary>
/// A second engine that is put where a match stands, plays a line out and is thrown away: the answer to "what happens
/// if". The match itself is never touched, and nothing of the sandbox leaves the server.
/// </summary>
/// <remarks>
/// A snapshot holds everything the match holds - both hands, the order of the libraries, the random stream - so a line
/// played here is a forecast by the real rules with every card known. That is the point of it, and it is why only the
/// difficulty that is offered as "knows every card" may have one.
/// </remarks>
public sealed class MatchSandbox
{
    /// <summary>The engine rebuilds every seat's view after every action; here only the seat to act looks at one.</summary>
    private sealed class NoViews : IPlayerViewBuilder
    {
        public PlayerView Build(MatchState state, PlayerId viewer, IGameRules rules) => new()
        {
            Viewer = viewer, TurnNumber = state.TurnNumber, Phase = state.Phase, ActivePlayer = state.ActivePlayer,
            PriorityPlayer = state.PriorityPlayer, Players = Array.Empty<PlayerViewEntry>(), Zones = Array.Empty<ZoneView>(),
            Stack = Array.Empty<StackView>(), AllKnownCards = Array.Empty<CardView>(),
            PendingDecisions = Array.Empty<DecisionView>(), LegalActions = Array.Empty<LegalAction>(),
        };
    }

    private static readonly DefaultPlayerViewBuilder Views = new();

    public MatchEngine Engine { get; }

    /// <summary>Steps played since the sandbox was opened; the deterministic budget of a search is counted in these.</summary>
    public long Steps { get; private set; }

    private MatchSandbox(MatchEngine engine) => Engine = engine;

    public static MatchSandbox? Open(MatchEngine match)
    {
        var rules = match.Rules.CreateSnapshotRules();
        if (rules is null || ReferenceEquals(rules, match.Rules)) return null;
        var decks = match.ExportReplay().Decks.ToDictionary(deck => deck.Player.ToString(), deck => (IReadOnlyList<string>)deck.CardIds);
        return new MatchSandbox(new MatchEngine(match.Config, rules, decks, seed: match.Seed, viewBuilder: new NoViews(),
            cardDataVersion: match.CardDataVersion));
    }

    internal static MatchSandbox Open(MatchConfig config, IGameRules rules, IReadOnlyDictionary<string, IReadOnlyList<string>> decks,
        ulong seed, string cardDataVersion) =>
        new(new MatchEngine(config, rules, decks, seed: seed, viewBuilder: new NoViews(), cardDataVersion: cardDataVersion));

    /// <summary>Puts the sandbox on a snapshot captured in this process from the match or from this sandbox.</summary>
    public bool TryStand(MatchSnapshot snapshot, out string? error) => MatchSnapshotter.TryRestoreCaptured(Engine, snapshot, out error);

    public PlayerView View(PlayerId seat) => Views.Build(Engine.State, seat, Engine.Rules);

    public bool Concluded => Engine.State.Players.Count == 2 ? Engine.Outcome is not null
        : Engine.State.Players.Count(player => !player.HasLost) <= 1;

    /// <summary>The seat that has to do something now: the one that was asked, else the owner of the step.</summary>
    public PlayerId ToAct => Engine.State.PendingDecisions.Count > 0
        ? Engine.State.PendingDecisions[0].Player : MagicRules.StepOwner(Engine.State);

    /// <summary>One move of the seat that has to act, by the bot that plays it here. False when the line cannot go on.</summary>
    /// <remarks>
    /// A window that offers nothing but a pass is passed without a view: every level answers it with the first offered
    /// pass and consumes no randomness for it (<c>HeuristicMagicBot.DecideAction</c>), so the line is the same and the
    /// view, the larger half of a step, is not built.
    /// </remarks>
    /// <param name="bots">The bot of each seat.</param>
    /// <param name="choose">
    /// Asked first where a seat chooses among more than a pass, with the view and that seat's bot; an offer it returns
    /// is played instead of the bot's choice, null leaves the choice to the bot.
    /// </param>
    public bool Step(IReadOnlyDictionary<PlayerId, HeuristicMagicBot> bots,
        Func<PlayerView, HeuristicMagicBot, GameAction?>? choose = null)
    {
        Steps++;
        var state = Engine.State;
        if (state.PendingDecisions.Count > 0)
        {
            var request = state.PendingDecisions[0];
            var asked = View(request.Player);
            var answer = request.AbilityId?.StartsWith("magic.opening:", StringComparison.Ordinal) == true
                ? MagicOpeningHandPolicy.Choose(asked, request.Id) : null;
            answer ??= bots[request.Player].DecideDecision(asked, request.Id);
            return answer is not null && Engine.SubmitAnswer(answer).Accepted;
        }

        var who = MagicRules.StepOwner(state);
        if (!bots.TryGetValue(who, out var bot)) return false;
        var offered = Engine.Rules.GetLegalActions(state, who);
        if (OnlyPass(offered, who) is { } pass) return Engine.Submit(pass).Accepted;
        var view = Views.Build(Engine.State, who, Engine.Rules, offered);
        var chosen = choose?.Invoke(view, bot);
        chosen ??= view.LegalActions.Any(offer => offer.Action is DeclareBlockersAction) ? bot.DecideBlocks(view)
            : view.LegalActions.Any(offer => offer.Action is DeclareAttackersAction) ? bot.DecideAttacks(view)
            : view.LegalActions.Any(offer => offer.Action is AssignCombatDamageAction) ? bot.DecideCombatDamage(view)
            : bot.DecideAction(view);
        chosen ??= view.LegalActions.FirstOrDefault(offer => offer.Action is PassPriorityAction)?.Action;
        return chosen is not null && Engine.Submit(chosen).Accepted;
    }

    /// <summary>The first offered pass when the seat's own offers are passes and concessions only.</summary>
    private static GameAction? OnlyPass(IReadOnlyList<LegalAction> offered, PlayerId who)
    {
        GameAction? pass = null;
        var own = 0;
        foreach (var offer in offered)
        {
            if (offer.Action.Player != who) continue;
            own++;
            if (offer.Action is PassPriorityAction) pass ??= offer.Action;
            else if (offer.Action is not ConcedeAction) return null;
        }
        return own > 0 ? pass : null;
    }
}

/// <summary>
/// What a sandbox for one live match is built from, read from the match once, under its driver's lock, so that a
/// sandbox can be opened later on another thread without touching the match.
/// </summary>
internal sealed class MatchSandboxSource
{
    private readonly MatchConfig _config;
    private readonly Dictionary<PlayerId, IGameRules> _rules = new();
    private readonly IReadOnlyDictionary<string, IReadOnlyList<string>> _decks;
    private readonly ulong _seed;
    private readonly string _cardDataVersion;

    private MatchSandboxSource(MatchEngine match)
    {
        _config = match.Config;
        _seed = match.Seed;
        _cardDataVersion = match.CardDataVersion;
        var replay = match.ExportReplay();
        _decks = replay.Decks.ToDictionary(deck => deck.Player.ToString(), deck => (IReadOnlyList<string>)deck.CardIds.ToArray());
        // One rules instance per seat: a sandbox's rules hold state of their own, and each seat's bot opens its own.
        foreach (var player in match.State.Players)
        {
            var rules = match.Rules.CreateSnapshotRules();
            if (rules is null || ReferenceEquals(rules, match.Rules)) { _rules.Clear(); break; }
            _rules[player.Id] = rules;
        }
        Decks = replay.Decks.Where(deck => deck.CardIds is { Count: > 0 })
            .GroupBy(deck => deck.Player).Where(group => group.Count() == 1)
            .ToDictionary(group => group.Key, group => (IReadOnlyList<string>)group.Single().CardIds.ToArray());
    }

    public static MatchSandboxSource Of(MatchEngine match) => new(match);

    public bool Usable => _rules.Count > 0;

    /// <summary>Every seat's dealt list: the sandbox's bots are told their own seat's, as the match's bots are.</summary>
    public IReadOnlyDictionary<PlayerId, IReadOnlyList<string>> Decks { get; }

    /// <summary>Opens the sandbox for the bot at <paramref name="seat"/>; once per seat and match.</summary>
    public MatchSandbox? OpenFor(PlayerId seat)
    {
        lock (_rules)
        {
            if (!_rules.Remove(seat, out var rules)) return null;
            return MatchSandbox.Open(_config, rules, _decks, _seed, _cardDataVersion);
        }
    }
}
