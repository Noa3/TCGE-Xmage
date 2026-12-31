// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using System.Diagnostics;
using System.Formats.Tar;
using System.IO.Compression;

namespace TCGEngine.Client.Updates;

/// <summary>
/// Replaces an unpacked copy of the game by a newer one. The new version stands complete beside the old one before anything is
/// touched; then whole entries change places by renaming, and whatever goes wrong on the way puts the old ones back.
/// </summary>
/// <remarks>
/// A running program cannot be replaced on Windows, so the last step is done by the new version itself: it is started once from
/// its own copy (<see cref="Run"/>), says that it runs, waits until the old one has ended, changes the places and starts the game.
/// Only the entries a package brings are touched; what else lies in the folder is the player's. Godot-free.
/// </remarks>
public sealed class UpdateFolder(string install, string program)
{
    public const string WorkName = ".tcge-update";

    public string Install { get; } = Path.GetFullPath(install);
    /// <summary>The file name of the game, the same in both versions.</summary>
    public string Program { get; } = program;
    public string Work => Path.Combine(Install, WorkName);
    private string Run => Path.Combine(Work, "run");
    private string New => Path.Combine(Work, "new");
    private string Old => Path.Combine(Work, "old");
    /// <summary>Written by the new version when it stands ready to take over.</summary>
    public string ReadySign => Path.Combine(Work, "ready");
    public string RunningCopy => Path.Combine(Run, Program);
    /// <summary>How the player had started the game, one argument a line: the new version is started the same way.</summary>
    private string Arguments => Path.Combine(Work, "arguments");

    /// <summary>The folder that the program at <paramref name="executable"/> is to update, when it runs from such a copy.</summary>
    public static UpdateFolder? OfRunningCopy(string executable)
    {
        var run = Path.GetDirectoryName(Path.GetFullPath(executable)); var work = Path.GetDirectoryName(run);
        return Path.GetFileName(run) == "run" && Path.GetFileName(work) == WorkName && Path.GetDirectoryName(work) is { } install
            ? new UpdateFolder(install, Path.GetFileName(executable)) : null;
    }

    /// <summary>Starts the game at its place, as the player had started it.</summary>
    public void StartGame()
    {
        var start = new ProcessStartInfo(Path.Combine(Install, Program)) { UseShellExecute = false, WorkingDirectory = Install };
        if (File.Exists(Arguments)) foreach (var argument in File.ReadAllText(Arguments).Split('\0', StringSplitOptions.RemoveEmptyEntries)) start.ArgumentList.Add(argument);
        Process.Start(start)?.Dispose();
    }

    /// <summary>What this program was started with, without its own name.</summary>
    /// <remarks>On Linux .NET gives a program that hosts it an empty list, so the system is asked there.</remarks>
    public static string[] StartedWith() => OperatingSystem.IsLinux()
        ? [.. File.ReadAllText("/proc/self/cmdline").Split('\0', StringSplitOptions.RemoveEmptyEntries).Skip(1)]
        : [.. Environment.GetCommandLineArgs().Skip(1)];

