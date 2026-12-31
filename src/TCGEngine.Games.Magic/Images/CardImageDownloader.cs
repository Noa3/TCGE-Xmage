// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using System.Collections.Concurrent;
using System.Net;
using System.Net.Http;

namespace TCGEngine.Games.Magic.Images;

/// <summary>Progress of a download run, as the window shows it.</summary>
public sealed record ImageDownloadProgress(
    int Total,
    int Completed,
    int Skipped,
    int Failed,
    string CurrentCard)
{
    public int Finished => Completed + Skipped + Failed;

    public double Fraction => Total == 0 ? 1.0 : (double)Finished / Total;

    public string Describe() =>
        $"{Finished}/{Total}  (new {Completed}, cached {Skipped}, failed {Failed})";
}

/// <summary>Why a single card could not be fetched. Reported, never thrown at the caller.</summary>
public sealed record ImageDownloadFailure(string CardId, string Reason);

/// <summary>Result of a completed download run.</summary>
public sealed record ImageDownloadResult(
    IReadOnlyList<ImageDownloadFailure> Failures,
    TimeSpan Duration,
    bool Cancelled)
{
    public int Requested { get; init; }

    public int Succeeded { get; init; }

    public string Describe() =>
        Cancelled
            ? $"cancelled after {Succeeded} of {Requested} images"
            : $"{Succeeded}/{Requested} images downloaded in {Duration.TotalSeconds:F1}s, {Failures.Count} unavailable";
}

/// <summary>
/// Downloads card images into a local cache, with progress, cancellation, and resume.
///
/// Design notes that matter for a real user:
/// - bounded parallelism, because hammering a provider gets the user rate-limited or blocked;
/// - an explicit, polite User-Agent, which Scryfall asks for and which many CDNs require;
/// - resume: cards already in the cache are skipped unless a refresh is asked for;
/// - progress is reported per card, so a window can update as it goes rather than at the end.
/// </summary>
public sealed class CardImageDownloader : IDisposable
{
    private readonly CardImageCache _cache;
    private readonly HttpClient _http;
    private readonly bool _ownsClient;

    public CardImageDownloader(CardImageCache cache, HttpClient? httpClient = null, int maxParallelism = 4)
    {
        _cache = cache ?? throw new ArgumentNullException(nameof(cache));
        MaxParallelism = Math.Max(1, maxParallelism);
        _ownsClient = httpClient is null;

        _http = httpClient ?? new HttpClient();
        _http.Timeout = TimeSpan.FromSeconds(30);

        if (_http.DefaultRequestHeaders.UserAgent.Count == 0)
        {
            // Scryfall's documentation asks every client to identify itself with contact details.
            // A generic user agent gets requests rejected or throttled.
            _http.DefaultRequestHeaders.UserAgent.ParseAdd("TCGEngine/1.0 (local single-player card image cache)");
        }
    }

    public int MaxParallelism { get; }

    /// <summary>
    /// Disposes the HttpClient only when this instance created it. A caller-supplied client is left
    /// alone, because the caller may still be using it elsewhere.
    /// </summary>
    public void Dispose()
    {
        if (_ownsClient)
            _http.Dispose();
    }

    /// <summary>
    /// Fetches every missing image. Returns the failures; a card without an image is a normal
    /// outcome, not an error, so it does not stop the run.
    /// </summary>
    public async Task<ImageDownloadResult> DownloadAsync(
        ICardImageProvider provider,
        IEnumerable<CardImageRequest> requests,
        IProgress<ImageDownloadProgress>? progress = null,
        bool refreshExisting = false,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(provider);
        ArgumentNullException.ThrowIfNull(requests);

        var started = DateTimeOffset.UtcNow;
        var all = requests.ToList();

        // Resume: anything already cached is skipped unless the user asked for a refresh.
        var todo = all
            .Where(r => refreshExisting || !_cache.Has(provider.Id, r.CardId))
            .ToList();

        var skipped = all.Count - todo.Count;
        var completed = 0;
        var failures = new ConcurrentBag<ImageDownloadFailure>();

        void Report(string current) => progress?.Report(
            new ImageDownloadProgress(all.Count, completed, skipped, failures.Count, current));

        Report(string.Empty);

        using var throttle = new SemaphoreSlim(MaxParallelism);
        var tasks = todo.Select(async request =>
        {
            await throttle.WaitAsync(cancellationToken).ConfigureAwait(false);
            try
            {
                var reason = await FetchOneAsync(provider, request, cancellationToken).ConfigureAwait(false);
                if (reason is not null)
                    failures.Add(new ImageDownloadFailure(request.CardId, reason));
                else
                    Interlocked.Increment(ref completed);
            }
            catch (OperationCanceledException)
            {
                throw;
            }
            catch (Exception ex) when (ex is HttpRequestException or IOException or UnauthorizedAccessException)
            {
                // A network hiccup on one card must not abandon the rest of the run.
                failures.Add(new ImageDownloadFailure(request.CardId, ex.Message));
            }
            finally
            {
                throttle.Release();
                Report(request.CardId);
            }
        });

        try
        {
            await Task.WhenAll(tasks).ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
            // Partial progress is kept: everything already downloaded stays in the cache, so
            // restarting the run continues instead of starting over.
            return new ImageDownloadResult(
                failures.OrderBy(f => f.CardId, StringComparer.Ordinal).ToList(),
                DateTimeOffset.UtcNow - started,
                Cancelled: true)
            {
                Requested = all.Count,
                Succeeded = completed,
            };
        }

        Report(string.Empty);

        return new ImageDownloadResult(
            failures.OrderBy(f => f.CardId, StringComparer.Ordinal).ToList(),
            DateTimeOffset.UtcNow - started,
            Cancelled: false)
        {
            Requested = all.Count,
            Succeeded = completed,
        };
    }

