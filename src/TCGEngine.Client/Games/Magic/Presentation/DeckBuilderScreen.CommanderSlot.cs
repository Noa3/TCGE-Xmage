// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using Godot;
using TCGEngine.Client.Localization;
using TCGEngine.Core;

namespace TCGEngine.Client.Presentation;

// The commander slot of the deck workshop: Magic's decks of a commander format hold one card beside the deck.
public partial class DeckBuilderScreen
{
    private Control _commanderSlot = null!;
    private Label _commanderName = null!;

    partial void AddGameFormatArea(Control column)
    {
        var slot = FrontendStyle.Column(4); _commanderSlot = slot; column.AddChild(slot);
        _commanderName = FrontendStyle.Text("deck_commander.title", 16, MatchStyle.Gold, true);
        slot.AddChild(_commanderName);
        var actions = new HFlowContainer(); slot.AddChild(actions);
        var assign = MatchStyle.Button("deck_commander.assign_button"); assign.Name = "AssignCommander";
        // The players' arrangement shows one card beside the deck, and that is the card every control under it
        // means; the earlier arrangement has no such card and takes the marked search result.
        assign.TooltipText = Modern ? "deck_commander.assign_shown_help"
            : "deck_commander.assign_classic_help";
        actions.AddChild(assign);
        assign.Pressed += () =>
        {
            if (!CanUseWorkshopFileButton(assign) || _closeConfirmation is not null || _loadConfirmation is not null) return;
            if (Modern)
            {
                if (_catalogueInspectedDefinition is not { } shown) SetzeStatus(UiLocalization.Text("deck_commander.none_shown"), true);
                else AssignShownCommander(shown);
                return;
            }
            var id = SelectedCardId(_treffer);
            if (id is null) { SetzeStatus(UiLocalization.Text("deck_commander.select_first"), true); return; }
            var error = RulesText(_builder.SetLeader(id));
            if (error is not null) { SetzeStatus(error, true); return; }
            NeuZeichnen();
        };
        var clear = MatchStyle.Button("deck_commander.return_to_main_deck"); clear.Name = "ClearCommander";
        clear.TooltipText = "deck_commander.clear_tooltip";
        actions.AddChild(clear);
        clear.Pressed += () =>
        {
            if (!CanUseWorkshopFileButton(clear) || _closeConfirmation is not null || _loadConfirmation is not null) return;
            _builder.ClearLeader(); NeuZeichnen();
        };
        BuildSignatureSlot(slot);
        BuildPartnerSlot(slot);
    }

    /// <summary>
    /// Makes the shown card the commander, in the printing the deck already holds where it holds one.
    /// </summary>
    /// <remarks>
    /// A deck text cannot hold a second printing of its commander: the readers refuse it. A deck that holds
    /// the card in a printing the player picked therefore gets that printing as its commander, not the shown
    /// one beside it, and a deck that holds it in several is left as it is until one of them remains.
    /// What the rules do when a card becomes the commander - one copy of it stays - is said where it takes cards.
    /// The commander's own copy is not counted as held: another printing of the commander shown and assigned
    /// replaces the commander's one copy, which is how the deck builder takes that request.
    /// </remarks>
    private void AssignShownCommander(CardDefinition shown)
    {
        var cards = _builder.CardNames();
        var current = _builder.Leader;
        var changesPrinting = current is not null && current.Name.Equals(shown.Name, StringComparison.OrdinalIgnoreCase)
            && !current.Id.Equals(shown.Id, StringComparison.OrdinalIgnoreCase);
        var held = _builder.Cards.Where(id => cards.TryGetValue(id, out var card) && card.Name.Equals(shown.Name, StringComparison.OrdinalIgnoreCase)
                && !(changesPrinting && id.Equals(current!.Id, StringComparison.OrdinalIgnoreCase)))
            .Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
        if (held.Length > 1)
        {
            SetzeStatus(UiLocalization.Text("deck_commander.several_printings", shown.Name), true);
            return;
        }
        var tookHeld = held.Length == 1 && !held[0].Equals(shown.Id, StringComparison.OrdinalIgnoreCase);
        var commander = tookHeld ? held[0] : shown.Id;
        var copies = _builder.CountOf(commander);
        var error = RulesText(_builder.SetLeader(commander));
        if (error is not null)
        {
            // The rules answered for the printing in the deck while the player looks at another one.
            SetzeStatus(tookHeld ? UiLocalization.Text("deck_commander.held_was_tried", error) : error, true);
            return;
        }
        NeuZeichnen();
        if (tookHeld && copies > 1) SetzeStatus(UiLocalization.Text("deck_commander.took_held_copies_dropped", shown.Name, copies - 1));
        else if (copies > 1) SetzeStatus(UiLocalization.Text("deck_commander.copies_dropped", shown.Name, copies - 1));
        else if (tookHeld) SetzeStatus(UiLocalization.Text("deck_commander.took_held", shown.Name));
        else if (changesPrinting && _builder.Leader?.Id.Equals(shown.Id, StringComparison.OrdinalIgnoreCase) == true)
            SetzeStatus(UiLocalization.Text("deck_commander.printing_changed", shown.Name));
    }

    partial void FormatRulesSuffix(DeckBuildRules rules, ref string suffix)
    {
        if (rules.HasLeaderRules) suffix = "_commander";
    }

    partial void UpdateGameFormatArea(DeckBuildRules rules)
    {
        _commanderSlot.Visible = rules.HasLeaderRules;
        _commanderName.Text = _builder.Leader is { } commander ? UiLocalization.Text("deck_target.commander_name", commander.Name)
            : UiLocalization.Text("deck_target.commander_empty");
        UpdateSignatureSlot();
        UpdatePartnerSlot();
    }
}
