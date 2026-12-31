// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Games.Magic;
using Godot;
using TCGEngine.Client.Localization;
using TCGEngine.Client.Net;
using TCGEngine.Core;

namespace TCGEngine.Client.Presentation;

/// <summary>
/// The table a quick Magic game is played at: the kind of game, how many bots, and the decks, the player's own among them.
/// </summary>
/// <remarks>
/// The player's folder is checked beside the open dialog, one deck after the other, and a deck appears as soon as the
/// workshop's own rules call it playable. A deck that is not is counted, never offered: the server would refuse it.
/// </remarks>
internal sealed class QuickMagicDecks
{
    private readonly QuickStartMemory _memory;
    private readonly CancellationTokenSource _lifetime = new();
    private readonly List<QuickMagicDeck>[] _own = [[], []];
    private readonly int[] _unplayable = new int[2];
    private readonly Action _refresh;
    private List<QuickMagicDeck> _decks = [];
    private bool _playerChose, _botChose, _checking;

    public OptionButton Format { get; } = FrontendStyle.Choice("QuickMagicFormat");
    public OptionButton Opponents { get; } = FrontendStyle.Choice("QuickMagicOpponents");
    public OptionButton Player { get; } = FrontendStyle.Choice("QuickMagicPlayerDeck");
    public OptionButton Bot { get; } = FrontendStyle.Choice("QuickMagicOpponentDeck");
    public Label OwnNote { get; } = FrontendStyle.Text("quick_magic.own.none", 14, MatchStyle.Muted, true);
    public Control View { get; }

    public QuickMagicDecks(QuickStartMemory memory)
    {
        _memory = memory;
        Format.AddItem("quick_magic.format.duel"); Format.AddItem("quick_magic.format.commander");
        Format.Select(memory.MagicCommander ? 1 : 0);
        for (var bots = 1; bots <= MagicQuickMatch.Table.MaxCommanderBots; bots++) Opponents.AddItem("quick_magic.opponents." + bots);
        Opponents.Select(QuickStartMemory.Pick(memory.MagicOpponents - 1, Opponents.ItemCount, Opponents.ItemCount - 1));
        OwnNote.Name = "QuickMagicOwnDecks";
        (View, _refresh) = DeckMatchup.Build("quick_magic.your_deck", Player, PictureAt, "quick_magic.bot_deck", Bot, PictureAt);
        Fill(memory.MagicPlayerDeck, memory.MagicBotDeck);
        Format.ItemSelected += _ => { _playerChose = _botChose = false; Fill(_memory.MagicPlayerDeck, _memory.MagicBotDeck); ShowOwnNote(); };
        Opponents.ItemSelected += _ => Refill();
        Player.ItemSelected += _ => _playerChose = true;
        Bot.ItemSelected += _ => _botChose = true;
    }

    public bool Commander => Format.Selected == 1;
    public int Bots => Commander ? Opponents.Selected + 1 : 1;

    // The entry after the last deck is the bot's surprise; the row is built before the lists are filled.
    private string PictureAt(int index) => (index >= 0 && index < _decks.Count ? _decks[index] : QuickMagicDeck.Surprise).Picture;

    private static string IdAt(List<QuickMagicDeck> decks, int index) =>
        index >= 0 && index < decks.Count ? decks[index].Id : QuickMagicDeck.RandomId;

    // Both lists hold the same decks in the same order; the bot's ends with the surprise.
    private void Fill(string player, string bot)
    {
        _decks = [.. QuickMagicDeck.Packaged(Commander), .. _own[Commander ? 1 : 0]];
        foreach (var (choice, wanted, fallback) in new[] { (Player, player, Commander ? 0 : 3), (Bot, bot, Commander ? _decks.Count : 4) })
        {
            choice.Clear();
            foreach (var deck in _decks) choice.AddItem(deck.Label);
            if (choice == Bot) choice.AddItem(QuickMagicDeck.Surprise.Label);
            // A deck the rules refuse at a table of several opponents stays in the list, so nobody looks for it in vain.
            for (var item = 0; item < _decks.Count; item++)
            {
                if (Seats(_decks[item])) continue;
                choice.SetItemDisabled(item, true); choice.SetItemTooltip(item, "quick_magic.one_opponent_only");
            }
            var index = wanted == QuickMagicDeck.RandomId && choice == Bot ? _decks.Count : _decks.FindIndex(deck => deck.Id == wanted && Seats(deck));
            choice.Select(index >= 0 ? index : fallback);
        }
        _refresh();
    }

