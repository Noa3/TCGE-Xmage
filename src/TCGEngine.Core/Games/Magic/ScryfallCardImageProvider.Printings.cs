// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using System.Diagnostics;
using System.Net;
using System.Text.Json;

namespace TCGEngine.Core;

public sealed partial class ScryfallCardImageProvider
{
    private const int MaximumMetadataBytes = 4 * 1024 * 1024;
    private sealed class RequestPacing
    {
        internal readonly SemaphoreSlim Gate = new(1, 1);
        internal long LastRequest;
        internal TimeSpan RetryDelay;
    }
    private static readonly RequestPacing SharedApiPacing = new();
    private readonly RequestPacing _pacing;
    private readonly SemaphoreSlim _printingGate;
    private Dictionary<string, string?>? _setCodes;
    private long _lastPrintingRequest { get => _pacing.LastRequest; set => _pacing.LastRequest = value; }
    private TimeSpan _retryDelay { get => _pacing.RetryDelay; set => _pacing.RetryDelay = value; }
    private static bool HasPrinting(CardImageKey key) =>
        !string.IsNullOrWhiteSpace(key.SetCode) && !string.IsNullOrWhiteSpace(key.CollectorNumber);

    private async Task<CardImageFetch?> FetchPrintingAsync(CardImageKey key, CancellationToken cancellation)
    {
        // Do not normalize numeric identifiers: 001, 1 and 1a may designate different printings.
        if (key.CollectorNumber is "." or ".." || key.CollectorNumber.Any(c => c is '/' or '\\' || char.IsControl(c)))
            throw new InvalidDataException("The collector number is not a safe path segment.");
        await _printingGate.WaitAsync(cancellation).ConfigureAwait(false);
        try
        {
            var set = await ResolveSetCodeAsync(key.SetCode, cancellation).ConfigureAwait(false);
            if (set is null) return null;
            var path = $"{_baseUrl[..^"/cards/named".Length]}/cards/{Uri.EscapeDataString(set)}/{Uri.EscapeDataString(key.CollectorNumber)}";
            var finish = CardFinish.None;
            var foilTreatment = CardFoilTreatment.None;
            var artLayout = CardArtLayout.None;
            var textless = false;
            var artist = "";
            string? direct = null;
            for (var attempt = 0; attempt < 2; attempt++)
            {
                using var metadata = await GetPrintingResponseAsync(path + "?format=json", true, cancellation).ConfigureAwait(false);
                if (metadata.StatusCode == HttpStatusCode.NotFound)
                {
                    // Short full names such as Portal also look like codes. Resolve only an exact
                    // official set name; never discard the number or substitute another printing.
                    if (attempt != 0 || !string.Equals(set, key.SetCode, StringComparison.OrdinalIgnoreCase)) return null;
                    var named = await ResolveSetCodeAsync(key.SetCode, cancellation, namesOnly: true).ConfigureAwait(false);
                    if (named is null || string.Equals(named, set, StringComparison.OrdinalIgnoreCase)) return null;
                    set = named;
                    path = $"{_baseUrl[..^"/cards/named".Length]}/cards/{Uri.EscapeDataString(set)}/{Uri.EscapeDataString(key.CollectorNumber)}";
                    continue;
                }
                metadata.EnsureSuccessStatusCode();
                var document = await ReadMetadataAsync(metadata, cancellation).ConfigureAwait(false);
                using (document)
                {
                    ValidatePrinting(document.RootElement, key, set);
                    // Read the presentation only after the identity is confirmed, so a finish, a
                    // treatment or a layout can never be reported for a card that is not the one
                    // that was asked for. All of this comes from the metadata already fetched for
                    // the identity check, so it costs no extra request.
                    finish = ReadFinish(document.RootElement);
                    foilTreatment = CardFoilTreatment.FromMetadata(document.RootElement, finish);
                    artLayout = CardArtLayout.FromMetadata(document.RootElement);
                    textless = ReadTextless(document.RootElement);
                    artist = CardImageStore.SanitizeArtist(Text(document.RootElement, "artist"));
                    direct = PictureAddress(document.RootElement);
                }
                break;
            }
            cancellation.ThrowIfCancellationRequested();
            var url = direct ?? path + "?format=image&version=" + Uri.EscapeDataString(_version);
            using var response = direct is null ? await GetPrintingResponseAsync(url, false, cancellation).ConfigureAwait(false)
                : await _http.GetAsync(direct, HttpCompletionOption.ResponseHeadersRead, cancellation).ConfigureAwait(false);
            if (response.StatusCode == HttpStatusCode.NotFound) return null;
            response.EnsureSuccessStatusCode();
            var bytes = await response.Content.ReadAsByteArrayAsync(cancellation).ConfigureAwait(false);
            return new CardImageFetch(bytes, url, CardImage.Compute(bytes))
            {
                Finish = finish,
                FoilTreatment = foilTreatment,
                ArtLayout = artLayout,
                Textless = textless,
                Artist = artist,
            };
        }
        finally { _printingGate.Release(); }
    }

