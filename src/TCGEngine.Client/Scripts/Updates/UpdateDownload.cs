// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Security.Cryptography;

namespace TCGEngine.Client.Updates;

/// <summary>Why an update did not come about. Each has its own words in the window.</summary>
public enum UpdateProblem { None, Offline, NotBelieved, Damaged, DiskFull, NotWritable, DoesNotStart, NotReplaced, NoInstaller }

public sealed class UpdateException(UpdateProblem problem, string detail, Exception? cause = null) : Exception(detail, cause)
{
    public UpdateProblem Problem { get; } = problem;
}

/// <summary>Asks for the newest version and fetches a package. Godot-free.</summary>
public sealed class UpdateDownload : IDisposable
{
    private const int MostOfAList = 256 * 1024;
    private readonly HttpClient _http;
    private readonly TimeSpan _patience;

    /// <param name="patience">How long a line may stay silent before it counts as gone.</param>
    public UpdateDownload(HttpMessageHandler? handler = null, TimeSpan? patience = null)
    {
        _patience = patience ?? TimeSpan.FromSeconds(30);
        // A redirect from TLS to an open line is refused by the handler itself.
        _http = new HttpClient(handler ?? new SocketsHttpHandler { UseCookies = false, ConnectTimeout = TimeSpan.FromSeconds(12) }, handler is null)
        { Timeout = Timeout.InfiniteTimeSpan };
        _http.DefaultRequestHeaders.UserAgent.Add(new ProductInfoHeaderValue("TCGE", null));
    }

    /// <summary>The newest version's list, or null when the release has none. One that no known key signed is a fault that is said: "you have the newest" would be a guess.</summary>
    public async Task<UpdateManifest?> LatestAsync(UpdateSource source, CancellationToken cancel = default)
    {
        var list = await SmallAsync(source.Latest, cancel).ConfigureAwait(false);
        if (list is null) return null;
        var signature = await SmallAsync(new Uri(source.Latest.AbsoluteUri + ".sig"), cancel).ConfigureAwait(false);
        return (signature is null ? null : UpdateManifest.Verified(list, signature, source.Keys)) ?? throw new UpdateException(UpdateProblem.NotBelieved, "no known signature");
    }

    private async Task<byte[]?> SmallAsync(Uri address, CancellationToken cancel)
    {
        using var limit = CancellationTokenSource.CreateLinkedTokenSource(cancel); limit.CancelAfter(_patience);
        try
        {
            using var answer = await _http.GetAsync(address, HttpCompletionOption.ResponseHeadersRead, limit.Token).ConfigureAwait(false);
            // A release made before there was such a list has none: that is no fault, only nothing to offer.
            if (answer.StatusCode == HttpStatusCode.NotFound) return null;
            answer.EnsureSuccessStatusCode();
            await using var body = await answer.Content.ReadAsStreamAsync(limit.Token).ConfigureAwait(false);
            var kept = new MemoryStream(); var buffer = new byte[8192]; int read;
            while ((read = await body.ReadAsync(buffer, limit.Token).ConfigureAwait(false)) > 0)
            {
                kept.Write(buffer, 0, read);
                if (kept.Length > MostOfAList) return null;
            }
            return kept.ToArray();
        }
        catch (Exception ex) when (Broken(ex, cancel)) { throw new UpdateException(UpdateProblem.Offline, "no answer", ex); }
    }

    /// <summary>
    /// Fetches a package into <paramref name="folder"/> and returns its path once it is exactly the signed one. A broken-off
    /// download goes on where it stopped.
    /// </summary>
    public async Task<string> FetchAsync(Uri address, UpdatePackage package, string folder, Action<long>? progress = null, CancellationToken cancel = default)
    {
        var target = Path.Combine(folder, package.Name); var part = target + ".part";
        try
        {
            Directory.CreateDirectory(folder);
            if (File.Exists(target) && new FileInfo(target).Length == package.Bytes && await HashAsync(target, cancel).ConfigureAwait(false) == package.Sha256) return target;
            var have = File.Exists(part) ? new FileInfo(part).Length : 0;
            if (have > package.Bytes) { File.Delete(part); have = 0; }
            Room(folder, package.Bytes - have);
            if (have < package.Bytes) await ReceiveAsync(address, package, part, have, progress, cancel).ConfigureAwait(false);
            if (new FileInfo(part).Length != package.Bytes) throw new UpdateException(UpdateProblem.Offline, "the line broke off");
            if (await HashAsync(part, cancel).ConfigureAwait(false) != package.Sha256)
            {
                File.Delete(part);
                throw new UpdateException(UpdateProblem.Damaged, "the file is not the signed one");
            }
            File.Move(part, target, overwrite: true);
            return target;
        }
        catch (Exception ex) when ((ex is IOException or UnauthorizedAccessException) && !cancel.IsCancellationRequested)
        {
            throw new UpdateException(IsFull(ex) ? UpdateProblem.DiskFull : ex.InnerException is System.Net.Sockets.SocketException ? UpdateProblem.Offline : UpdateProblem.NotWritable, ex.Message, ex);
        }
    }

