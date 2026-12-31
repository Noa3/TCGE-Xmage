// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;
using TCGEngine.Server;
using TCGEngine.XMage.Bridge;
using Xunit.Abstractions;

namespace TCGEngine.Tests;

/// <summary>
/// The live gate of what a person answers and does during an XMage game: dividing damage among targets by hand, XMage's
/// "All attack" button, and a skip to the own next turn. Skips unless <c>XMAGE_LIVE_AI_SERVER=host:port</c> names a local
/// XMage server with <c>Computer - mad</c> (never the public beta). <c>TCGE_XMAGE_TRACE=&lt;file&gt;</c> writes what passed
/// between XMage and the table.
/// </summary>
public sealed class XmageBridgeLiveAnswerTests
{
    private readonly ITestOutputHelper _output;

    public XmageBridgeLiveAnswerTests(ITestOutputHelper output) => _output = output;

    // Arc Lightning divides 3 damage among up to three targets, which makes XMage ask for a split; the elves attack.
    private const string HostDeck = """
        #name Live Answers
        8 Arc Lightning (KTK) 97
        8 Llanowar Elves (M19) 314
        24 Mountain (AKH) 264
        24 Forest (AKH) 267
        """;

    private const string BotDeck = """
        #name Live Answers Bot
        8 Llanowar Elves (M19) 314
        52 Forest (AKH) 267
        """;

    private static string Name(string prefix)
    {
        var letters = new string(Guid.NewGuid().ToString("N").Select(c => (char)('a' + (c <= '9' ? c - '0' : c - 'a' + 10))).ToArray());
        return prefix + letters[..4];
    }

    [XmageLiveAiFact]
    public async Task APersonDividesDamageByHandUsesAllAttackAndSkipsToTheNextOwnTurn()
    {
        var endpoint = Environment.GetEnvironmentVariable(XmageLiveAiFactAttribute.ServerVariable)!;
        Assert.True(BridgeConfig.TryEndpoint(endpoint, out var host, out var port));
        Assert.DoesNotContain("xmage.today", host, StringComparison.OrdinalIgnoreCase);
        await using var bridge = await BridgeHost.StartAsync(new BridgeConfig
        {
            XmageHost = host, XmagePort = port, Port = 0, QuietLogs = true,
            JoinConfirmationWindow = TimeSpan.FromSeconds(12), RefusalNoticeWindow = TimeSpan.FromSeconds(2),
            GameStartWindow = TimeSpan.FromSeconds(30), BotSeatConfirmationWindow = TimeSpan.FromSeconds(10),
            KeepAliveInterval = TimeSpan.FromMinutes(5),
        });

        var client = await BridgeClient.ConnectAsync(bridge.Port);
        await using var scope = client;
        await client.SendAsync(new HelloMessage { DisplayName = Name("ans"), RequestId = "hello" });
        await client.ReceiveAsync<WelcomeMessage>(TimeSpan.FromSeconds(30));

        var lobby = (await Ask(client, new CreateLobbyMessage
        {
            Name = $"TCG answers {DateTime.UtcNow:HHmmss}", Format = LobbyFormat.FreeForAll,
            GameFormat = "Constructed - Freeform Unlimited", MaxPlayers = 2, BotSeats = 1, AllowSpectators = false,
        }, "create")).LobbyId;
        var deck = await Import(client, HostDeck, "import-host", lobby, null);
        await Ask(client, new ChooseDeckMessage { LobbyId = lobby, DeckId = deck }, "sit");
        await Ask(client, new SetSeatBotMessage { LobbyId = lobby, Seat = 1, IsBot = true }, "bot");
        await Import(client, BotDeck, "import-bot", lobby, 1);
        await Ask(client, new SetSeatBotMessage { LobbyId = lobby, Seat = 1, IsBot = true }, "bot-again");

        await client.SendAsync(new StartMatchMessage { LobbyId = lobby }, "start");
        var pilot = new Pilot(client, _output);
        var deadline = DateTime.UtcNow + TimeSpan.FromMinutes(4);
        while (DateTime.UtcNow < deadline && !pilot.Done) await pilot.StepAsync();
        _output.WriteLine($"gate {host}:{port}: turn {pilot.MaxTurn}, views {pilot.Views}");
        foreach (var line in pilot.Evidence) _output.WriteLine("  " + line);
        if (Environment.GetEnvironmentVariable("TCGE_LIVE_EVIDENCE") is { Length: > 0 } evidence)
            File.AppendAllLines(evidence, new[] { $"== {host}:{port}: turn {pilot.MaxTurn}, views {pilot.Views}" }.Concat(pilot.Evidence.Distinct()));
        try { await client.SendAsync(new ConcedeMessage { RequestId = "concede" }); } catch (Exception) { /* the table may be gone */ }

        Assert.True(pilot.AllAttackUsed, "the All attack row was never offered and used\n" + pilot.Tail());
        Assert.True(pilot.SplitSent, "no split was divided by hand and sent\n" + pilot.Tail());
        Assert.True(pilot.SkippedToOwnTurn, "the skip to the own next turn did not end in the own turn\n" + pilot.Tail());
    }

