// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Client.Localization;
using TCGEngine.Client.Presentation;
using TCGEngine.Core;

namespace TCGEngine.Client;

public partial class App
{
    private CardImageDialog? _pictureDownload;
    private IReadOnlyDictionary<string, IReadOnlyList<string>> _pictureDeckGames =
        new Dictionary<string, IReadOnlyList<string>>();

    private void OpenDeckPictures(string deckId)
    {
        if (_pictureDownload is { } existing && Godot.GodotObject.IsInstanceValid(existing) && !existing.IsQueuedForDeletion())
        { existing.ShowExistingSelection(); return; }
        if (!_model.DeckLegalities.TryGetValue(deckId, out var legal) || legal.Cards.Count == 0)
        { _status.Text = UiLocalization.Text("images.deck.no_list"); return; }
        var matches = _pictureDeckGames.Where(entry => entry.Value.Contains(deckId, StringComparer.Ordinal)).Select(entry => entry.Key).ToArray();
        // The original protocol catalog was Magic-only. Explicit modern catalogs must resolve unambiguously.
        var gameId = matches.Length == 1 ? matches[0] : _pictureDeckGames.Count == 0 ? "magic" : null;
        if (gameId is null || !PicturesOffered(gameId))
        { _status.Text = UiLocalization.Text("images.deck.no_source"); return; }
        var wanted = legal.Cards.Select(card => new CardImageKey(card.Name, card.SetCode, card.CollectorNumber)).ToArray();
        OpenSelectedPictures(gameId, deckId, wanted);
    }


    /// <summary>
    /// The stage game's catalogue for pictures, parsed once: the room's button runs on the UI thread, and the embedded
    /// catalogue is 1.3 MB of JSON. It is immutable, so the download's provider shares it.
    /// </summary>


    private void OpenDraftPictures(string gameId, IReadOnlyList<CardImageKey> wanted)
    {
        var drafts = false;
        drafts |= gameId == "magic";
        if (!drafts || wanted.Count == 0) return;
        OpenSelectedPictures(gameId, null, wanted);
    }

    private void OpenSelectedPictures(string gameId, string? deckId, IReadOnlyList<CardImageKey> wanted)
    {
        if (_pictureDownload is { } existing && Godot.GodotObject.IsInstanceValid(existing) && !existing.IsQueuedForDeletion())
        { existing.ShowExistingSelection(); return; }
        var prepareRoot = CardImageLoader.CaptureRootPreparation();
        // XMage may name a custom or re-coded set that Scryfall does not carry. The bridge's cards
        // still carry the card's own name, so the download may ask by name after the printing 404s.
        var namedFallback = _model.ServerVersion.Contains("xmage-bridge", StringComparison.OrdinalIgnoreCase);
        var dialog = new CardImageDialog(() => PreparePictureSource(prepareRoot(), gameId, deckId, namedFallback), wanted) { ZIndex = FrontendStyle.DialogLayer };
        OwnPictureDownload(dialog);
    }

    /// <summary>Whether this client can fetch pictures for a game's cards.</summary>
    private static bool PicturesOffered(string gameId) => gameId switch
    {
        "magic" => true,
        _ => false,
    };

    private static (CardImageStore, ICardImageProvider, IDisposable?, string?) PreparePictureSource(
        string root, string gameId, string? deckId, bool allowNamedFallback = false)
    {
        IDisposable? ownedProvider = null;
        try
        {
            var store = new CardImageStore(root, gameId);
            var local = deckId is null
                ? GameOwnPictures(root, gameId)
                : ExistingPictureSources(root, gameId, deckId);
            ICardImageProvider provider = local;
            if (gameId == "magic")
            {
                var remote = new ScryfallCardImageProvider(
                    new HttpClient { Timeout = TimeSpan.FromSeconds(20) },
                    ownsClient: true,
                    allowNamedFallback: allowNamedFallback);
                ownedProvider = remote;
                provider = new FallbackCardImageProvider(local, remote);
            }
            else
            {
                // Any other game shows the pictures the player already has.
            }

            // The folder, not a sentence: the dialog words it on the scene thread in the current language.
            var result = (store, provider, ownedProvider, CardImageLoader.FallbackFolder);
            ownedProvider = null;
            return result;
        }
        finally { ownedProvider?.Dispose(); }
    }