    /// <summary>Whether this folder looks like an unpacked package that may be written: a developer's build or a system folder is left alone.</summary>
    public bool CanReplace()
    {
        try
        {
            if (!File.Exists(Path.Combine(Install, Program)) || !Directory.EnumerateDirectories(Install, "data_*").Any()) return false;
            var probe = Path.Combine(Install, ".tcge-probe-" + Guid.NewGuid().ToString("N"));
            using (new FileStream(probe, FileMode.CreateNew, FileAccess.Write, FileShare.None, 1, FileOptions.DeleteOnClose)) { }
            return true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { return false; }
    }

    /// <summary>Unpacks the package twice: one copy runs the exchange, the other takes the old version's place.</summary>
    public void Prepare(string archive, long unpacked, Action<long>? progress = null, CancellationToken cancel = default)
    {
        try
        {
            Clean();
            UpdateDownload.Room(Install, unpacked * 2);
            var folder = Directory.CreateDirectory(Work);
            if (OperatingSystem.IsWindows()) folder.Attributes |= FileAttributes.Hidden;
            long done = 0;
            void Count(long bytes) { cancel.ThrowIfCancellationRequested(); progress?.Invoke(done += bytes); }
            Unpack(archive, Run, unpacked, Count);
            if (!File.Exists(RunningCopy)) throw new UpdateException(UpdateProblem.Damaged, "the package does not hold " + Program);
            Copy(Run, New, Count);
        }
        catch (OperationCanceledException) { TryClean(); throw; }
        catch (UpdateException) { TryClean(); throw; }
        catch (InvalidDataException ex) { TryClean(); throw new UpdateException(UpdateProblem.Damaged, ex.Message, ex); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            TryClean(); throw new UpdateException((ex.HResult & 0xFFFF) is 28 or 39 or 112 ? UpdateProblem.DiskFull : UpdateProblem.NotWritable, ex.Message, ex);
        }
    }

    /// <summary>The archive's one top folder becomes <paramref name="target"/>. Nothing in it may point out of that folder.</summary>
    internal static void Unpack(string archive, string target, long most, Action<long> count)
    {
        var root = Path.GetFullPath(target) + Path.DirectorySeparatorChar; string? top = null; long total = 0;
        string? Place(string name)
        {
            var parts = name.Replace('\\', '/').Split('/', StringSplitOptions.RemoveEmptyEntries).Where(part => part != ".").ToArray();
            if (parts.Length == 0) return null;
            top ??= parts[0];
            if (parts[0] != top || parts.Any(part => part == ".." || part.Contains(':'))) throw new InvalidDataException("unexpected path in the package: " + name);
            if (parts.Length == 1) return null;
            var path = Path.GetFullPath(Path.Combine([target, .. parts[1..]]));
            return path.StartsWith(root, StringComparison.Ordinal) ? path : throw new InvalidDataException("unexpected path in the package: " + name);
        }
        void Counted(long bytes) { if ((total += bytes) > most) throw new InvalidDataException("the package is larger than it says"); count(bytes); }
        Directory.CreateDirectory(target);
        if (archive.EndsWith(".zip", StringComparison.OrdinalIgnoreCase))
        {
            using var zip = ZipFile.OpenRead(archive);
            foreach (var entry in zip.Entries)
            {
                if (Place(entry.FullName) is not { } path) continue;
                if (entry.FullName.EndsWith('/')) { Directory.CreateDirectory(path); continue; }
                Directory.CreateDirectory(Path.GetDirectoryName(path)!);
                using var from = entry.Open(); Write(from, path, Counted);
            }
            return;
        }
        using var file = File.OpenRead(archive); using var plain = new GZipStream(file, CompressionMode.Decompress); using var tar = new TarReader(plain);
        while (tar.GetNextEntry() is { } entry)
        {
            if (entry.EntryType is TarEntryType.ExtendedAttributes or TarEntryType.GlobalExtendedAttributes) continue;
            var path = Place(entry.Name);
            if (entry.EntryType == TarEntryType.Directory) { if (path is not null) Directory.CreateDirectory(path); continue; }
            if (path is null || entry.EntryType is not (TarEntryType.RegularFile or TarEntryType.V7RegularFile)) throw new InvalidDataException("unexpected entry in the package: " + entry.Name);
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            Write(entry.DataStream ?? Stream.Null, path, Counted);
            if (!OperatingSystem.IsWindows()) File.SetUnixFileMode(path, entry.Mode | UnixFileMode.UserRead | UnixFileMode.UserWrite);
        }
    }

    private static void Write(Stream from, string path, Action<long> count)
    {
        using var to = new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.None);
        var buffer = new byte[1 << 17]; int read;
        while ((read = from.Read(buffer)) > 0) { to.Write(buffer, 0, read); count(read); }
    }

    private static void Copy(string from, string to, Action<long> count)
    {
        Directory.CreateDirectory(to);
        foreach (var folder in Directory.EnumerateDirectories(from, "*", SearchOption.AllDirectories)) Directory.CreateDirectory(Path.Combine(to, Path.GetRelativePath(from, folder)));
        foreach (var file in Directory.EnumerateFiles(from, "*", SearchOption.AllDirectories))
        {
            File.Copy(file, Path.Combine(to, Path.GetRelativePath(from, file))); count(new FileInfo(file).Length);
        }
    }