    private static async Task<LobbyView> Ask(BridgeClient client, ClientMessage message, string requestId)
    {
        await client.SendAsync(message, requestId);
        var deadline = DateTime.UtcNow + TimeSpan.FromSeconds(45);
        while (DateTime.UtcNow < deadline)
        {
            var next = await client.ReceiveAnyAsync(TimeSpan.FromSeconds(45));
            if (next is ErrorMessage error && error.RequestId == requestId)
                throw new Xunit.Sdk.XunitException($"{requestId} was refused: {error.Reason}");
            if (next is LobbyStateMessage state && state.RequestId == requestId) return state.Lobby;
        }

        throw new Xunit.Sdk.XunitException($"{requestId} got no answer");
    }

    private static async Task<string> Import(BridgeClient client, string text, string requestId, string lobby, int? seat)
    {
        await client.SendAsync(new ImportDeckMessage { Name = "deck", Text = text, LobbyId = lobby, TargetSeat = seat }, requestId);
        string? deckId = null;
        while (true)
        {
            var next = await client.ReceiveAnyAsync(TimeSpan.FromSeconds(30));
            if (next is ErrorMessage error && error.RequestId == requestId)
                throw new Xunit.Sdk.XunitException($"{requestId} was refused: {error.Reason}");
            if (next is DeckImportedMessage imported && imported.RequestId == requestId) deckId = imported.DeckId;
            if (next is LobbyStateMessage state && state.RequestId == requestId && deckId is not null) return deckId;
        }
    }

    /// <summary>A human who plays Forked Bolt at two targets, attacks with All attack and then skips to the next own turn.</summary>
    private sealed class Pilot
    {
        private readonly BridgeClient _client;
        private readonly ITestOutputHelper _output;
        private string _answered = string.Empty;
        private int _sent;
        private long _skipFromTurn = -1;
        private int _bolts;
        private string _lastTarget = string.Empty;

        public Pilot(BridgeClient client, ITestOutputHelper output) { _client = client; _output = output; }

        public bool AllAttackUsed { get; private set; }
        public bool SplitSent { get; private set; }
        public bool SkippedToOwnTurn { get; private set; }
        public bool Done => AllAttackUsed && SplitSent && SkippedToOwnTurn;
        public int MaxTurn { get; private set; }
        public int Views { get; private set; }
        public List<string> Evidence { get; } = new();
        private readonly List<string> _tail = new();

        public string Tail() => string.Join("\n", _tail.TakeLast(12));

        public async Task StepAsync()
        {
            ServerMessage next;
            try { next = await _client.ReceiveAnyAsync(TimeSpan.FromSeconds(3)); }
            catch (Xunit.Sdk.XunitException) { return; }
            if (next is ErrorMessage error) { Evidence.Add($"error {error.RequestId}: {error.Reason}"); return; }
            if (next is MatchOverMessage) { Evidence.Add("match over"); return; }
            if (next is ViewMessage { View: { } view }) await PlayAsync(view);
        }

        private async Task SendAction(GameAction action) => await _client.SendAsync(
            new SubmitActionMessage { Action = action } with { SessionId = _client.SessionId, RequestId = $"a{++_sent}" });

        private async Task Decide(DecisionView decision, params string[] ids) => await _client.SendAsync(
            new SubmitDecisionMessage { DecisionId = decision.Id, SelectedOptionIds = ids }
                with { SessionId = _client.SessionId, RequestId = $"d{++_sent}" });