    private bool Seats(QuickMagicDeck deck) => !deck.OneOpponentOnly || Bots == 1;

    // What the player picked stays picked; a remembered deck is selected once its file has been checked.
    private void Refill() => Fill(_playerChose ? IdAt(_decks, Player.Selected) : _memory.MagicPlayerDeck,
        _botChose ? IdAt(_decks, Bot.Selected) : _memory.MagicBotDeck);

    /// <summary>Checks the player's folder on a worker and adds what is playable.</summary>
    public async void LoadOwn(DeckLibrary library, Func<bool, IDeckSource?> source)
    {
        var token = _lifetime.Token;
        try
        {
            _checking = true;
            var entries = await Task.Run(library.Entries, token);
            var mine = entries.Select(entry => (Entry: entry, Commander: IsCommander(entry))).Where(item => item.Commander is not null).ToArray();
            if (mine.Length > 0) ShowOwnNote();
            foreach (var (entry, commander) in mine)
            {
                var side = commander == true ? 1 : 0;
                var deck = await Task.Run(() => source(commander == true) is { } rules ? QuickMagicDeck.Own(library, rules, entry) : null, token);
                if (token.IsCancellationRequested || !GodotObject.IsInstanceValid(Player)) return;
                if (deck is null) { _unplayable[side]++; continue; }
                _own[side].Add(deck);
                if (Commander == (side == 1)) Refill();
            }
            _checking = false;
            ShowOwnNote();
        }
        catch (OperationCanceledException) { }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidOperationException)
        {
            _checking = false;
            GD.PushWarning("The deck folder could not be read: " + ex.GetType().Name);
        }
    }

    private static bool? IsCommander(DeckLibrary.Entry entry) =>
        string.Equals(entry.FormatName, MagicFormat.Commander.Name, StringComparison.OrdinalIgnoreCase) ? true
        : string.Equals(entry.FormatName, MagicFormat.Constructed.Name, StringComparison.OrdinalIgnoreCase) ? false : null;

    private void ShowOwnNote()
    {
        if (!GodotObject.IsInstanceValid(OwnNote)) return;
        var side = Commander ? 1 : 0;
        OwnNote.Text = _checking ? "quick_magic.own.checking"
            : _own[side].Count + _unplayable[side] == 0 ? "quick_magic.own.none"
            : UiLocalization.Text("quick_magic.own.result", _own[side].Count, _unplayable[side]);
    }

    /// <summary>The table as chosen. A surprise and the seats beyond the first bot draw from every deck on offer, no deck twice while others are left.</summary>
    public MagicQuickMatch.Table Table(bool openingHandAssist)
    {
        var player = _decks[Player.Selected];
        var left = _decks.Where(deck => deck != player && Seats(deck)).ToList();
        string Draw()
        {
            if (left.Count == 0) left = _decks.Where(Seats).ToList();
            var deck = left[Random.Shared.Next(left.Count)]; left.Remove(deck);
            return deck.Text!();
        }
        var bots = new List<string>();
        if (Bot.Selected >= 0 && Bot.Selected < _decks.Count) { bots.Add(_decks[Bot.Selected].Text!()); left.Remove(_decks[Bot.Selected]); }
        while (bots.Count < Bots) bots.Add(Draw());
        return new MagicQuickMatch.Table(Commander, player.Text!(), bots, openingHandAssist);
    }

    public QuickStartMemory Remember(QuickStartMemory memory) => memory with
    {
        MagicCommander = Commander, MagicOpponents = Commander ? Bots : memory.MagicOpponents,
        MagicPlayerDeck = IdAt(_decks, Player.Selected), MagicBotDeck = IdAt(_decks, Bot.Selected),
    };

    public void Stop() { if (!_lifetime.IsCancellationRequested) _lifetime.Cancel(); }
}
