// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using Godot;
using TCGEngine.Client.Localization;
using TCGEngine.Server;

namespace TCGEngine.Client.Presentation;

/// <summary>The create form: format, set, seats and pick timer as the server's catalogue offers them.</summary>
public partial class LimitedEventScreen
{
    private VBoxContainer _formNoticeHost = null!;
    private Label _collation = null!;
    private string _formCatalogKey = string.Empty;

    private void BuildForm()
    {
        _form = FrontendStyle.Surface(24, featured: true); _form.Name = "LimitedCreateForm"; AddChild(_form);
        var column = FrontendStyle.Column(10); _form.AddChild(column);
        column.AddChild(FrontendStyle.Heading("limited.create.title", 30));
        var scroll = FrontendStyle.Scroll("LimitedCreateFields"); column.AddChild(scroll);
        var fields = FrontendStyle.Column(12); fields.SizeFlagsHorizontal = SizeFlags.ExpandFill; scroll.AddChild(fields);
        _name = FrontendStyle.Input("LimitedCreateName", "limited.create.name_placeholder");
        fields.AddChild(FrontendStyle.Field("limited.create.name", _name));
        _format = FrontendStyle.Choice("LimitedCreateFormat");
        fields.AddChild(FrontendStyle.Field("limited.create.format", _format));
        _formatInfo = Plain("", 14, MatchStyle.Muted, true); _formatInfo.Name = "LimitedFormatInfo";
        fields.AddChild(_formatInfo);
        _set = FrontendStyle.Choice("LimitedCreateSet");
        _set.AutoTranslateMode = AutoTranslateModeEnum.Disabled;
        fields.AddChild(FrontendStyle.Field("limited.create.set", _set));
        var row = FrontendStyle.Row(); fields.AddChild(row);
        _seats = FrontendStyle.Choice("LimitedCreateSeats");
        _seats.AutoTranslateMode = AutoTranslateModeEnum.Disabled;
        var seats = FrontendStyle.Field("limited.create.seats", _seats); seats.SizeFlagsHorizontal = SizeFlags.ExpandFill; row.AddChild(seats);
        _timer = FrontendStyle.Choice("LimitedCreateTimer");
        _timer.AutoTranslateMode = AutoTranslateModeEnum.Disabled;
        var timer = FrontendStyle.Field("limited.create.timer", _timer); timer.SizeFlagsHorizontal = SizeFlags.ExpandFill; row.AddChild(timer);
        _private = FrontendStyle.Toggle("LimitedCreatePrivate", "limited.create.private");
        _private.TooltipText = "limited.create.private_help";
        fields.AddChild(_private); _private.Visible = OffersPrivate;
        fields.AddChild(FrontendStyle.Text("limited.create.bots_note", 14, MatchStyle.Muted, true));
        _collation = Plain("", 13, MatchStyle.Muted, true); _collation.Name = "LimitedCollationNotice";
        fields.AddChild(_collation);
        _formNoticeHost = FrontendStyle.Column(4); column.AddChild(_formNoticeHost);
        _create = FrontendStyle.Action("limited.create.submit", true); _create.Name = "LimitedCreate";
        _create.Pressed += CreateEvent;
        column.AddChild(_create);
        _format.ItemSelected += _ => RefreshFormatChoice();
        RefreshFormLanguage();
    }

    /// <summary>Fills the choices from the catalogue the first time it arrives (and when another server sent one).</summary>
    private void RefreshForm()
    {
        var catalog = _session.Catalog;
        var key = catalog is null ? "" : catalog.DataVersion + "|" + string.Join(",", catalog.Formats.Select(f => f.Name))
            + "|" + string.Join(",", catalog.Sets.Where(s => s.Offered).Select(s => s.Code));
        if (key != _formCatalogKey)
        {
            _formCatalogKey = key;
            var chosenFormat = SelectedString(_format);
            var chosenSet = SelectedString(_set);
            _format.Clear();
            foreach (var format in catalog?.Formats ?? Array.Empty<LimitedFormatView>())
            {
                _format.AddItem(FormatName(format.Name));
                _format.SetItemMetadata(_format.ItemCount - 1, format.Name);
            }
            SelectString(_format, chosenFormat);
            _set.Clear();
            foreach (var set in LimitedEventLabels.OfferedSets(catalog))
            {
                var share = (int)Math.Round(set.ExpectedPackShare * 100); // a server that opens other packs than ours names no share
                _set.AddItem(share > 0 ? UiLocalization.Text("limited.create.set_option", set.Name, set.Code, share) : $"{set.Name} ({set.Code})");
                _set.SetItemMetadata(_set.ItemCount - 1, set.Code);
            }
            SelectString(_set, chosenSet);
            RefreshFormatChoice();
        }
        _collation.Text = catalog is null ? UiLocalization.Text("limited.catalog.loading")
            : ServerTextLocalization.Localize(catalog.CollationNotice);
        _create.Disabled = _pending is not null || _format.ItemCount == 0 || _set.ItemCount == 0;
        if (catalog is not null && _set.ItemCount == 0) Notice("limited.create.no_sets", true);
    }

