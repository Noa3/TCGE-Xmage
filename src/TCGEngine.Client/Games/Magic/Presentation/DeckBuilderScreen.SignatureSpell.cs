// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using Godot;
using TCGEngine.Client.Localization;
using TCGEngine.Core;

namespace TCGEngine.Client.Presentation;

/// <summary>
/// Oathbreaker in the workshop: the commander slot is the Oathbreaker, and beside it a slot for the signature spell
/// with its own assign and return buttons. Shown only for a format the rules give a signature spell
/// (<see cref="SignatureSpellEditing"/>); every other format looks exactly as before.
/// </summary>
public partial class DeckBuilderScreen
{
    private Control? _signatureSlot;
    private Label? _signatureName;
    private Label? _signatureProblem;
    private object? _signatureProblemDeck; // the draft (DeckBuilder) the refusal was given for
    private Button? _assignCommander;

    /// <summary>The signature spell adapter of the deck shown, or null; for checks.</summary>
    public ISignatureSpellDeck? SignatureSpellDeck => SignatureSpellEditing.For(_builder);

    private void BuildSignatureSlot(Control commanderSlot)
    {
        _assignCommander = commanderSlot.FindChild("AssignCommander", true, false) as Button;
        var slot = FrontendStyle.Column(4); slot.Name = "SignatureSpellSlot"; slot.Visible = false;
        _signatureSlot = slot;
        commanderSlot.AddChild(slot);
        _signatureName = FrontendStyle.Text("deck_signature.empty", 16, MatchStyle.Gold, true);
        _signatureName.Name = "SignatureSpellName";
        _signatureName.AutoTranslateMode = AutoTranslateModeEnum.Disabled;
        slot.AddChild(_signatureName);
        var actions = new HFlowContainer(); slot.AddChild(actions);
        var assign = MatchStyle.Button("deck_signature.assign_button"); assign.Name = "AssignSignatureSpell";
        assign.TooltipText = "deck_signature.assign_help";
        actions.AddChild(assign);
        assign.Pressed += () =>
        {
            if (!CanUseWorkshopFileButton(assign) || _closeConfirmation is not null || _loadConfirmation is not null) return;
            if (SignatureSpellEditing.For(_builder) is not { } deck) return;
            string? id;
            if (Modern)
            {
                if (_catalogueInspectedDefinition is not { } shown) { ShowSignatureProblem(UiLocalization.Text("deck_signature.none_shown")); return; }
                id = shown.Id;
            }
            else
            {
                id = SelectedCardId(_treffer);
                if (id is null) { ShowSignatureProblem(UiLocalization.Text("deck_commander.select_first")); return; }
            }
            // The rules decide whether the card can be the signature spell and say why not.
            var error = deck.SetSignatureSpell(id);
            if (error is not null) { ShowSignatureProblem(RulesText(error) ?? error); return; }
            ShowSignatureProblem(null);
            NeuZeichnen();
        };
        var clear = MatchStyle.Button("deck_signature.clear"); clear.Name = "ClearSignatureSpell";
        clear.TooltipText = "deck_signature.clear_tooltip";
        actions.AddChild(clear);
        clear.Pressed += () =>
        {
            if (!CanUseWorkshopFileButton(clear) || _closeConfirmation is not null || _loadConfirmation is not null) return;
            if (SignatureSpellEditing.For(_builder) is not { } deck) return;
            ShowSignatureProblem(null);
            deck.ClearSignatureSpell(); NeuZeichnen();
        };
        // A refusal stands right under the buttons that were pressed, not at the end of the validation list, which
        // scrolls out of view once a deck has several open points.
        _signatureProblem = FrontendStyle.Text("", 14, MatchStyle.Danger, true);
        _signatureProblem.Name = "SignatureSpellProblem"; _signatureProblem.Visible = false;
        _signatureProblem.AutoTranslateMode = AutoTranslateModeEnum.Disabled; // a rules sentence naming a card
        slot.AddChild(_signatureProblem);
    }

    /// <summary>Shows why the last press of the slot did nothing, or clears it (null) once a press succeeded.</summary>
    private void ShowSignatureProblem(string? text)
    {
        if (_signatureProblem is null || !IsInstanceValid(_signatureProblem)) return;
        _signatureProblem.Text = text ?? "";
        _signatureProblem.Visible = text is not null;
        _signatureProblemDeck = text is null ? null : _builder;
        if (text is null) return;
        // Brought into view inside the scrolled column that holds the slot.
        for (var parent = _signatureProblem.GetParent(); parent is not null; parent = parent.GetParent())
            if (parent is ScrollContainer scroll) { Callable.From(() => { if (IsInstanceValid(scroll) && IsInstanceValid(_signatureProblem)) scroll.EnsureControlVisible(_signatureProblem); }).CallDeferred(); break; }
    }

    /// <summary>Oathbreaker wording for the commander slot and the signature spell line; called after the commander slot.</summary>
    private void UpdateSignatureSlot()
    {
        if (_signatureSlot is null || _signatureName is null) return;
        var deck = SignatureSpellEditing.For(_builder);
        _signatureSlot.Visible = deck is not null && _commanderSlot.Visible;
        // A refusal belongs to the draft it was given for: another deck or format drops it.
        if (!_signatureSlot.Visible || !ReferenceEquals(_signatureProblemDeck, _builder)) ShowSignatureProblem(null);
        if (_assignCommander is not null)
            _assignCommander.Text = deck is null ? "deck_commander.assign_button" : "deck_oathbreaker.assign_button";
        if (deck is null) return;
        _commanderName.Text = _builder.Commander is { } oathbreaker ? UiLocalization.Text("deck_target.oathbreaker_name", oathbreaker.Name)
            : UiLocalization.Text("deck_target.oathbreaker_empty");
        _signatureName.Text = deck.SignatureSpell is { } spell ? UiLocalization.Text("deck_signature.name", spell.Name)
            : UiLocalization.Text("deck_signature.empty");
    }

    /// <summary>Whether a deck row is the signature spell: marked, and changed only through its slot.</summary>
    private bool IsSignatureRow(CardDefinition card) => SignatureSpellEditing.For(_builder)?.SignatureSpell?.Id == card.Id
        || _builder?.SecondLeader?.Id == card.Id; // the second commander is changed only through its slot too
}
