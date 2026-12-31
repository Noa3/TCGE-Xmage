// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using System.Runtime.InteropServices;
using System.Text.RegularExpressions;
using Godot;

namespace TCGEngine.Client.Updates;

/// <summary>The one <see cref="UpdateService"/> of the running game: what this device is and which way an update takes on it.</summary>
public static partial class AppUpdates
{
    private const string Finish = "--finish-update", OldProcess = "--old-process=";
    private static string Downloads => ProjectSettings.GlobalizePath("user://updates");
    private static string ResultPath => ProjectSettings.GlobalizePath("user://updates/result.txt");

    /// <summary>Null in a build that names no place to look (<see cref="UpdateSource"/>).</summary>
    public static UpdateService? Service { get; internal set; } = Create();

    /// <summary>What became of an update that ended with this start: true it worked, false it did not, null there was none.</summary>
    public static bool? LastResult { get; private set; }

    private static UpdateService? Create()
    {
        // The project setting is the release this package was built as; a build from the editor names none.
        if (UpdateSource.Current is not { } source || !OS.HasFeature("template")
            || UpdateManifest.ReadVersion(ProjectSettings.GetSetting("application/config/version", "").AsString()) is not { } own) return null;
        var folder = OS.GetName() is "Windows" or "Linux" && OS.GetExecutablePath() is { Length: > 0 } program
            ? new UpdateFolder(Path.GetDirectoryName(program)!, Path.GetFileName(program)) : null;
        // A folder the game may not write (a system folder) and a Mac, where the app's seal would break, go over the page.
        var way = OS.GetName() == "Android" ? UpdateWay.Installer : folder?.CanReplace() == true ? UpdateWay.Replace : UpdateWay.Page;
        return new UpdateService(source, own, Platform, way, Downloads, folder);
    }

    /// <summary>The package this device takes, as package.py names them.</summary>
    private static string Platform
    {
        get
        {
            var processor = RuntimeInformation.ProcessArchitecture == Architecture.Arm64 ? "arm64" : "x64";
            return OS.GetName() switch { "Windows" => "win-" + processor, "macOS" => "osx", "Android" => "android-" + processor, _ => "linux-" + processor };
        }
    }

    /// <summary>
    /// The start in which the new version only takes the old one's place (<see cref="UpdateFolder"/>). True when this is that start;
    /// the caller then builds nothing and ends the program.
    /// </summary>
    public static bool FinishedHere()
    {
        var arguments = OS.GetCmdlineUserArgs();
        if (!arguments.Contains(Finish)) return false;
        if (UpdateFolder.OfRunningCopy(OS.GetExecutablePath()) is not { } folder
            || !int.TryParse(arguments.FirstOrDefault(argument => argument.StartsWith(OldProcess, StringComparison.Ordinal))?[OldProcess.Length..], out var old))
        { GD.PushError("[Updates] This start has no old version to replace."); return true; }
        var problem = folder.TakeOver(old, TimeSpan.FromSeconds(60), TimeSpan.FromSeconds(20));
        GD.Print("[Updates] " + (problem is null ? "the new version is in place" : "the old version stays: " + problem));
        try
        {
            Directory.CreateDirectory(Downloads); File.WriteAllText(ResultPath, problem is null ? "ok" : "failed: " + problem);
            folder.StartGame();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or System.ComponentModel.Win32Exception) { GD.PushError("[Updates] The game did not start again: " + ex.Message); }
        return true;
    }

    /// <summary>Starts the prepared version, which waits for this game's end. False: it does not run here, nothing was changed.</summary>
    public static async Task<bool> StartSuccessorAsync()
    {
        if (Service is not { Way: UpdateWay.Replace, Folder: { } folder, Status.Phase: UpdatePhase.Ready }) return false;
        try { return await folder.StartSuccessorAsync(["--headless", "--", Finish, OldProcess + System.Environment.ProcessId], UpdateFolder.StartedWith(), TimeSpan.FromSeconds(60)); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { GD.PushWarning("[Updates] " + ex.Message); return false; }
    }

    /// <summary>Reads what the last update left behind and clears it away in the background.</summary>
    public static void TidyUp()
    {
        if (Service is not { } service) return;
        try
        {
            if (File.Exists(ResultPath)) { LastResult = File.ReadAllText(ResultPath) == "ok"; File.Delete(ResultPath); }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { GD.PushWarning("[Updates] " + ex.Message); }
        var downloads = Downloads; var own = service.Own; var folder = service.Way == UpdateWay.Replace ? service.Folder : null;
        _ = Task.Run(() =>
        {
            folder?.TryClean(20);
            if (!Directory.Exists(downloads)) return;
            // A package that is not newer than this game is of no use any more.
            foreach (var file in Directory.EnumerateFiles(downloads))
                if (VersionInName().Match(Path.GetFileName(file)) is { Success: true } name && UpdateManifest.ReadVersion(name.Groups[1].Value) is { } version && version <= own)
                    try { File.Delete(file); } catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
        });
    }

    [GeneratedRegex(@"-(\d+\.\d+\.\d+)-")]
    private static partial Regex VersionInName();
}