    private LimitedFormatView? ChosenFormat() =>
        _session.Catalog?.Formats.FirstOrDefault(format => format.Name == SelectedString(_format));

    /// <summary>Seat counts and the pick timer follow the chosen format; a sealed format has no picks to time.</summary>
    private void RefreshFormatChoice()
    {
        var format = ChosenFormat();
        var chosenSeats = _seats.Selected >= 0 ? _seats.GetItemMetadata(_seats.Selected).AsInt32() : 8;
        _seats.Clear();
        foreach (var count in LimitedEventLabels.SeatChoices(format))
        {
            _seats.AddItem(count.ToString(System.Globalization.CultureInfo.InvariantCulture));
            _seats.SetItemMetadata(_seats.ItemCount - 1, count);
        }
        var at = Enumerable.Range(0, _seats.ItemCount).FirstOrDefault(i => _seats.GetItemMetadata(i).AsInt32() == chosenSeats, _seats.ItemCount - 1);
        if (_seats.ItemCount > 0) _seats.Select(at);
        _seats.Disabled = _seats.ItemCount <= 1;
        var drafting = format is { PicksPerPass: > 0 };
        FillTimer(format?.FirstPickSeconds ?? []);
        _timer.Disabled = !drafting;
        if (!drafting && _timer.ItemCount > 0) _timer.Select(0);
        _formatInfo.Text = format is null ? "" : format.Teams
            ? UiLocalization.Text(drafting ? "limited.format.info_team_draft" : "limited.format.info_team_sealed",
                drafting ? format.PacksPerPlayer : format.PacksPerTeam, format.MinimumDeckSize)
            : drafting
                ? UiLocalization.Text("limited.format.info_draft", format.PacksPerPlayer, format.PicksPerPass, format.MinimumDeckSize)
                : UiLocalization.Text("limited.format.info_sealed", format.PacksPerPlayer, format.MinimumDeckSize);
    }

    /// <summary>Choices whose captions come from the catalogue are rebuilt in the new language.</summary>
    private void RefreshFormLanguage()
    {
        FillTimer(ChosenFormat()?.FirstPickSeconds ?? []);
        _formCatalogKey = "";
    }

    /// <summary>The time per pick: our own server's limits, or those a format names, whose first one is the usual choice.</summary>
    private void FillTimer(IReadOnlyList<int> named)
    {
        var chosen = _timer.Selected >= 0 ? _timer.GetItemMetadata(_timer.Selected).AsInt32() : -1;
        var usual = named.Count > 0 ? named[0] : 0;
        _timer.Clear();
        foreach (var seconds in named.Count > 0 ? named.Order() : LimitedEventLabels.PickTimerChoices.AsEnumerable())
        {
            _timer.AddItem(seconds == 0 ? UiLocalization.Text("limited.create.timer_none")
                : UiLocalization.Text(named.Count > 0 ? "limited.create.timer_first" : "limited.create.timer_seconds", seconds));
            _timer.SetItemMetadata(_timer.ItemCount - 1, seconds);
        }
        int At(int value) => Enumerable.Range(0, _timer.ItemCount).FirstOrDefault(i => _timer.GetItemMetadata(i).AsInt32() == value, -1);
        _timer.Select(At(chosen) is >= 0 and var kept ? kept : Math.Max(0, At(usual)));
    }

    private void CreateEvent()
    {
        if (_pending is not null || ChosenFormat() is not { } format || SelectedString(_set).Length == 0) return;
        var seats = _seats.Selected >= 0 ? _seats.GetItemMetadata(_seats.Selected).AsInt32() : format.MinPlayers;
        var seconds = format.PicksPerPass > 0 && _timer.Selected >= 0 ? _timer.GetItemMetadata(_timer.Selected).AsInt32() : 0;
        Request(new CreateLimitedEventMessage
        {
            RequestId = NewId(),
            Name = _name.Text.Trim(),
            Format = format.Name,
            SetCode = SelectedString(_set),
            MaxPlayers = seats,
            PickSeconds = seconds,
            Private = OffersPrivate && _private.ButtonPressed,
        });
    }

    private static string SelectedString(OptionButton choice) =>
        choice.Selected >= 0 && choice.GetItemMetadata(choice.Selected).VariantType == Variant.Type.String
            ? choice.GetItemMetadata(choice.Selected).AsString() : "";

    private static void SelectString(OptionButton choice, string value)
    {
        for (var i = 0; i < choice.ItemCount; i++)
            if (choice.GetItemMetadata(i).AsString() == value) { choice.Select(i); return; }
        if (choice.ItemCount > 0) choice.Select(0);
    }
}