    private async Task<HttpResponseMessage> GetPrintingResponseAsync(string url, bool json, CancellationToken cancellation, int minimumIntervalMilliseconds = 100)
    {
        // Include named/fallback, metadata and set-list requests in the same per-provider clock.
        var interval = TimeSpan.FromMilliseconds(minimumIntervalMilliseconds);
        if (_retryDelay > interval) interval = _retryDelay;
        while (_lastPrintingRequest != 0)
        {
            var wait = interval - Stopwatch.GetElapsedTime(_lastPrintingRequest);
            if (wait <= TimeSpan.Zero) break;
            // Timer rounding may wake early; recheck the monotonic floor without busy spinning.
            await Task.Delay(TimeSpan.FromMilliseconds(Math.Clamp(wait.TotalMilliseconds, 1, 60_000)), cancellation).ConfigureAwait(false);
        }
        cancellation.ThrowIfCancellationRequested();
        using var request = new HttpRequestMessage(HttpMethod.Get, url);
        if (json) request.Headers.Accept.ParseAdd("application/json");
        try
        {
            _retryDelay = TimeSpan.Zero;
            var response = await _http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, cancellation).ConfigureAwait(false);
            if (response.StatusCode == HttpStatusCode.TooManyRequests)
            {
                // Scryfall blocks clients for 30 seconds after 429. Honor a longer Retry-After too.
                var retry = response.Headers.RetryAfter;
                var advertised = retry?.Delta ?? (retry?.Date is { } date ? date - DateTimeOffset.UtcNow : TimeSpan.Zero);
                _retryDelay = advertised > TimeSpan.FromSeconds(30) ? advertised : TimeSpan.FromSeconds(30);
            }
            return response;
        }
        finally { _lastPrintingRequest = Stopwatch.GetTimestamp(); }
    }

    private async Task<string?> ResolveSetCodeAsync(string supplied, CancellationToken cancellation, bool namesOnly = false)
    {
        if (!namesOnly && IsSetCode(supplied)) return supplied;
        if (_setCodes is null)
        {
            using var response = await GetPrintingResponseAsync(_baseUrl[..^"/cards/named".Length] + "/sets", true, cancellation).ConfigureAwait(false);
            response.EnsureSuccessStatusCode();
            using var document = await ReadMetadataAsync(response, cancellation).ConfigureAwait(false);
            if (document.RootElement.ValueKind != JsonValueKind.Object ||
                !document.RootElement.TryGetProperty("data", out var data) || data.ValueKind != JsonValueKind.Array)
                throw new InvalidDataException("Scryfall returned an invalid set list.");
            var codes = new Dictionary<string, string?>(StringComparer.OrdinalIgnoreCase);
            foreach (var entry in data.EnumerateArray())
            {
                var name = Text(entry, "name"); var code = Text(entry, "code");
                if (name is null || code is null || !IsSetCode(code))
                    throw new InvalidDataException("Scryfall returned an invalid set identity.");
                if (!codes.TryAdd(name, code) && codes[name] != code)
                    codes[name] = null; // Reject ambiguity only for this name, not unrelated sets.
            }
            _setCodes = codes;
        }
        return _setCodes.GetValueOrDefault(supplied);
    }

    /// <summary>
    /// Where the printing's picture lies on Scryfall's picture host, from the metadata already fetched. The API's own image address only
    /// redirects there, costs a second paced request and about a second; the picture host has no request limit.
    /// </summary>
    /// <returns>Null when the metadata names no such address on that host; the API's image address answers then.</returns>
    private string? PictureAddress(JsonElement metadata)
    {
        var holder = metadata.TryGetProperty("image_uris", out var own) ? own
            : metadata.TryGetProperty("card_faces", out var faces) && faces.ValueKind == JsonValueKind.Array && faces.GetArrayLength() > 0
                && faces[0].ValueKind == JsonValueKind.Object && faces[0].TryGetProperty("image_uris", out var front) ? front : default;
        return Text(holder, _version) is { } address && Uri.TryCreate(address, UriKind.Absolute, out var uri)
            && uri.Scheme == Uri.UriSchemeHttps && uri.Host == "cards.scryfall.io" ? uri.AbsoluteUri : null;
    }

    private static bool IsSetCode(string text) => text.Length is >= 3 and <= 6 &&
        text.All(c => c is >= 'a' and <= 'z' or >= 'A' and <= 'Z' or >= '0' and <= '9');
    private static string? Text(JsonElement element, string name) =>
        element.ValueKind == JsonValueKind.Object && element.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String
            ? value.GetString() : null;

    private static void ValidatePrinting(JsonElement metadata, CardImageKey key, string set)
    {
        var nameMatches = string.Equals(Text(metadata, "name"), key.CardName, StringComparison.OrdinalIgnoreCase);
        if (!nameMatches && metadata.ValueKind == JsonValueKind.Object &&
            metadata.TryGetProperty("card_faces", out var faces) && faces.ValueKind == JsonValueKind.Array && faces.GetArrayLength() > 0)
            nameMatches = string.Equals(Text(faces[0], "name"), key.CardName, StringComparison.OrdinalIgnoreCase);
        if (Text(metadata, "object") != "card" || !nameMatches ||
            !string.Equals(Text(metadata, "set"), set, StringComparison.OrdinalIgnoreCase) ||
            !string.Equals(Text(metadata, "collector_number"), key.CollectorNumber, StringComparison.Ordinal))
            throw new InvalidDataException("Scryfall printing identity does not match the requested card, set and collector number.");
    }

    /// <summary>
    /// The printing's presentation treatment from Scryfall's <c>finishes</c> array, or none.
    /// </summary>
    /// <remarks>
    /// Fail-closed: a missing array, a non-array, a non-string entry or an unrecognized value yields
    /// no finish rather than a guess. The legacy <c>foil</c>/<c>nonfoil</c> booleans and the rarity
    /// are deliberately ignored - the array is availability, and the rest means something else.
    /// </remarks>
    private static string ReadFinish(JsonElement metadata)
    {
        if (metadata.ValueKind != JsonValueKind.Object ||
            !metadata.TryGetProperty("finishes", out var finishes) || finishes.ValueKind != JsonValueKind.Array)
            return CardFinish.None;

        var offered = new List<string>(finishes.GetArrayLength());
        foreach (var entry in finishes.EnumerateArray())
        {
            if (entry.ValueKind != JsonValueKind.String) return CardFinish.None;
            offered.Add(entry.GetString()!);
        }

        return CardFinish.FromFinishes(offered);
    }

    /// <summary>Whether Scryfall marks the printing's art as textless, from verified metadata.</summary>
    /// <remarks>Absence or a non-true value is false: only an explicit JSON <c>true</c> counts.</remarks>
    private static bool ReadTextless(JsonElement metadata) =>
        metadata.ValueKind == JsonValueKind.Object
        && metadata.TryGetProperty("textless", out var textless)
        && textless.ValueKind == JsonValueKind.True;

    private static async Task<JsonDocument> ReadMetadataAsync(HttpResponseMessage response, CancellationToken cancellation)
    {
        if (response.Content.Headers.ContentLength > MaximumMetadataBytes)
            throw new InvalidDataException("Scryfall metadata exceeds the response budget.");
        await using var stream = await response.Content.ReadAsStreamAsync(cancellation).ConfigureAwait(false);
        using var buffer = new MemoryStream();
        var chunk = new byte[8192];
        while (true)
        {
            var count = await stream.ReadAsync(chunk, cancellation).ConfigureAwait(false);
            if (count == 0) break;
            if (buffer.Length + count > MaximumMetadataBytes)
                throw new InvalidDataException("Scryfall metadata exceeds the response budget.");
            buffer.Write(chunk, 0, count);
        }
        try { return JsonDocument.Parse(buffer.ToArray()); }
        catch (JsonException ex) { throw new InvalidDataException("Scryfall returned invalid printing metadata.", ex); }
    }
}
