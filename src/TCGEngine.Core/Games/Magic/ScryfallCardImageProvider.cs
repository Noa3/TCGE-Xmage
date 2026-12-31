// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using System.Net;
using System.Security.Cryptography;
using System.Text.Json;

namespace TCGEngine.Core;

/// <summary>
/// Card illustrations from Scryfall, one card at a time.
/// </summary>
/// <remarks>
/// <para>
/// <b>Incomplete printing keys.</b> Scryfall's <c>/cards/named</c> takes
/// <c>format=image</c> and answers with the picture itself, which is one request per card. Asking
/// for JSON and then fetching <c>image_uris.normal</c> is two requests for the same card, and the
/// second one is a different host - so a client that works for the first fails for the second
/// with a network error that has nothing to do with the card.
/// </para>
/// <para>
/// <b>Complete printing keys.</b> Name, set and collector number use the collector endpoint.
/// Its JSON identity must match before the corresponding image is requested; a 404 never falls
/// back to unrelated artwork. Full catalogue set names resolve through the official set list.
/// The name-only endpoint is retained only when the key does not specify a complete printing.
/// </para>
/// <para>
/// <b>The default version is "png", and that is not a preference.</b> Measured against the live
/// API: <c>version=normal</c>, <c>large</c> and <c>border_crop</c> all answer
/// <c>content-type: image/jpeg</c>, and only <c>version=png</c> answers <c>image/png</c>. The
/// store validates PNG signatures and writes ".png", so a JPEG response is rejected by
/// <see cref="CardImageStore.Save"/> - every single card, with an error that says the file is
/// not a PNG and tells the player nothing about the actual cause. This was found by running it
/// against Scryfall, not by reading the docs; the version list is documented and the content type
/// per version is not.
/// </para>
/// <para>
/// <b>No key.</b> Scryfall asks for a User-Agent identifying the client and nothing else for
/// anonymous use. This provider enforces the API's endpoint-specific minimum spacing,
/// including fallback requests. A downloader may add a longer delay between cards.
/// </para>
/// <para>
/// <b>A 404 is not an error.</b> It is a card the provider does not have, which the store
/// remembers so it is not asked again. Treating it as a failure would leave a player re-asking
/// about a card that will never arrive for the whole life of the installation.
/// </para>
/// </remarks>
public sealed partial class ScryfallCardImageProvider : ICardImageProvider, IDisposable
{
    private readonly HttpClient _http;
    private readonly string _baseUrl;
    private readonly string _userAgent;
    private readonly string _version;
    private readonly bool _ownsClient;
    private readonly bool _allowNamedFallback;

    /// <param name="baseUrl">
    /// The service root, for a test that points the provider at a local server. It is a parameter
    /// rather than a constant because a test that cannot redirect the provider has to reach
    /// Scryfall to test it, and a test that reaches Scryfall is slow, flaky and rude.
    /// </param>
    /// <param name="allowNamedFallback">
    /// When a complete printing key 404s, retry by exact card name without a set filter. Off by default:
    /// the strict path exists so a wrong set or number never becomes another printing's artwork. The
    /// caller that plays on an XMage server turns it on because XMage can name a custom or re-coded set that Scryfall does not
    /// carry, and showing the card's own name artwork is better than showing none - the card's identity
    /// on screen is still XMage's name, and the source URL records which request produced the picture.
    /// </param>
    /// <summary>Creates a provider with its own HTTP client, and closes it when disposed.</summary>
    public ScryfallCardImageProvider(
        string userAgent = "TCGEngine/1.0 (card image downloader)",
        string imageVersion = "png")
        : this(new HttpClient(), userAgent, imageVersion, ownsClient: true)
    {
    }