    // Each local source carries the catalogue wording the dialog shows for it: the game's and the deck's own-card
    // folders have the same folder name, and only these names tell them apart.
    internal static ICardImageProvider ExistingPictureSources(string root, string gameId, string deckId) =>
        new FallbackCardImageProvider(
            GameOwnPictures(root, gameId),
            CardImageSourceNames.Named(new LocalCardImageProvider(Path.Combine(root, CardImageKey.Sanitize(deckId), "own-cards")),
                CardImageSourceNames.DeckOwnCards, "own-cards"),
            CardImageSourceNames.Named(new LegacyPictureProvider(Path.Combine(root, CardImageKey.Sanitize(deckId))), CardImageSourceNames.DeckCache));

    private static ICardImageProvider GameOwnPictures(string root, string gameId) =>
        CardImageSourceNames.Named(new LocalCardImageProvider(Path.Combine(root, gameId, "own-cards")), CardImageSourceNames.GameOwnCards, "own-cards");

    private sealed class LegacyPictureProvider(string root) : ICardImageProvider
    {
        private readonly LocalCardImageProvider _local = new(root);
        public string Name => "Existing deck cache";
        public Task<CardImageFetch?> FetchAsync(CardImageKey key, CancellationToken cancellation = default) =>
            _local.FetchAsync(new CardImageKey(key.Key, string.Empty, string.Empty), cancellation);
    }

    internal CardImageDialog OpenPictureDownload(CardImageStore store, ICardImageProvider provider,
        IReadOnlyList<CardImageKey> wanted, IDisposable? ownedProvider)
        => AttachPictureDownload(store, provider, wanted, ownedProvider, prepareInBackground: false);

    private CardImageDialog AttachPictureDownload(CardImageStore store, ICardImageProvider provider,
        IReadOnlyList<CardImageKey> wanted, IDisposable? ownedProvider, bool prepareInBackground)
    {
        if (_pictureDownload is { } existing && Godot.GodotObject.IsInstanceValid(existing) && !existing.IsQueuedForDeletion())
        {
            ownedProvider?.Dispose();
            existing.ShowExistingSelection();
            return existing;
        }
        var dialog = new CardImageDialog(store, provider, wanted, ownedProvider, prepareInBackground) { ZIndex = FrontendStyle.DialogLayer };
        OwnPictureDownload(dialog);
        return dialog;
    }

    private void OwnPictureDownload(CardImageDialog dialog)
    {
        _pictureDownload = dialog;
        dialog.Closed += () => { if (ReferenceEquals(_pictureDownload, dialog)) _pictureDownload = null; };
        AddChild(dialog);
        RefreshPictureDownloadSlot();
    }

    /// <summary>Where the running download shows its progress; a lesson's panel keeps clear of it.</summary>
    private Godot.Rect2? PictureDock() => _pictureDownload is { } dialog && Godot.GodotObject.IsInstanceValid(dialog) ? dialog.DockRect : null;

    private void RefreshPictureDownloadSlot()
    {
        if (_pictureDownload is { } dialog && Godot.GodotObject.IsInstanceValid(dialog) && !dialog.IsQueuedForDeletion())
            dialog.SetBackgroundSlot(_matchScreen?.GetNodeOrNull<Godot.Control>("Rail/Content/ImageDownloadSlot"));
    }

    private void ReleasePictureDownloadSlot()
    {
        if (_pictureDownload is { } dialog && Godot.GodotObject.IsInstanceValid(dialog) && !dialog.IsQueuedForDeletion())
            dialog.SetBackgroundSlot(null);
    }
}