    private async Task ReceiveAsync(Uri address, UpdatePackage package, string part, long have, Action<long>? progress, CancellationToken cancel)
    {
        using var silence = CancellationTokenSource.CreateLinkedTokenSource(cancel); silence.CancelAfter(_patience);
        using var request = new HttpRequestMessage(HttpMethod.Get, address);
        if (have > 0) request.Headers.Range = new RangeHeaderValue(have, null);
        HttpResponseMessage answer;
        try { answer = await _http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, silence.Token).ConfigureAwait(false); }
        catch (Exception ex) when (Broken(ex, cancel)) { throw new UpdateException(UpdateProblem.Offline, "no answer", ex); }
        using (answer)
        {
            if (!answer.IsSuccessStatusCode) throw new UpdateException(UpdateProblem.Offline, "answer " + (int)answer.StatusCode);
            // Only 206 continues the file; any other answer starts it anew.
            if (answer.StatusCode != HttpStatusCode.PartialContent || answer.Content.Headers.ContentRange?.From != have) have = 0;
            await using var file = new FileStream(part, have > 0 ? FileMode.Append : FileMode.Create, FileAccess.Write, FileShare.None, 1 << 16);
            var buffer = new byte[1 << 16];
            try
            {
                await using var body = await answer.Content.ReadAsStreamAsync(silence.Token).ConfigureAwait(false);
                while (true)
                {
                    silence.CancelAfter(_patience);
                    var read = await body.ReadAsync(buffer, silence.Token).ConfigureAwait(false);
                    if (read == 0) break;
                    if ((have += read) > package.Bytes) throw new UpdateException(UpdateProblem.Damaged, "the file is longer than the signed one");
                    await Store(file, buffer.AsMemory(0, read), cancel).ConfigureAwait(false);
                    progress?.Invoke(have);
                }
            }
            catch (Exception ex) when (Broken(ex, cancel)) { throw new UpdateException(UpdateProblem.Offline, "the line broke off", ex); }
        }
    }

    /// <summary>A disk that refuses is told apart from a line that breaks: both throw the same kind of exception.</summary>
    private static async Task Store(FileStream file, ReadOnlyMemory<byte> data, CancellationToken cancel)
    {
        try { await file.WriteAsync(data, cancel).ConfigureAwait(false); }
        catch (IOException ex) { throw new UpdateException(IsFull(ex) ? UpdateProblem.DiskFull : UpdateProblem.NotWritable, ex.Message, ex); }
    }

    private static bool Broken(Exception ex, CancellationToken cancel) =>
        !cancel.IsCancellationRequested && (ex is HttpRequestException or IOException or OperationCanceledException);

    private static bool IsFull(Exception ex) => (ex.HResult & 0xFFFF) is 28 or 39 or 112;

    /// <summary>Refuses before the work when the disk has no room for it.</summary>
    internal static void Room(string folder, long needed)
    {
        long free;
        try { free = new DriveInfo(Path.GetFullPath(folder)).AvailableFreeSpace; }
        catch (Exception ex) when (ex is IOException or ArgumentException or UnauthorizedAccessException) { return; } // not known: writing will tell
        if (free < needed + 64L * 1024 * 1024) throw new UpdateException(UpdateProblem.DiskFull, $"{needed} bytes needed, {free} free");
    }

    internal static async Task<string> HashAsync(string path, CancellationToken cancel)
    {
        await using var file = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read, 1 << 20, useAsync: true);
        return Convert.ToHexString(await SHA256.HashDataAsync(file, cancel).ConfigureAwait(false)).ToLowerInvariant();
    }

    public void Dispose() => _http.Dispose();
}
