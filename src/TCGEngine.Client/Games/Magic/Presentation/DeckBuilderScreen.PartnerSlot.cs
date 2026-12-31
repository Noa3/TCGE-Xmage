// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using Godot;
using TCGEngine.Client.Localization;
using TCGEngine.Core;

namespace TCGEngine.Client.Presentation;

/// <summary>
/// Two commanders in the workshop (CR 702.124): under the commander slot a line for the second commander with its own
/// assign and return buttons. Shown only when the format allows one (<see cref="DeckBuilder.SupportsSecondLeader"/>) and a
/// commander is set; the rules (MagicPartner) say why two cards may not pair, and that sentence stands under the buttons.
/// </summary>
public partial class DeckBuilderScreen
{
    private Control? _partnerSlot;
    private Label? _partnerName;
    private Label? _partnerProblem;
    private object? _partnerProblemDeck;

    /// <summary>The second commander of the deck shown, or null; for checks.</summary>
    public CardDefinition? PartnerCommander => _builder?.SecondLeader;

    private void BuildPartnerSlot(Control commanderSlot)
    {
        var slot = FrontendStyle.Column(4); slot.Name = "PartnerCommanderSlot"; slot.Visible = false;
        _partnerSlot = slot;
        commanderSlot.AddChild(slot);
        _partnerName = FrontendStyle.Text("deck_partner.empty", 16, MatchStyle.Gold, true);
        _partnerName.Name = "PartnerCommanderName";
        _partnerName.AutoTranslateMode = AutoTranslateModeEnum.Disabled;
        slot.AddChild(_partnerName);
        var actions = new HFlowContainer(); slot.AddChild(actions);
        var assign = MatchStyle.Button("deck_partner.assign_button"); assign.Name = "AssignPartnerCommander";
        assign.TooltipText = "deck_partner.assign_help";
        actions.AddChild(assign);
        assign.Pressed += () =>
        {
            if (!CanUseWorkshopFileButton(assign) || _closeConfirmation is not null || _loadConfirmation is not null) return;
            string? id;
            if (Modern)
            {
                if (_catalogueInspectedDefinition is not { } shown) { ShowPartnerProblem(UiLocalization.Text("deck_commander.none_shown")); return; }
                id = shown.Id;
            }
            else
            {
                id = SelectedCardId(_treffer);
                if (id is null) { ShowPartnerProblem(UiLocalization.Text("deck_commander.select_first")); return; }
            }
            AssignPartner(id);
        };
        var clear = MatchStyle.Button("deck_partner.clear"); clear.Name = "ClearPartnerCommander";
        clear.TooltipText = "deck_partner.clear_tooltip";
        actions.AddChild(clear);
        clear.Pressed += () =>
        {
            if (!CanUseWorkshopFileButton(clear) || _closeConfirmation is not null || _loadConfirmation is not null) return;
            ShowPartnerProblem(null);
            _builder.ClearSecondLeader(); NeuZeichnen();
        };
        _partnerProblem = FrontendStyle.Text("", 14, MatchStyle.Danger, true);
        _partnerProblem.Name = "PartnerCommanderProblem"; _partnerProblem.Visible = false;
        _partnerProblem.AutoTranslateMode = AutoTranslateModeEnum.Disabled; // a rules sentence naming cards
        slot.AddChild(_partnerProblem);
    }

    /// <summary>Designates the second commander; the refusal, if any, is shown under the buttons. For the slot and for checks.</summary>
    public string? AssignPartner(string cardId)
    {
        var error = _builder.SetSecondLeader(cardId);
        if (error is not null) { ShowPartnerProblem(RulesText(error) ?? error); return error; }
        ShowPartnerProblem(null);
        NeuZeichnen();
        return null;
    }

    private void ShowPartnerProblem(string? text)
    {
        if (_partnerProblem is null || !IsInstanceValid(_partnerProblem)) return;
        _partnerProblem.Text = text ?? "";
        _partnerProblem.Visible = text is not null;
        _partnerProblemDeck = text is null ? null : _builder;
    }

    private void UpdatePartnerSlot()
    {
        if (_partnerSlot is null || _partnerName is null) return;
        _partnerSlot.Visible = _builder.SupportsSecondLeader && _commanderSlot.Visible && _builder.Leader is not null;
        if (!_partnerSlot.Visible || !ReferenceEquals(_partnerProblemDeck, _builder)) ShowPartnerProblem(null);
        if (!_partnerSlot.Visible) return;
        _partnerName.Text = _builder.SecondLeader is { } partner ? UiLocalization.Text("deck_partner.name", partner.Name)
            : UiLocalization.Text("deck_partner.empty");
    }
}