    /// <summary>
    /// Creates a provider over a client the caller owns, so a test can point it at a local server.
    /// </summary>
    public ScryfallCardImageProvider(
        HttpClient http,
        string userAgent = "TCGEngine/1.0 (card image downloader)",
        string imageVersion = "png",
        bool ownsClient = false,
        string? baseUrl = null,
        bool allowNamedFallback = false)
    {
        ArgumentNullException.ThrowIfNull(http);

        _http = http;
        _baseUrl = (baseUrl ?? "https://api.scryfall.com").TrimEnd('/') + "/cards/named";
        _userAgent = userAgent;
        _version = imageVersion;
        _ownsClient = ownsClient;
        _allowNamedFallback = allowNamedFallback;
        // Closing/reopening a dialog must not reset the production API's clock or 429 cooldown.
        // Alternate local/test origins remain isolated; no unbounded global origin cache is needed.
        _pacing = Uri.TryCreate(_baseUrl, UriKind.Absolute, out var endpoint)
            && string.Equals(endpoint.GetLeftPart(UriPartial.Authority), "https://api.scryfall.com", StringComparison.OrdinalIgnoreCase)
            ? SharedApiPacing : new RequestPacing();
        _printingGate = _pacing.Gate;

        if (http.DefaultRequestHeaders.UserAgent.Count == 0)
            http.DefaultRequestHeaders.UserAgent.ParseAdd(userAgent);

        // Scryfall antwortet 400 mit "HTTP requests to api.scryfall.com must contain a User-Agent
        // and Accept header" - nicht mit 403 und nicht mit einem Hinweis im README, sondern mit
        // einem JSON-Fehlerkoerper, den man lesen muss. Ein User-Agent allein reicht nicht.
        //
        // Das fiel nur mit einem echten Aufruf auf: der lokale Testserver in
        // ScryfallProviderTests beantwortet jede Anfrage, also fiel ein fehlender Header nicht
        // auf. Genau die Luecke, die ein Test gegen die eigene Mock-Funktion hat.
        if (http.DefaultRequestHeaders.Accept.Count == 0)
            http.DefaultRequestHeaders.Accept.ParseAdd("image/png,image/*;q=0.8,*/*;q=0.5");
    }

    /// <inheritdoc/>
    public string Name => "Scryfall";

    /// <summary>
    /// Closes the HTTP client, but only when this provider made it.
    /// </summary>
    /// <remarks>
    /// A caller that passed its own client - a test with a local server, a server process that
    /// shares one pool for four providers - keeps ownership of it and is responsible for closing
    /// it. Disposing a client somebody else owns would close connections that are still in use,
    /// and the failure of that shows up as a random request abort somewhere else.
    /// </remarks>
    public void Dispose()
    {
        if (_ownsClient)
            _http.Dispose();
        if (!ReferenceEquals(_pacing, SharedApiPacing)) _printingGate.Dispose();
    }

    /// <inheritdoc/>
    public async Task<CardImageFetch?> FetchAsync(
        CardImageKey key, CancellationToken cancellation = default)
    {
        ArgumentNullException.ThrowIfNull(key);
        if (string.IsNullOrWhiteSpace(key.CardName)) throw new InvalidDataException("A card name is required for artwork identity verification.");
        if (HasPrinting(key))
        {
            var printing = await FetchPrintingAsync(key, cancellation).ConfigureAwait(false);
            if (printing is not null || !_allowNamedFallback) return printing;
            // The exact printing is not on Scryfall. For an XMage card this can mean a custom set or a
            // set code the two projects spell differently; the name is still the card's own, so ask for
            // it without the filter that failed. The source URL records which request answered.
            key = new CardImageKey(key.CardName, string.Empty, string.Empty);
        }

        // Named and collector calls share ownership of the request clock and set-resolution cache.
        await _printingGate.WaitAsync(cancellation).ConfigureAwait(false);
        try { return await FetchNamedAsync(key, cancellation).ConfigureAwait(false); }
        finally { _printingGate.Release(); }
    }

