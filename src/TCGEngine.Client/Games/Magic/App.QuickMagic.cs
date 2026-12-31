// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Games.Magic;
using Godot;
using TCGEngine.Bots;
using TCGEngine.Client.Localization;
using TCGEngine.Client.Net;
using TCGEngine.Client.Presentation;
using TCGEngine.Server;

namespace TCGEngine.Client;

public partial class App
{
    /// <summary>
    /// The Magic card list where none is embedded: the stored one is handed to the engine, and without one the question for
    /// it opens once on the first start (scripted runs only with --magic-first-start). Where the server brings the cards, only the
    /// deck workshop asks for it.
    /// </summary>
    private void OfferMagicCardListOnce(LoginScreen login)
    {
        if (MagicCardListDialog.UseStored() || UiLook.Edition?.CardsFromServer == true) return;
        var args = OS.GetCmdlineUserArgs();
        const string offered = "user://magic-card-list-offered";
        if (args.Contains("--visual-check") ? !args.Contains("--magic-first-start") : Godot.FileAccess.FileExists(offered)) return;
        if (!args.Contains("--visual-check"))
            using (var mark = Godot.FileAccess.Open(offered, Godot.FileAccess.ModeFlags.Write)) mark?.StoreString("offered\n");
        Callable.From(() => { if (IsInstanceValid(login) && login.IsInsideTree()) OpenMagicCardList(login); }).CallDeferred();
    }

    private void OpenMagicCardList(Node host) => MagicCardListDialog.Open(host).Installed += ForgetMagicCardPools;

    private static bool IsMagicWorkshop(string? gameId) =>
        string.IsNullOrWhiteSpace(gameId) ? ClientEdition.DefaultGameId == "magic" : gameId == "magic";

    /// <summary>True when the Magic cards can be read; otherwise the notice and the question for the list are shown.</summary>
    private bool MagicCardListReadyOrAsk()
    {
        if (MagicCardListDialog.UseStored()) return true;
        Node host = _loginScreen is { } login && IsInstanceValid(login) && login.IsInsideTree() ? login : this;
        if (host is LoginScreen screen) screen.ShowNotice(UiLocalization.Text("quick_magic.card_list_missing"), true);
        if (host.FindChild("MagicCardListDialog", true, false) is null) OpenMagicCardList(host);
        return false;
    }

    private Window? _quickMagicWindow;
    private MagicQuickMatch? _quickMagicSetup;

