// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using Godot;
using TCGEngine.Client.Net;

namespace TCGEngine.Client.Presentation;

public partial class LoginScreen
{
    private bool _xmageServers;

    // XMage's guest rule: 1-40 ASCII letters, digits or underscores (ConnectTargets.IsUsableGuestName).
    partial void GuestNameNotice(ref string key) => key = "login.xmage_name_invalid";

    /// <summary>
    /// The connect window of the edition: which XMage server, under which name, one button. XMage's guests need no account, and
    /// this client offers none, so the two modes, the password and the registration are not shown.
    /// </summary>
    partial void TidyOnlineForServers()
    {
        if (UiLook.Edition?.EntryMenu != "xmage") return;
        _xmageServers = true;
        _modes.Visible = false; _registrationToggle.Visible = false; _footer.Visible = false;
        _addressField.GetChild<Label>(0).Text = "xmage.server.address";
        _address.PlaceholderText = "example.org:" + ConnectTargets.XmagePort.ToString(System.Globalization.CultureInfo.InvariantCulture);
        _name.MaxLength = ConnectTargets.GuestNameMaximum;
        var hint = FrontendStyle.Text("xmage.name_hint", 14, MatchStyle.Muted, true); hint.Name = "GuestNameHint";
        _fields.AddChild(hint); _fields.MoveChild(hint, _nameField.GetIndex() + 1);
        // The panel is as tall as what it holds.
        var scroll = (ScrollContainer)_fields.GetParent();
        void Fit()
        {
            var height = Mathf.Min((int)_fields.GetCombinedMinimumSize().Y + 4, Mathf.Max(160, (int)Size.Y - 260));
            if ((int)scroll.CustomMinimumSize.Y != height) scroll.CustomMinimumSize = new Vector2(0, height);
        }
        _online.SizeFlagsVertical = SizeFlags.ShrinkBegin; _side.Alignment = BoxContainer.AlignmentMode.Begin;
        _fields.MinimumSizeChanged += Fit; Resized += Fit; Fit();
        ShowGameServer(ConnectTargets.Resolve(SelectedServerId));
    }

    partial void ShowGameServer(ConnectTarget target)
    {
        if (!_xmageServers) return;
        // An offered server has a name; only another one is typed, without the scheme a player never sees.
        var typed = target.Id == ConnectTargets.CustomId;
        _addressField.Visible = typed;
        if (!typed || !ConnectTargets.IsXmageAddress(_address.Text)) return;
        _address.Text = ConnectTargets.ForAddress(_address.Text).Id == ConnectTargets.CustomId ? ConnectTargets.XmageEndpoint(_address.Text) ?? "" : "";
    }

    partial void ReadGameServer(ref string address, ref bool handled, ref string refusal)
    {
        if (!_xmageServers) return;
        handled = true;
        if (ConnectTargets.XmageEndpoint(address) is { } endpoint) address = ConnectTargets.XmageAddress(endpoint);
        else refusal = "xmage.server.address_invalid";
    }
}
