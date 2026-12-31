// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Games.Magic;
using Godot;
using TCGEngine.Server;

namespace TCGEngine.Client.Presentation;

/// <summary>Local creation defaults only; never credentials, deck contents or live room state.</summary>
internal sealed record RoomCreationPreferences
{
    public string Name { get; init; } = "";
    public string Arrangement { get; init; } = LobbyFormat.Duel;
    public int Seats { get; init; } = 2;
    public int TurnLimit { get; init; }
    /// <summary>The games a player has to win, for a server that offers the length of a match.</summary>
    public int MatchWins { get; init; } = 1;
    /// <summary>Each player's minutes for the whole match, for a server that offers such a clock.</summary>
    public int PlayerClock { get; init; } = 25;
    public bool Private { get; init; }
    public string Mulligan { get; init; } = "auto";
    public bool OpeningHandAssist { get; init; }
    /// <summary>Magic only: the Planechase room option (CR 901).</summary>
    public bool Planechase { get; init; }
    /// <summary>Magic only: the host's planar-deck selection; empty is the automatic planar decks.</summary>
    public IReadOnlyList<string> PlanechasePlanes { get; init; } = Array.Empty<string>();
    /// <summary>Magic only: the Vanguard room option (CR 902).</summary>
    public bool Vanguard { get; init; }
    /// <summary>Magic only: the host's avatar per seat as last edited (<c>""</c> = random); fitted to the room when sent.</summary>
    public IReadOnlyList<string> VanguardAvatars { get; init; } = Array.Empty<string>();

    private static string Section(string format) => "format:" + Uri.EscapeDataString(format);
    private static RoomCreationPreferences Defaults(string format)
    {
        var magic = MagicFormat.ByName(format);
        var commander = magic?.CommanderMaxCopies is not null;
        return new()
        {
            Arrangement = commander ? magic!.TeamFormat ? LobbyFormat.CommanderTwoVersusTwo : LobbyFormat.Commander : LobbyFormat.Duel,
            Seats = commander ? 4 : 2,
            Mulligan = magic is null ? "none" : "auto"
        };
    }

    private static Error Read(ConfigFile config, string? path)
    {
        if (path is null) return Error.FileNotFound;
        try
        {
            var file = new FileInfo(ProjectSettings.GlobalizePath(path));
            if (file.Exists && file.Length > 65536) return Error.Failed;
            return config.Load(path);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException) { return Error.Failed; }
    }

    public static string LastFormat(string? path)
    {
        using var config = new ConfigFile();
        if (Read(config, path) != Error.Ok) return "";
        var value = config.GetValue("selection", "game_format", "");
        return value.VariantType == Variant.Type.String ? value.AsString() : "";
    }

    public static RoomCreationPreferences Load(string? path, string format, out Error error)
    {
        var defaults = Defaults(format);
        using var config = new ConfigFile(); error = Read(config, path);
        if (error != Error.Ok) return defaults;
        var section = Section(format);
        string Text(string key, string fallback)
        {
            var value = config.GetValue(section, key, fallback);
            return value.VariantType == Variant.Type.String && value.AsString().Length <= 256 ? value.AsString() : fallback;
        }
        int Number(string key, int fallback, params int[] allowed)
        {
            var value = config.GetValue(section, key, fallback);
            return value.VariantType == Variant.Type.Int && allowed.Any(number => number == value.AsInt64())
                ? (int)value.AsInt64() : fallback;
        }
        var arrangement = Text("arrangement", defaults.Arrangement);
        var mulligan = Text("mulligan", defaults.Mulligan);
        var privacy = config.GetValue(section, "private", false);
        var openingHandAssistValue = config.GetValue(section, "opening_hand_assist", false);
        var planechase = config.GetValue(section, "planechase", false);
        var planes = config.GetValue(section, "planechase_planes", "");
        var vanguard = config.GetValue(section, "vanguard", false);
        var avatars = config.GetValue(section, "vanguard_avatars", "");
        return defaults with
        {
            Name = Text("name", ""),
            Arrangement = LobbyFormat.All
                .Contains(arrangement, StringComparer.Ordinal) ? arrangement : defaults.Arrangement,
            Seats = Number("seats", defaults.Seats, 2, 3, 4, 5, 6),
            TurnLimit = Number("turn_limit", 0, 0, 120, 300, 600),
            MatchWins = Number("match_wins", defaults.MatchWins, 1, 2, 3),
            PlayerClock = Number("player_clock", defaults.PlayerClock, 0, 10, 25, 50, 90),
            Private = privacy.VariantType == Variant.Type.Bool && privacy.AsBool(),
            Mulligan = MagicFormat.ByName(format) is null ? "none" : MagicMulligans.IsValid(mulligan) ? mulligan : "auto",
            // Masked the same way as Mulligan: a format that does not support the assist never
            // restores it as on, even if the saved file still carries an old "true" from before
            // the player switched games.
            OpeningHandAssist = OpeningHandAssistPresentation.IsSupported(null, format)
                && openingHandAssistValue.VariantType == Variant.Type.Bool && openingHandAssistValue.AsBool(),
            Planechase = MagicFormat.ByName(format) is not null && planechase.VariantType == Variant.Type.Bool && planechase.AsBool(),
            // A saved selection the rules no longer accept (a card dropped from the implemented list) falls back to
            // the automatic decks rather than offering a room the server would refuse.
            PlanechasePlanes = MagicFormat.ByName(format) is null || planes.VariantType != Variant.Type.String
                || planes.AsString().Length > 8192 ? Array.Empty<string>()
                : PlanechasePresentation.UsableSelection(MagicPlanechase.ParseSelection(planes.AsString())),
            Vanguard = MagicFormat.ByName(format) is not null && vanguard.VariantType == Variant.Type.Bool && vanguard.AsBool(),
            // Names the rules no longer run come back as random seats; the seat count is fitted when the room is created.
            VanguardAvatars = MagicFormat.ByName(format) is null || avatars.VariantType != Variant.Type.String
                || avatars.AsString().Length > 8192 ? Array.Empty<string>()
                : VanguardPresentation.Fit(MagicVanguard.ParseSeats(avatars.AsString()), Math.Min(6, MagicVanguard.ParseSeats(avatars.AsString()).Count))
        };
    }