    /// <summary>
    /// The bot strengths a player can pick for a game, in the order shown. Hard is offered only where a bot against bot
    /// measurement showed it clearly stronger than Normal (the replay-controls checkpoint: Magic 68.6 % and
    /// another game 73.4 % of games against Normal on seeds the tuning never used); for any other bot it would play exactly
    /// like Normal, a promise the bot does not keep. Ultra knows every card of the match and says so; only Magic's bot
    /// has it, measured stronger than its Hard.
    /// </summary>
    private static readonly BotDifficulty[] MagicBotStrengths = [BotDifficulty.Casual, BotDifficulty.Normal, BotDifficulty.Hard, BotDifficulty.Ultra];
    private void ShowQuickMagicSetup()
    {
        if (_closing || _hostStarting || _serverGestoppt || !IsInsideTree()) return;
        if (_quickMagicWindow is { } existing && IsInstanceValid(existing)) { existing.GrabFocus(); return; }
        var login = _loginScreen;
        if (login is null || !IsInstanceValid(login) || !login.IsVisibleInTree() || login.IsQueuedForDeletion()) return;
        if (_server is not null || IsConnected)
        {
            login.ShowNotice(UiLocalization.Text("quick_magic.existing_host"), true);
            return;
        }
        var (window, body, actions) = FrontendStyle.SetupDialog("MagicQuickStart", "quick_magic.title", "quick_magic.title", 30);
        _quickMagicWindow = window; AddChild(window);
        FrontendStyle.Dim(login, window);
        body.AddChild(FrontendStyle.Text("quick_magic.description", 16, FrontendStyle.Sage, true));
        var memory = QuickStartMemory.Load();
        var decks = new QuickMagicDecks(memory);
        // The edition's Commander tile opens the same dialog on Commander (LoginScreen.Mtg).
        if (LoginScreen.CommanderFirst && !decks.Commander) { decks.Format.Select(1); decks.Format.EmitSignal(OptionButton.SignalName.ItemSelected, 1); }
        LoginScreen.CommanderFirst = false;
        var strength = BotStrengthChoice("QuickMagicBotStrength", MagicBotStrengths, memory.BotStrength);
        var kinds = FrontendStyle.Row(14); body.AddChild(kinds);
        var kind = FrontendStyle.Field("quick_magic.format", decks.Format); kinds.AddChild(kind);
        var opponents = FrontendStyle.Field("quick_magic.opponents", decks.Opponents); kinds.AddChild(opponents);
        kind.SizeFlagsHorizontal = opponents.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
        kind.SizeFlagsStretchRatio = 2;
        body.AddChild(decks.View);
        body.AddChild(decks.OwnNote);
        body.AddChild(FrontendStyle.Field("bot_strength.label", strength));
        var tableNote = FrontendStyle.Text("quick_magic.more_bots", 14, MatchStyle.Muted, true); body.AddChild(tableNote);
        void ShowTable() { opponents.Visible = decks.Commander; tableNote.Visible = decks.Commander && decks.Bots > 1; }
        decks.Format.ItemSelected += _ => ShowTable(); decks.Opponents.ItemSelected += _ => ShowTable(); ShowTable();
        var openingHandAssist = FrontendStyle.Toggle("QuickMagicOpeningHandAssist", "quick_magic.opening_hand_assist");
        openingHandAssist.TooltipText = "opening_hand_assist.help.magic";
        openingHandAssist.ButtonPressed = memory.MagicOpeningHandAssist;
        body.AddChild(openingHandAssist);
        var start = FrontendStyle.Action("quick_magic.start", true); start.Name = "StartQuickMagic";
        start.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill; start.CustomMinimumSize = new Vector2(0, 50);
        start.AddThemeFontSizeOverride("font_size", 19);
        UiActionGlyphs.Apply(start, UiActionGlyph.Start);
        actions.AddChild(start);
        var cancel = FrontendStyle.Action("common.cancel"); cancel.Name = "CancelQuickMagic";
        cancel.CustomMinimumSize = new Vector2(150, 50); actions.AddChild(cancel);
        void Close()
        {
            if (ReferenceEquals(_quickMagicWindow, window)) _quickMagicWindow = null;
            decks.Stop();
            window.Hide(); window.QueueFree();
        }
        cancel.Pressed += Close; window.CloseRequested += Close;
        start.Pressed += () =>
        {
            if (_closing || _hostStarting || _serverGestoppt || _server is not null || IsConnected
                || !ReferenceEquals(_quickMagicWindow, window) || !window.IsInsideTree() || window.IsQueuedForDeletion()
                || !window.Visible || start.Disabled || !ReferenceEquals(login, _loginScreen)
                || !IsInstanceValid(login) || !login.IsInsideTree() || login.IsQueuedForDeletion()) return;
            // A build without the card list (it is not in the source tree or the package) has no Magic cards until the
            // player fetched or chose it: say so before a server starts, and ask for it.
            if (!MagicCardListDialog.UseStored())
            {
                Close(); // the notice is read on the menu, not half hidden behind this window
                login.ShowNotice(UiLocalization.Text("quick_magic.card_list_missing"), true);
                OpenMagicCardList(login);
                return;
            }
            var botStrength = strength.Selected;
            if (botStrength < 0 || botStrength >= MagicBotStrengths.Length) return;
            var assist = openingHandAssist.ButtonPressed;
            try
            {
                // Every deck text is read before a server starts.
                var table = decks.Table(assist);
                CancelEntryAttempt();
                PrepareHostRuntime();
                // The quick path never enables network hosting, changes saved login or needs remote assets.
                var options = HostOptions(allowNetwork: false) with { BotDifficulty = MagicBotStrengths[botStrength] };
                (decks.Remember(QuickStartMemory.Load()) with
                {
                    MagicOpeningHandAssist = assist, BotStrength = MagicBotStrengths[botStrength],
                }).Save();
                _hostStarting = true; Close(); ShowHostProgress();
                _hostingCleanupTask = null;
                _hostStartTask = HostAsync(options, () => StartQuickMagicMatchAsync(table));
            }
            catch (Exception)
            {
                _hostStarting = false; HideHostProgress();
                login.ShowNotice(UiLocalization.Text("quick_magic.failed"), true);
            }
        };
        window.TreeExiting += decks.Stop;
        window.PopupCentered(new Vector2I(860, 780));
        decks.Player.GrabFocus();
        decks.LoadOwn(WorkshopLibrary(), commander => DeckSourceFor("magic", commander ? MagicFormat.Commander.Name : MagicFormat.Constructed.Name));
    }

    private async Task StartQuickMagicMatchAsync(MagicQuickMatch.Table table)
    {
        var connection = _connection ?? throw new InvalidOperationException("No hosted connection.");
        var generation = _connectionGeneration;
        using var lifetime = new CancellationTokenSource();
        _quickMatchLifetime = lifetime;
        var setup = new MagicQuickMatch(async (command, token) =>
        {
            if (_closing || !IsInsideTree() || generation != _connectionGeneration || !ReferenceEquals(connection, _connection))
                throw new OperationCanceledException();
            if (IsVisualCheck) VisualCommandStarted?.Invoke(command);
            await connection.SendAsync(command, token);
        });
        _quickMagicSetup = setup;
        try
        {
            await setup.StartAsync(_model.SessionId, UiLocalization.Text(table.Commander ? "quick_magic.room_commander" : "quick_magic.room"),
                table, lifetime.Token);
            if (_closing || !IsInsideTree() || generation != _connectionGeneration || !ReferenceEquals(connection, _connection)) return;
            if (_model.Game is null || _model.Room.GameId != "magic")
                throw new InvalidOperationException("The confirmed Magic view was not applied.");
            // The ordinary view handler owns the table and every subsequent player decision.
            HideHostProgress();
        }
        finally
        {
            if (ReferenceEquals(_quickMagicSetup, setup)) _quickMagicSetup = null;
            if (ReferenceEquals(_quickMatchLifetime, lifetime)) _quickMatchLifetime = null;
        }
    }
}
