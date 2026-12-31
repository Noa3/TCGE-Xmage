// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

namespace TCGEngine.Games.Magic.Images;

/// <summary>
/// Scryfall, the image source MTGJSON itself recommends.
///
/// Note on URL construction: Scryfall moved image hosting to federated hosts (c1.scryfall.com
/// and siblings) and explicitly advises against building image paths by hand. This provider
/// therefore resolves cards through the API with <c>format=image</c> and follows the redirect,
/// rather than concatenating a scryfallId into a path that may no longer be correct.
/// </summary>
public sealed class ScryfallImageProvider : ICardImageProvider
{
    private readonly string _apiBase;

    public ScryfallImageProvider(string apiBase = "https://api.scryfall.com")
    {
        _apiBase = apiBase.TrimEnd('/');
    }

    public string Id => "scryfall";

    public string DisplayName => "Scryfall";

    public string Description =>
        "Official card imagery via Scryfall's API. Free, no account needed, and the source that " +
        "MTGJSON itself points to. Downloading many images means caching a local copy, which is " +
        "exactly what this tool does.";

    public bool IsConfigured => true;

    public string Attribution =>
        "Card images are copyright Wizards of the Coast. Scryfall presents them for personal, " +
        "non-commercial use. Do not redistribute the downloaded images.";

    /// <summary>
    /// The lookup endpoint for a card. Returns a URL that redirects to the image, so no image path
    /// is ever assembled by hand.
    /// </summary>
    public Uri? ImageUrl(string cardId, string? setCode = null, string? collectorNumber = null)
    {
        if (!string.IsNullOrWhiteSpace(setCode) && !string.IsNullOrWhiteSpace(collectorNumber))
        {
            return new Uri(
                $"{_apiBase}/cards/{Uri.EscapeDataString(setCode)}/{Uri.EscapeDataString(collectorNumber)}?format=image&version=normal");
        }

        // By name is the only option when the card data has no set information, which is the normal
        // case for the built-in starter set.
        //
        // The name must be encoded as a form value, not with EscapeDataString: percent-encoding the
        // space as %20 is decoded server-side back into a literal space, and the /cards/named endpoint
        // rejects a name containing an unescaped space with 400. A '+' is what the endpoint expects.
        return new Uri($"{_apiBase}/cards/named?exact={FormEncode(CardNameFor(cardId))}&format=image&version=normal");
    }

    /// <summary>Turns an engine card id such as "air-elemental" into the printed name "Air Elemental".</summary>
    private static string CardNameFor(string cardId) =>
        cardId.Replace('-', ' ').Trim();

    /// <summary>
    /// Encodes a query value the way a browser form would. EscapeDataString is not a substitute:
    /// its "%20" is not what this endpoint accepts for spaces.
    /// </summary>
    private static string FormEncode(string value) =>
        string.Concat(value.Select(c => c == ' ' ? "+" : Uri.EscapeDataString(c.ToString())));
}

/// <summary>
/// Gatherer, Wizards' own card browser. Kept as a second option because it is the most authoritative
/// source for older printings, at the cost of a worse-looking image and stricter rate limits.
/// </summary>
public sealed class GathererImageProvider : ICardImageProvider
{
    private readonly string _base;

    public GathererImageProvider(string imageBase = "https://gatherer.wizards.com/Handlers/Image.ashx")
    {
        _base = imageBase;
    }

    public string Id => "gatherer";

    public string DisplayName => "Gatherer (Wizards)";

    public string Description =>
        "Wizards' own card browser. Authoritative for older printings, but slower and subject to " +
        "stricter rate limits than Scryfall. Needs a multiverse id, so it cannot serve the " +
        "built-in starter cards, which have none.";

    public bool IsConfigured => true;

    public string Attribution =>
        "Card images are copyright Wizards of the Coast, served by Gatherer for personal use.";

    public Uri? ImageUrl(string cardId, string? setCode = null, string? collectorNumber = null)
    {
        // Gatherer is keyed by multiverse id, which is not the card id this engine uses internally.
        // Rather than guess, a caller must pass a multiverse id as the cardId.
        if (!int.TryParse(cardId, out var multiverseId) || multiverseId <= 0)
            return null;

        return new Uri($"{_base}?type=card&multiverseid={multiverseId}");
    }
}

/// <summary>
/// A provider that reads images from a folder the user already has, e.g. a XMage or MTGO install.
/// This is the "no download" option and is always available.
/// </summary>
public sealed class LocalFolderImageProvider : ICardImageProvider
{
    private readonly string _folder;

    public LocalFolderImageProvider(string folder)
    {
        _folder = folder;
    }

    public string Id => "local";

    public string DisplayName => "Local folder";

    public string Description =>
        $"Uses images already on this machine from {_folder}. Nothing is downloaded. " +
        "Useful if you already have an image collection and do not want a second copy.";

    public bool IsConfigured => Directory.Exists(_folder);

    public string Attribution => "Whatever the images in that folder were licensed under. Your responsibility.";

    public Uri? ImageUrl(string cardId, string? setCode = null, string? collectorNumber = null)
    {
        if (!IsConfigured)
            return null;

        foreach (var extension in new[] { ".jpg", ".jpeg", ".png", ".webp" })
        {
            var candidate = Path.Combine(_folder, cardId + extension);
            if (File.Exists(candidate))
                return new Uri(candidate);
        }

        return null;
    }
}