    private async Task<CardImageFetch?> FetchNamedAsync(CardImageKey key, CancellationToken cancellation)
    {

        var url = BuildUrl(key);

        using var response = await GetPrintingResponseAsync(url, false, cancellation, 500).ConfigureAwait(false);

        if (response.StatusCode == HttpStatusCode.NotFound)
        {
            // Ein 404 mit gesetztem Filter beweist nicht, dass es die Karte nicht gibt - er
            // beweist, dass Scryfall diese Karte nicht in diesem Set fuehrt. Gemessen:
            // "Ashnod's Altar" ohne Filter antwortet 200, mit "set=ant" 404, weil Scryfall
            // Antiquities nicht unter dem Kuerzel kennt, das der xmage-Katalog fuehrt.
            //
            // Ohne den zweiten Versuch bekaeme der Spieler "kein Bild vorhanden" fuer eine Karte,
            // die es gibt, und der Store wuerde sie sich merken - ab dann frage er nie wieder,
            // und der Fehler ist fuer die Lebensdauer der Installation eingebaut.
            if (string.IsNullOrWhiteSpace(key.SetCode))
                return null;

            var ohneSetUrl = BuildUrlWithoutSetFilter(key);

            using var ohneSetAntwort = await GetPrintingResponseAsync(ohneSetUrl, false, cancellation, 500).ConfigureAwait(false);

            if (ohneSetAntwort.StatusCode == HttpStatusCode.NotFound)
                return null;
            // Rate limits, authentication failures and outages are retryable failures, not absence.
            ohneSetAntwort.EnsureSuccessStatusCode();

            var ohneFilterBytes = await ohneSetAntwort.Content
                .ReadAsByteArrayAsync(cancellation)
                .ConfigureAwait(false);

            return new CardImageFetch(
                ohneFilterBytes,
                ohneSetUrl,
                Convert.ToHexString(SHA256.HashData(ohneFilterBytes)).ToLowerInvariant());
        }

        response.EnsureSuccessStatusCode();

        var bytes = await response.Content.ReadAsByteArrayAsync(cancellation).ConfigureAwait(false);

        return new CardImageFetch(
            bytes,
            url,
            Convert.ToHexString(SHA256.HashData(bytes)).ToLowerInvariant());
    }

    /// <summary>
    /// The legacy named-image URL for an incomplete printing key. Complete FetchAsync requests
    /// verify the collector endpoint instead; full set names require asynchronous resolution.
    /// </summary>
    /// <remarks>
    /// Exposed so a test can assert the exact query string rather than parsing a response, and so
    /// a player-facing log can show which request produced which file. The name is percent-encoded
    /// because card names contain apostrophes, slashes and " - " separators, and an unencoded
    /// apostrophe is at best a different request and at worst a different card.
    /// </remarks>
    public string BuildUrl(CardImageKey key) => BuildUrl(key, setCode: key.SetCode);

    /// <summary>
    /// The same request with the set filter left out, for the retry after a 404.
    /// </summary>
    /// <remarks>
    /// <para>
    /// A separate method rather than a <c>setCode: null</c> parameter, because null was already
    /// the default for "use the card's own set code" and one optional string cannot say both
    /// "the card's set" and "no set at all". The first version did exactly that, so
    /// <c>BuildUrl(key, setCode: null)</c> returned the URL with the filter still in it, the
    /// retry re-asked the question that had just failed, and Ashnod's Altar stayed "not offered"
    /// for a card that has a picture. A parameter that reads as one thing and means another is
    /// worse than no parameter.
    /// </para>
    /// </remarks>
    public string BuildUrlWithoutSetFilter(CardImageKey key)
    {
        ArgumentNullException.ThrowIfNull(key);

        return $"{_baseUrl}?exact={Uri.EscapeDataString(key.CardName)}&format=image&version={_version}";
    }

    private string BuildUrl(CardImageKey key, string? setCode)
    {
        ArgumentNullException.ThrowIfNull(key);

        var set = setCode ?? key.SetCode;

        var url = $"{_baseUrl}?exact={Uri.EscapeDataString(key.CardName)}&format=image&version={_version}";

        // Ein leerer Set-Code darf nicht als Parameter geschickt werden: Scryfall wuerde ihn als
        // leeren Filter lesen und entweder alles oder nichts zurueckgeben.
        if (!string.IsNullOrWhiteSpace(set))
            url += $"&set={Uri.EscapeDataString(set)}";

        return url;
    }
}
