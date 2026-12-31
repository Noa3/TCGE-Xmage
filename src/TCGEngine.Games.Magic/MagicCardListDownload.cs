// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using System.Net;
using System.Net.Sockets;
using System.Security.Cryptography;

namespace TCGEngine.Games.Magic;

/// <summary>
/// Where the Magic card list comes from when it is not embedded: one pinned address, the file's SHA-256 and its size. The
/// only place these are written; the client's question names the project and the size from here.
/// </summary>
public static class MagicCardListSource
{
    /// <summary>The project the list belongs to (MIT-licensed code; the card texts are the publisher's).</summary>
    public const string Project = "XMage (github.com/magefree/mage)";

    /// <summary>
    /// The pinned address of the file, at the commit the ported rules code names (docs/XMAGE_PORT.md). Checked on
    /// 24 December 2026: the file there has <see cref="Sha256"/> and <see cref="Size"/>.
    /// </summary>
    public const string Address = "https://raw.githubusercontent.com/magefree/mage/4ba05286cecc7c3a2bfc7c977f5c07854e172be5/Utils/mtg-cards-data.txt";

    /// <summary>SHA-256 of the list the engine was measured with (Utils/mtg-cards-data.txt of the private repository).</summary>
    public const string Sha256 = "22a02071a1f2f5806cdc6bf38c998a212f0997817cf47558eb5fa00c46128c9e";

    /// <summary>Size of that file in bytes.</summary>
    public const long Size = 13_403_068;

    /// <summary>The file name the list is stored under in the player's data folder.</summary>
    public const string FileName = "mtg-cards-data.txt";

    /// <summary>
    /// The address to fetch from: <see cref="Address"/>, or for tests the one in TCGE_MAGIC_CARD_LIST_URL (a local server
    /// that serves the same file; the SHA-256 is checked all the same).
    /// </summary>
    public static string EffectiveAddress =>
        Environment.GetEnvironmentVariable("TCGE_MAGIC_CARD_LIST_URL") is { Length: > 0 } test ? test : Address;
}

/// <summary>How a download of the card list ended.</summary>
public enum MagicCardListResult { Installed, Cancelled, NoNetwork, Interrupted, Broken, DiskFull, Failed }

/// <summary>
/// Fetches the card list into a folder: into a temporary file next to the target, checked against size and SHA-256, and
/// only then renamed over the target. Whatever goes wrong, the file that was there before stays as it was.
/// </summary>
public static class MagicCardListDownload
{
    /// <summary>Downloads the list into <paramref name="folder"/>. <paramref name="progress"/> gets the bytes so far.</summary>
    public static async Task<MagicCardListResult> RunAsync(string folder, IProgress<long>? progress, CancellationToken cancel,
        HttpClient? client = null, string? address = null)
    {
        Directory.CreateDirectory(folder);
        var target = Path.Combine(folder, MagicCardListSource.FileName);
        var temporary = target + ".download";
        var own = client is null;
        client ??= new HttpClient { Timeout = TimeSpan.FromMinutes(10) };
        try
        {
            using var response = await client.GetAsync(address ?? MagicCardListSource.EffectiveAddress, HttpCompletionOption.ResponseHeadersRead, cancel)
                .ConfigureAwait(false);
            if (!response.IsSuccessStatusCode) return MagicCardListResult.Failed;
            await using (var body = await response.Content.ReadAsStreamAsync(cancel).ConfigureAwait(false))
            await using (var file = new FileStream(temporary, FileMode.Create, FileAccess.Write, FileShare.None, 1 << 16, useAsync: true))
            {
                var buffer = new byte[1 << 16];
                long total = 0;
                int read;
                while ((read = await body.ReadAsync(buffer, cancel).ConfigureAwait(false)) > 0)
                {
                    await file.WriteAsync(buffer.AsMemory(0, read), cancel).ConfigureAwait(false);
                    total += read;
                    progress?.Report(total);
                    if (total > MagicCardListSource.Size) return Discard(temporary, MagicCardListResult.Broken);
                }
                if (total < MagicCardListSource.Size) return Discard(temporary, MagicCardListResult.Interrupted);
            }
            if (!Matches(temporary)) return Discard(temporary, MagicCardListResult.Broken);
            File.Move(temporary, target, overwrite: true);
            return MagicCardListResult.Installed;
        }
        catch (OperationCanceledException) when (cancel.IsCancellationRequested) { return Discard(temporary, MagicCardListResult.Cancelled); }
        catch (HttpRequestException ex) when (ex.InnerException is SocketException || ex.HttpRequestError is HttpRequestError.ConnectionError
                                                  or HttpRequestError.NameResolutionError)
        { return Discard(temporary, MagicCardListResult.NoNetwork); }
        catch (IOException ex) when (IsDiskFull(ex)) { return Discard(temporary, MagicCardListResult.DiskFull); }
        // The connection ended before the body did (the response ended prematurely, a reset socket).
        catch (Exception ex) when (ex is HttpIOException or HttpRequestException || ex is IOException { InnerException: SocketException or HttpIOException })
        { return Discard(temporary, MagicCardListResult.Interrupted); }
        catch (OperationCanceledException) { return Discard(temporary, MagicCardListResult.Interrupted); } // the client's timeout
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { return Discard(temporary, MagicCardListResult.Failed); }
        finally { if (own) client.Dispose(); }
    }

    /// <summary>
    /// Copies a list the player chose into <paramref name="folder"/>, through a temporary file. A file that is not a card
    /// list (no line with the list's columns) is refused; a list of another version is taken, the player chose it.
    /// </summary>
    public static MagicCardListResult Copy(string chosen, string folder)
    {
        var target = Path.Combine(folder, MagicCardListSource.FileName);
        var temporary = target + ".copy";
        try
        {
            Directory.CreateDirectory(folder);
            using (var reader = new StreamReader(chosen))
            {
                var rows = 0;
                for (var i = 0; i < 200 && reader.ReadLine() is { } line; i++)
                    if (line.Split('|').Length >= 9) rows++;
                if (rows < 100) return MagicCardListResult.Broken;
            }
            File.Copy(chosen, temporary, overwrite: true);
            File.Move(temporary, target, overwrite: true);
            return MagicCardListResult.Installed;
        }
        catch (IOException ex) when (IsDiskFull(ex)) { return Discard(temporary, MagicCardListResult.DiskFull); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
        { return Discard(temporary, MagicCardListResult.Failed); }
    }

    /// <summary>Whether the file has the pinned size and SHA-256.</summary>
    public static bool Matches(string file)
    {
        if (new FileInfo(file).Length != MagicCardListSource.Size) return false;
        using var stream = File.OpenRead(file);
        return Convert.ToHexString(SHA256.HashData(stream)).Equals(MagicCardListSource.Sha256, StringComparison.OrdinalIgnoreCase);
    }

    // ENOSPC on Linux and macOS (28), ERROR_DISK_FULL / ERROR_HANDLE_DISK_FULL on Windows.
    private static bool IsDiskFull(IOException ex) => (ex.HResult & 0xFFFF) is 28 or 0x70 or 0x27;

    private static MagicCardListResult Discard(string temporary, MagicCardListResult result)
    {
        try { if (File.Exists(temporary)) File.Delete(temporary); } catch (IOException) { } catch (UnauthorizedAccessException) { }
        return result;
    }
}