        private async Task PlayAsync(PlayerView view)
        {
            Views++;
            MaxTurn = Math.Max(MaxTurn, view.TurnNumber);
            var mine = view.ActivePlayer == view.Viewer;
            _tail.Add($"t{view.TurnNumber} {view.Phase}/{view.PhaseStep} {(mine ? "mine" : "theirs")} dec[{string.Join(";", view.PendingDecisions.Select(d => d.Prompt + " : " + string.Join("/", d.Options.Select(o => o.Label)))).Replace('\n', ' ')}] act[{string.Join(";", view.LegalActions.Select(a => a.Label))}]");

            if (_skipFromTurn >= 0 && mine && view.TurnNumber > _skipFromTurn)
            {
                SkippedToOwnTurn = true;
                Evidence.Add($"skip: asked in turn {_skipFromTurn}, own turn {view.TurnNumber} reached");
                _skipFromTurn = -1;
            }

            if (view.PendingDecisions.Count == 0) { _lastTarget = string.Empty; await ActAsync(view, mine); return; }

            var decision = view.PendingDecisions[0];
            // XMage asks a divide-damage target dialog again after each pick ("selected 1 of 2"): one answer per question.
            if (decision.Kind == DecisionKind.ChooseTarget)
            {
                if (_lastTarget == decision.Prompt) return;
                _lastTarget = decision.Prompt;
            }
            if (_answered == decision.Id.ToString()) return;
            _answered = decision.Id.ToString();
            var enabled = decision.Options.Where(option => option.Enabled).ToList();
            string[] chosen;
            if (enabled.FirstOrDefault(o => o.Id == XmagePromptMap.SpecialRowId) is { } all)
            {
                AllAttackUsed = true;
                Evidence.Add($"All attack row chosen in '{decision.Prompt}'");
                chosen = new[] { all.Id };
            }
            else if (enabled.FirstOrDefault(o => o.Label == "Divide it myself") is { } divide)
            {
                Evidence.Add($"split question: {decision.Prompt} / {string.Join(" | ", decision.Options.Select(o => o.Label))}");
                chosen = new[] { divide.Id };
            }
            else if (enabled.FirstOrDefault(o => o.Label == "Send this split") is { } send)
            {
                SplitSent = true;
                Evidence.Add($"split review: {decision.Prompt}");
                chosen = new[] { send.Id };
            }
            else if (decision.Kind == DecisionKind.ChooseAmount)
            {
                Evidence.Add($"row: {decision.Prompt} [{string.Join(",", decision.Options.Select(o => o.Label))}]");
                chosen = new[] { (enabled.FirstOrDefault(o => o.Amount >= 1) ?? enabled[0]).Id };
            }
            else if (decision.Prompt.StartsWith("Mulligan", StringComparison.Ordinal) && enabled.FirstOrDefault(o => o.Id == XmagePromptMap.No) is { } no)
                chosen = new[] { no.Id };
            else if (enabled.FirstOrDefault(o => o.Label.Contains("Keep", StringComparison.OrdinalIgnoreCase)) is { } keep)
                chosen = new[] { keep.Id };
            else if (decision.Kind == DecisionKind.ChooseTarget && decision.Prompt.Contains("to divide", StringComparison.Ordinal))
            {
                // First the opponent, then one of the opponent's creatures, then nothing more: two targets make XMage ask the split.
                var theirs = enabled.Where(o => o.Card is { } id
                    && view.AllKnownCards.FirstOrDefault(card => card.Id == id) is { } known && known.Controller != view.Viewer).ToList();
                chosen = decision.Prompt.Contains("selected 0", StringComparison.Ordinal)
                    ? enabled.Where(o => o.Label == "Bot 2").Select(o => o.Id).Take(1).ToArray()
                    : decision.Prompt.Contains("selected 1", StringComparison.Ordinal)
                        ? theirs.Concat(enabled.Where(o => o.Label != "Bot 2" && o.Id != DecisionOptions.Decline)).Select(o => o.Id).Take(1).ToArray()
                        : Array.Empty<string>();
                if (chosen.Length == 0 && decision.MinSelections > 0) chosen = enabled.Take(1).Select(o => o.Id).ToArray();
                Evidence.Add($"target: {decision.Prompt} [{string.Join("/", decision.Options.Select(o => o.Label + (o.Card is null ? "" : "*")))}] min {decision.MinSelections} -> {string.Join(",", chosen.Select(id => decision.Options.First(o => o.Id == id).Label))}");
            }
            else if (decision.Kind == DecisionKind.ChooseTarget)
                chosen = enabled.Take(Math.Max(decision.MinSelections, Math.Min(2, decision.MaxSelections))).Select(o => o.Id).ToArray();
            else if (decision.Kind == DecisionKind.SelectAttackers || decision.Kind == DecisionKind.SelectBlockers)
                chosen = Array.Empty<string>();
            else
                chosen = enabled.Where(o => o.Id != DecisionOptions.Decline).Take(Math.Max(1, decision.MinSelections)).Select(o => o.Id).ToArray();
            await Decide(decision, chosen);
        }

        private async Task ActAsync(PlayerView view, bool mine)
        {
            var offers = view.LegalActions;
            if (offers.FirstOrDefault(offer => offer.Action is PassPriorityAction) is not { } pass) return;
            if (mine)
            {
                if (offers.FirstOrDefault(offer => offer.CardName == "Arc Lightning" && offer.Action is PlayCardAction) is { } bolt
                    && _bolts < 3 && !SplitSent)
                {
                    _bolts++;
                    await SendAction(bolt.Action);
                    return;
                }

                var play = offers.FirstOrDefault(offer => offer.Action is PlayCardAction && offer.CardName is "Mountain" or "Forest")
                    ?? offers.FirstOrDefault(offer => offer.Action is PlayCardAction && offer.CardName == "Llanowar Elves");
                if (play is not null) { await SendAction(play.Action); return; }

                if (SplitSent && AllAttackUsed && _skipFromTurn < 0
                    && offers.FirstOrDefault(offer => offer.Action is TakeSpecialAction { PermissionId: "xmage:skip:my-turn" }) is { } skip)
                {
                    _skipFromTurn = view.TurnNumber;
                    Evidence.Add($"skip offered in turn {view.TurnNumber} ({view.Phase}/{view.PhaseStep}): {string.Join(" | ", offers.Select(o => o.Label))}");
                    await SendAction(skip.Action);
                    return;
                }
            }

            await SendAction(pass.Action);
        }
    }
}
