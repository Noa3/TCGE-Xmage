// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using System.Collections.Concurrent;
using Godot;
using TCGEngine.Core;

namespace TCGEngine.Client.Presentation;

/// <summary>Loads the picture of a card at an XMage table the first time it is shown, once the player agreed to it.</summary>
/// <remarks>
/// <para>
/// XMage names every card with its set and collector number and sends no picture, and nobody knows an opponent's deck
/// beforehand: a download of one's own deck leaves half of the table without pictures.
/// </para>
/// <para>
/// The answer is kept in a file of its own; without a yes nothing is asked. The requests go through the picture dialog's
/// provider (Scryfall: one at a time, paced, each picture fetched once) and end up in the client's picture folder.
/// </para>
/// </remarks>
public partial class XmagePictureFeed : Node
{
    private const string AnswerFile = "user://table-pictures";
    /// <summary>The picture folder of the cards XMage's servers send.</summary>
    private const string Game = "magic";
    private static XmagePictureFeed? _current;
    private readonly ConcurrentQueue<CardImageKey> _saved = new();
    private CardImageFeed? _feed;
    private IDisposable? _provider;
    private int _asked;

    private static bool Scripted => OS.GetCmdlineUserArgs().Contains("--visual-check");

    // A scripted run asks for at most this many pictures (--table-pictures=N), so that a check never pulls more than it looks at.
    private static int ScriptedLimit => OS.GetCmdlineUserArgs().Select(arg => arg.StartsWith("--table-pictures=", StringComparison.Ordinal)
        && int.TryParse(arg["--table-pictures=".Length..], out var most) ? most : 0).DefaultIfEmpty(0).Max();

    /// <summary>Whether the player was asked, whatever the answer was.</summary>
    public static bool Answered => Scripted || Godot.FileAccess.FileExists(AnswerFile);

    /// <summary>Whether pictures are loaded as cards appear.</summary>
    public static bool Allowed => Scripted ? ScriptedLimit > 0
        : Godot.FileAccess.FileExists(AnswerFile) && Godot.FileAccess.GetFileAsString(AnswerFile).Trim() == "yes";

    /// <summary>Keeps the player's answer.</summary>
    public static void Allow(bool load)
    {
        if (Scripted) return;
        using (var answer = Godot.FileAccess.Open(AnswerFile, Godot.FileAccess.ModeFlags.Write)) answer?.StoreString(load ? "yes\n" : "no\n");
        // Cards that were shown before the yes are asked for again by their next view.
        if (!load && _current is { } running && IsInstanceValid(running)) running.StopLoading();
    }

    public static void Attach(Node host)
    {
        if (_current is { } existing && IsInstanceValid(existing) && existing.IsInsideTree()) return;
        _current = new XmagePictureFeed { Name = "XmagePictureFeed" };
        host.AddChild(_current);
    }

    public override void _EnterTree() => CardArtworkCache.PictureMissing += Missing;

    public override void _ExitTree()
    {
        CardArtworkCache.PictureMissing -= Missing;
        StopLoading();
        if (ReferenceEquals(_current, this)) _current = null;
    }

    private void StopLoading()
    {
        _feed?.Dispose(); _feed = null;
        _provider?.Dispose(); _provider = null;
    }

    private void Missing(string game, CardImageKey key)
    {
        if (game != Game || key.CollectorNumber.Length == 0 || !Allowed || Scripted && _asked >= ScriptedLimit) return;
        if (Feed()?.Enqueue(key) == true) _asked++;
    }

    private CardImageFeed? Feed()
    {
        if (_feed is not null) return _feed;
        try
        {
            var store = new CardImageStore(CardImageLoader.CaptureRootPreparation()(), Game);
            store.Load();
            // XMage may name a set Scryfall does not carry under that code; the card's own name is still right.
            var provider = new ScryfallCardImageProvider(new System.Net.Http.HttpClient { Timeout = TimeSpan.FromSeconds(20) },
                ownsClient: true, allowNamedFallback: true);
            _provider = provider;
            _feed = new CardImageFeed(store, LimitedCardImageProvider.Wrap(provider));
            _feed.Result += result => { if (result.Outcome == CardImageOutcome.Saved) _saved.Enqueue(result.Key); };
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or InvalidDataException)
        {
            GD.Print($"[Artwork] The picture folder is not usable ({e.GetType().Name}); pictures are not loaded on sight.");
        }
        return _feed;
    }

    public override void _Process(double delta)
    {
        while (_saved.TryDequeue(out var key)) CardArtworkCache.Refresh(GetTree(), Game, key);
    }
}