    public Error Save(string? path, string format, bool rememberSelection = true)
        => Write(path, format, rememberSelection, false, out _);

    public Error Recover(string? path, string format, out string? backup)
        => Write(path, format, true, true, out backup);

    private Error Write(string? path, string format, bool rememberSelection, bool recoverUnreadable, out string? backup)
    {
        backup = null;
        if (path is null || string.IsNullOrEmpty(format)) return recoverUnreadable ? Error.InvalidParameter : Error.Ok;
        using var config = new ConfigFile();
        var error = Read(config, path);
        if (recoverUnreadable)
        {
            // Never replace a file that became valid while confirmation was open.
            if (error is Error.Ok or Error.FileNotFound) return Error.AlreadyInUse;
            try
            {
                var file = new FileInfo(ProjectSettings.GlobalizePath(path));
                if (!file.Exists || (file.Attributes & (FileAttributes.ReparsePoint | FileAttributes.Directory)) != 0
                    || !(error is Error.ParseError or Error.FileCorrupt || file.Length > 65536)) return error;
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException) { return Error.Failed; }
            config.Clear(); // A failed parser may have populated a partial, untrusted document.
        }
        else if (error != Error.Ok && error != Error.FileNotFound) return error;
        var section = Section(format);
        if (rememberSelection) config.SetValue("selection", "game_format", format);
        config.SetValue(section, "name", Name.Length <= 256 ? Name : Name[..256]);
        config.SetValue(section, "arrangement", Arrangement); config.SetValue(section, "seats", Seats);
        config.SetValue(section, "match_wins", MatchWins); config.SetValue(section, "player_clock", PlayerClock);
        config.SetValue(section, "turn_limit", TurnLimit); config.SetValue(section, "private", Private);
        config.SetValue(section, "mulligan", MagicFormat.ByName(format) is null ? "none" : Mulligan);
        config.SetValue(section, "opening_hand_assist",
            OpeningHandAssistPresentation.IsSupported(null, format) && OpeningHandAssist);
        config.SetValue(section, "planechase", MagicFormat.ByName(format) is not null && Planechase);
        config.SetValue(section, "planechase_planes", MagicFormat.ByName(format) is null ? ""
            : MagicPlanechase.FormatSelection(PlanechasePlanes));
        config.SetValue(section, "vanguard", MagicFormat.ByName(format) is not null && Vanguard);
        config.SetValue(section, "vanguard_avatars", MagicFormat.ByName(format) is null ? ""
            : MagicVanguard.FormatSeats(VanguardAvatars));
        var destination = ProjectSettings.GlobalizePath(path);
        var temporary = destination + ".writing-" + Guid.NewGuid().ToString("N");
        try
        {
            error = config.Save(temporary);
            if (error != Error.Ok) return error;
            if (recoverUnreadable)
            {
                var preserved = destination + ".backup-" + Guid.NewGuid().ToString("N");
                if (File.Exists(preserved)) return Error.AlreadyInUse;
                // Replace and backup are one filesystem operation: a failed save must not strand the original.
                File.Replace(temporary, destination, preserved);
                backup = preserved;
            }
            else File.Move(temporary, destination, overwrite: true);
            return Error.Ok;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException) { return Error.Failed; }
        finally
        {
            try { if (File.Exists(temporary)) File.Delete(temporary); }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException) { /* The original save error remains authoritative. */ }
        }
    }
}