    /// <summary>
    /// Starts the new version from its own copy and waits for its sign. False when it ended or stayed silent: then it does not run
    /// on this computer, and the game that asked simply goes on.
    /// </summary>
    public async Task<bool> StartSuccessorAsync(IEnumerable<string> arguments, IEnumerable<string> asStarted, TimeSpan patience, CancellationToken cancel = default)
    {
        File.Delete(ReadySign); File.WriteAllText(Arguments, string.Join('\0', asStarted));
        var start = new ProcessStartInfo(RunningCopy) { UseShellExecute = false, WorkingDirectory = Run };
        foreach (var argument in arguments) start.ArgumentList.Add(argument);
        Process? process = null;
        try
        {
            process = Process.Start(start);
            var clock = Stopwatch.StartNew();
            while (process is { HasExited: false } && clock.Elapsed < patience)
            {
                if (File.Exists(ReadySign)) return true;
                await Task.Delay(100, cancel).ConfigureAwait(false);
            }
        }
        catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or IOException or UnauthorizedAccessException or InvalidOperationException) { }
        try { process?.Kill(entireProcessTree: true); } catch (Exception ex) when (ex is InvalidOperationException or System.ComponentModel.Win32Exception or NotSupportedException) { }
        return false;
    }

    /// <summary>The successor's part: says that it runs, waits for the end of the old one and changes the places. Null when it worked.</summary>
    public string? TakeOver(int oldProcess, TimeSpan patience, TimeSpan retry)
    {
        File.WriteAllText(ReadySign, "ready");
        try
        {
            using var old = Process.GetProcessById(oldProcess);
            if (!old.WaitForExit(patience)) return "the old version did not end";
        }
        catch (Exception ex) when (ex is ArgumentException or InvalidOperationException) { } // it has already ended
        return Exchange(retry);
    }

    /// <summary>Changes the places; null when it worked, or what stopped it, and then everything is where it was.</summary>
    internal string? Exchange(TimeSpan retry)
    {
        var undo = new Stack<(string From, string To)>();
        try
        {
            Directory.CreateDirectory(Old);
            // The program itself comes last, so that a half exchanged folder is as unlikely as it can be.
            var names = Directory.EnumerateFileSystemEntries(New).Select(path => Path.GetFileName(path)!).OrderBy(name => name == Program).ToArray();
            if (!names.Contains(Program)) return "the new version is not complete";
            foreach (var name in names)
            {
                var place = Path.Combine(Install, name);
                if (File.Exists(place) || Directory.Exists(place)) { var kept = Path.Combine(Old, name); Move(place, kept, retry); undo.Push((kept, place)); }
                var next = Path.Combine(New, name); Move(next, place, retry); undo.Push((place, next));
            }
            return null;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            foreach (var (from, to) in undo)
                try { Move(from, to, retry); } catch (Exception again) when (again is IOException or UnauthorizedAccessException) { return ex.Message + "; not put back: " + again.Message; }
            return ex.Message;
        }
    }

    /// <summary>A virus scanner holds new files for a moment on Windows: it is tried again for a while.</summary>
    private static void Move(string from, string to, TimeSpan retry)
    {
        var clock = Stopwatch.StartNew();
        while (true)
        {
            try { if (Directory.Exists(from)) Directory.Move(from, to); else File.Move(from, to); return; }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException && clock.Elapsed < retry) { Thread.Sleep(250); }
        }
    }

    public void Clean() { if (Directory.Exists(Work)) Directory.Delete(Work, recursive: true); }

    /// <summary>Removes what an exchange left behind; the program that made it may take a moment to end.</summary>
    public bool TryClean(int attempts = 1)
    {
        for (var attempt = 1; ; attempt++)
        {
            try { Clean(); return true; }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { if (attempt >= attempts) return false; Thread.Sleep(1000); }
        }
    }
}
