// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using System.Text.Json;
using TCGEngine.Core;

namespace TCGEngine.Games.Magic.Images;

/// <summary>Where card images come from. Each provider is a separate, replaceable source.</summary>
public interface ICardImageProvider
{
    /// <summary>Stable id used in config and on the command line, e.g. "mtgjson".</summary>
    string Id { get; }

    /// <summary>Name shown in the provider picker.</summary>
    string DisplayName { get; }

    /// <summary>Human-readable description of what the user gets and what it costs them.</summary>
    string Description { get; }

    /// <summary>False when the provider needs credentials the user has not supplied yet.</summary>
    bool IsConfigured { get; }

    /// <summary>
    /// The remote URL for one card image, or null when this provider has no image for it.
    /// Returning null is normal: not every provider covers every printing.
    /// </summary>
    Uri? ImageUrl(string cardId, string? setCode = null, string? collectorNumber = null);

    /// <summary>
    /// Credits the user must honour, e.g. attribution required by the provider's terms.
    /// Shown next to the picker entry so the choice is an informed one.
    /// </summary>
    string Attribution { get; }
}

/// <summary>One card's image as stored on disk.</summary>
public sealed record CardImageEntry(
    string CardId,
    string ProviderId,
    string FileName,
    int Width,
    int Height,
    DateTimeOffset RetrievedAt)
{
    public string Path => System.IO.Path.Combine(
        System.IO.Path.GetDirectoryName(FileName) ?? string.Empty,
        System.IO.Path.GetFileName(FileName));
}

/// <summary>
/// A local image cache. Images are content-addressed by provider and card, so switching provider
/// does not mix up pictures, and deleting the cache is always safe.
/// </summary>
public sealed class CardImageCache
{
    private readonly string _root;
    private readonly Dictionary<string, CardImageEntry> _index = new(StringComparer.OrdinalIgnoreCase);

    public CardImageCache(string rootDirectory)
    {
        _root = rootDirectory;
        Directory.CreateDirectory(_root);
        Load();
    }

    public string Root => _root;

    public int Count => _index.Count;

    public IReadOnlyCollection<CardImageEntry> Entries => _index.Values;

    private static string Key(string providerId, string cardId) => $"{providerId}::{cardId}";

    public bool TryGet(string providerId, string cardId, out CardImageEntry? entry) =>
        _index.TryGetValue(Key(providerId, cardId), out entry);

    public bool Has(string providerId, string cardId) => _index.ContainsKey(Key(providerId, cardId));

    /// <summary>Absolute path of a cached image, whether or not it exists yet.</summary>
    public string PathFor(string providerId, string cardId)
    {
        var safeProvider = Sanitize(providerId);
        var safeCard = Sanitize(cardId);
        return System.IO.Path.Combine(_root, safeProvider, safeCard + ".jpg");
    }

    public void Remember(string providerId, string cardId, string fileName, int width, int height)
    {
        var entry = new CardImageEntry(cardId, providerId, fileName, width, height, DateTimeOffset.UtcNow);
        _index[Key(providerId, cardId)] = entry;
        Save();
    }

    /// <summary>Removes every cached image of one provider, so a provider can be switched cleanly.</summary>
    public int ForgetProvider(string providerId)
    {
        var providerDirectory = System.IO.Path.Combine(_root, Sanitize(providerId));
        if (Directory.Exists(providerDirectory))
            Directory.Delete(providerDirectory, recursive: true);

        var removed = _index.Keys
            .Where(k => k.StartsWith(providerId + "::", StringComparison.OrdinalIgnoreCase))
            .ToList();

        foreach (var key in removed)
            _index.Remove(key);

        Save();
        return removed.Count;
    }

    private static string Sanitize(string value) =>
        string.Concat(value.Select(c => Path.GetInvalidFileNameChars().Contains(c) ? '_' : c));

    private string IndexPath => System.IO.Path.Combine(_root, "index.json");

    private void Load()
    {
        if (!File.Exists(IndexPath))
            return;

        try
        {
            var json = File.ReadAllText(IndexPath);
            var loaded = JsonSerializer.Deserialize<List<CardImageEntry>>(json, JsonOptions);
            if (loaded is null)
                return;

            foreach (var entry in loaded)
                _index[Key(entry.ProviderId, entry.CardId)] = entry;
        }
        catch (JsonException)
        {
            // A damaged index must never stop the game. The images are still on disk; only the
            // fast lookup is lost, and it is rebuilt the next time a file is downloaded.
        }
        catch (IOException)
        {
        }
    }

    private void Save()
    {
        try
        {
            File.WriteAllText(IndexPath, JsonSerializer.Serialize(_index.Values.ToList(), JsonOptions));
        }
        catch (IOException)
        {
            // Persistence is a convenience here, not a correctness requirement.
        }
    }

    private static readonly JsonSerializerOptions JsonOptions = new() { WriteIndented = true };
}
