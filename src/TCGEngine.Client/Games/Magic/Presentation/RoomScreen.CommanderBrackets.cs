// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using Godot;
using TCGEngine.Client.Localization;
using TCGEngine.Server;

namespace TCGEngine.Client.Presentation;

public partial class RoomScreen
{
    private VBoxContainer _commanderBracketGroup = null!;
    private OptionButton _commanderBracketChoice = null!;
    private Label _commanderBracketHelp = null!;

    partial void AddGameSetupChoice(VBoxContainer parent)
    {
        _commanderBracketGroup = Column(7); parent.AddChild(_commanderBracketGroup);
        _commanderBracketGroup.AddChild(MatchStyle.Label("commander_bracket.select", 14, MatchStyle.Muted));
        _commanderBracketChoice = new OptionButton
        {
            Name = "CommanderBracketSelection", CustomMinimumSize = new Vector2(0, 42),
            FitToLongestItem = false, TextOverrunBehavior = TextServer.OverrunBehavior.TrimEllipsis,
        };
        _commanderBracketChoice.AddItem("", 0);
        for (var level = CommanderBrackets.Minimum; level <= CommanderBrackets.Maximum; level++)
            _commanderBracketChoice.AddItem("", level);
        _commanderBracketGroup.AddChild(_commanderBracketChoice);
        _commanderBracketHelp = Wrapped("", 13, MatchStyle.Muted); _commanderBracketGroup.AddChild(_commanderBracketHelp);
        _commanderBracketChoice.ItemSelected += index =>
        {
            if (!IsInsideTree() || !IsVisibleInTree() || IsQueuedForDeletion()
                || !_commanderBracketChoice.IsVisibleInTree() || _commanderBracketChoice.IsQueuedForDeletion()
                || _commanderBracketChoice.Disabled || !BeforeMatch || !CommanderBracketPresentation.AppliesTo(_room)
                || Mine is not { Connected: true } mine || string.IsNullOrEmpty(mine.DeckId)
                || index < 0 || index > CommanderBrackets.Maximum) return;
            int? value = index == 0 ? null : (int)index;
            if (mine.CommanderBracket == value) return;
            Submit(new ChooseDeckMessage { LobbyId = _room.LobbyId, DeckId = mine.DeckId, CommanderBracket = value });
        };
    }

    partial void RefreshGameSetupChoice()
    {
        if (!IsInstanceValid(this) || !IsInsideTree() || IsQueuedForDeletion() || _commanderBracketChoice is null) return;
        var applicable = CommanderBracketPresentation.AppliesTo(_room);
        var mine = Mine;
        _commanderBracketGroup.Visible = applicable && BeforeMatch && mine is not null;
        _commanderBracketChoice.SetItemText(0, UiLocalization.Text("commander_bracket.unknown"));
        for (var level = CommanderBrackets.Minimum; level <= CommanderBrackets.Maximum; level++)
            _commanderBracketChoice.SetItemText(level, UiLocalization.Text("commander_bracket.option", level));
        _commanderBracketChoice.TooltipText = UiLocalization.Text("commander_bracket.help");
        _commanderBracketHelp.Text = UiLocalization.Text("commander_bracket.help");
        var selected = mine?.CommanderBracket is >= CommanderBrackets.Minimum and <= CommanderBrackets.Maximum
            && !string.IsNullOrEmpty(mine.DeckId) ? mine.CommanderBracket.Value : 0;
        if (_commanderBracketChoice.Selected != selected) _commanderBracketChoice.Select(selected);
        _commanderBracketChoice.Disabled = !applicable || !CanEditSetup || mine is not { Connected: true }
            || string.IsNullOrEmpty(mine.DeckId) || !_decks.Contains(mine.DeckId)
            || Busy<ChooseDeckMessage>() || Busy<SetReadyMessage>();
        for (var index = 0; index < _cards.Count; index++)
            _cards[index].ApplyCommanderBracket(_room, _room.Seats[index]);
    }

    private partial class SeatCard
    {
        private readonly Label _commanderBracket = Wrapped("", 14, MatchStyle.Gold);
        partial void AddGameNote(VBoxContainer parent)
        {
            _commanderBracket.MouseFilter = MouseFilterEnum.Pass;
            parent.AddChild(_commanderBracket);
        }
        public void ApplyCommanderBracket(LobbyView room, SeatView seat)
        {
            _commanderBracket.Name = "CommanderBracket" + seat.Index;
            _commanderBracket.Visible = seat.Occupied && CommanderBracketPresentation.AppliesTo(room);
            _commanderBracket.Text = _commanderBracket.Visible ? CommanderBracketPresentation.Caption(seat) : "";
            _commanderBracket.TooltipText = _commanderBracket.Visible ? UiLocalization.Text("commander_bracket.help") : "";
        }
    }
}