    /// <summary>
    /// Issues a GET and follows redirects by hand, up to a small limit.
    ///
    /// This exists because the image endpoints answer with a 302 to a federated CDN host, and a
    /// HttpClient configured with redirects disabled - or one that refuses to follow across hosts -
    /// would turn every successful lookup into a reported failure. Doing it here makes the result
    /// independent of how the client was built.
    /// </summary>
    private async Task<HttpResponseMessage> GetFollowRedirectsAsync(Uri url, CancellationToken cancellationToken)
    {
        const int maxRedirects = 5;

        var current = url;
        for (var hop = 0; hop <= maxRedirects; hop++)
        {
            var response = await _http
                .GetAsync(current, HttpCompletionOption.ResponseHeadersRead, cancellationToken)
                .ConfigureAwait(false);

            var isRedirect = response.StatusCode is HttpStatusCode.MovedPermanently
                or HttpStatusCode.Found
                or HttpStatusCode.SeeOther
                or HttpStatusCode.TemporaryRedirect
                or HttpStatusCode.PermanentRedirect;

            if (!isRedirect)
                return response;

            var location = response.Headers.Location;
            response.Dispose();

            if (location is null)
                throw new HttpRequestException($"{current} redirected without a target.");

            // A relative Location is legal and must be resolved against the current URL.
            current = location.IsAbsoluteUri ? location : new Uri(current, location);
        }

        throw new HttpRequestException($"More than {maxRedirects} redirects while fetching {url}.");
    }

    private async Task<string?> FetchOneAsync(
        ICardImageProvider provider,
        CardImageRequest request,
        CancellationToken cancellationToken)
    {
        var url = provider.ImageUrl(request.CardId, request.SetCode, request.CollectorNumber);
        if (url is null)
            return "the provider has no image for this card";

        if (url.IsFile)
        {
            // A local-folder provider hands back a file path, so copy instead of downloading.
            var destination = _cache.PathFor(provider.Id, request.CardId);
            Directory.CreateDirectory(Path.GetDirectoryName(destination)!);
            File.Copy(url.LocalPath, destination, overwrite: true);
            _cache.Remember(provider.Id, request.CardId, destination, 0, 0);
            return null;
        }

        using var response = await GetFollowRedirectsAsync(url, cancellationToken).ConfigureAwait(false);

        if (!response.IsSuccessStatusCode)
            return $"{(int)response.StatusCode} {response.ReasonPhrase} (from {response.RequestMessage?.RequestUri})";

        var bytes = await response.Content.ReadAsByteArrayAsync(cancellationToken).ConfigureAwait(false);
        if (bytes.Length == 0)
            return "the provider returned an empty file";

        var path = _cache.PathFor(provider.Id, request.CardId);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);

        // Write to a temporary file and move it into place, so an interrupted run never leaves a
        // half-written image that would then be served as if it were complete.
        var temporary = path + ".partial";
        await File.WriteAllBytesAsync(temporary, bytes, cancellationToken).ConfigureAwait(false);
        File.Move(temporary, path, overwrite: true);

        _cache.Remember(provider.Id, request.CardId, path, 0, 0);
        return null;
    }
}

/// <summary>One card to fetch, with whatever identifying information the provider needs.</summary>
public sealed record CardImageRequest(
    string CardId,
    string? SetCode = null,
    string? CollectorNumber = null)
{
    /// <summary>Builds requests for every card in a pool.</summary>
    public static IReadOnlyList<CardImageRequest> ForAll(MagicCardPool pool) =>
        pool.GetAllDefinitions()
            .Select(d => new CardImageRequest(d.Id, NullIfEmpty(d.SetCode), NullIfEmpty(d.CollectorNumber)))
            .ToList();

    private static string? NullIfEmpty(string value) => string.IsNullOrWhiteSpace(value) ? null : value;
}
