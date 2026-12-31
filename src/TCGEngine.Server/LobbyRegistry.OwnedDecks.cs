// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using System.Collections.Concurrent;
using TCGEngine.Core;
using TCGEngine.Games.Magic;

namespace TCGEngine.Server;

public sealed partial class LobbyRegistry
{
    private sealed record OwnedUpload(string Owner, string Game, string Format, ParsedDeckUpload Deck, bool Guest = false);
    private readonly ConcurrentDictionary<string, OwnedUpload> _ownedUploads = new(StringComparer.Ordinal);
    private readonly object _ownedUploadGate = new();

    private string RoomFormat(MatchRoom room) => CanonicalFormat(room.SpielId ?? ServerEdition.DefaultGameId, room.Configuration.GameFormat, room.Configuration.LeaderCardRoom());
    private string CanonicalFormat(string game, string? format, bool leaderRoom = false) =>
        !string.IsNullOrWhiteSpace(format) ? Spiele.FormateVon(game).FirstOrDefault(f => f.Equals(format, StringComparison.OrdinalIgnoreCase)) ?? format
        : game == "magic" ? leaderRoom ? MagicFormat.Commander.Name : MagicFormat.Constructed.Name
        : Spiele.FormateVon(game).FirstOrDefault() ?? string.Empty;


    private IDeckSource? UploadSource(string game, string format)
    {
        var pool = Spiele.PoolFuer(game);
        if (pool is null || !Spiele.Kennt(game, format)) return null;
        if (pool is MagicCardPool magic && MagicFormat.ByName(format) is { } magicFormat)
            return new MagicDeckSource(magic, magicFormat);
        return new PoolUploadSource(pool, format);
    }

    private sealed class PoolUploadSource : IDeckSource
    {
        private readonly Dictionary<string, CardDefinition> _byId;
        private readonly Dictionary<string, CardDefinition> _byName;
        public PoolUploadSource(ICardPool pool, string format)
        {
            All = pool.Definitions.ToArray(); FormatName = format;
            _byId = All.ToDictionary(d => d.Id, StringComparer.Ordinal);
            _byName = All.GroupBy(d => d.Name, StringComparer.OrdinalIgnoreCase).ToDictionary(g => g.Key, g => g.First(), StringComparer.OrdinalIgnoreCase);
        }
        public string DisplayName => FormatName;
        public string FormatName { get; }
        public DeckBuildRules Rules { get; } = new();
        public IReadOnlyCollection<CardDefinition> All { get; }
        public CardDefinition? Find(string name) => _byId.GetValueOrDefault(name) ?? _byName.GetValueOrDefault(name);
    }

    private IReadOnlyList<string>? UploadedCards(string game, string deckId) =>
        _ownedUploads.TryGetValue(deckId, out var upload) && upload.Game == game ? upload.Deck.CardIds : null;
    private IReadOnlyDictionary<string, string>? UploadedFinishes(string game, string deckId) =>
        _ownedUploads.TryGetValue(deckId, out var upload) && upload.Game == game && upload.Deck.Finishes.Count > 0
            ? upload.Deck.Finishes : StarterFinishes(game, deckId);
    /// <summary>The finishes a game's own starter deck prints its cards in, or null.</summary>
    private static IReadOnlyDictionary<string, string>? StarterFinishes(string game, string deckId) =>
        null;
    private IReadOnlyDictionary<string, IReadOnlyList<string>>? UploadedMixedFinishes(string game, string deckId) =>
        _ownedUploads.TryGetValue(deckId, out var upload) && upload.Game == game && upload.Deck.MixedFinishes.Count > 0
            ? upload.Deck.MixedFinishes : null;
    private string? UploadedName(string game, string deckId) =>
        _ownedUploads.TryGetValue(deckId, out var upload) && upload.Game == game ? upload.Deck.Name : null;

    private string? UploadedProblem(string game, string format, string deckId)
    {
        IReadOnlyList<string> cards;
        if (_ownedUploads.TryGetValue(deckId, out var upload))
        {
            if (upload.Game != game) return "das Deck gehört zu einem anderen TCG.";
            if (upload.Format != format) return "das Deck gehört zu einem anderen Spielmodus.";
            cards = upload.Deck.CardIds;
        }
        else
        {
            var pool = Spiele.PoolFuer(game);
            if (pool is null || !pool.DeckIds.Contains(deckId)) return "das Deck gehört nicht zu diesem TCG.";
            cards = pool.GetDeckById(deckId);
        }
        var rules = Spiele.RegelnFuer(game);
        if (Spiele.PoolFuer(game) is MagicCardPool magicPool && MagicFormat.ByName(format) is { } magicFormat
            && (magicFormat.CommanderMaxCopies is not null || SignatureSpellOf(magicPool, deckId) is not null))
        {
            var commander = _ownedUploads.TryGetValue(deckId, out var owned) ? owned.Deck.Commander
                : magicPool.GetCommanderDefinitionId(deckId);
            // Oathbreaker: the Signature Spell is checked with the commander; a format without one refuses it.
            var partner = _ownedUploads.TryGetValue(deckId, out var ownedPartner) ? ownedPartner.Deck.Partner : magicPool.GetPartnerDefinitionId(deckId);
            return CommanderDeckLegality.ValidateUpload(magicPool, magicFormat, cards, commander, SignatureSpellOf(magicPool, deckId), partner);
        }
        return rules is null ? "das Regelwerk fehlt." : rules.ValidateDeckForConfiguration(format, cards);
    }

    /// <summary>The Signature Spell an uploaded or registered deck names or null.</summary>
    private string? SignatureSpellOf(MagicCardPool pool, string deckId) =>
        _ownedUploads.TryGetValue(deckId, out var owned) ? owned.Deck.SignatureSpell : pool.GetSignatureSpellDefinitionId(deckId);

    public IReadOnlyList<string> AvailableDecksFor(Session session, string game)
    {
        var owner = UserDeckStore.OwnerHash(UserDeckStore.PrincipalOf(session));
        // A private chooser in a room must not advertise uploads its assignment path will refuse.
        // Outside that game's room, catalogue browsing keeps all of the owner's formats available.
        var format = session.LobbyId is { } roomId && _rooms.TryGetValue(roomId, out var room)
            && (room.SpielId ?? ServerEdition.DefaultGameId) == game ? RoomFormat(room) : null;
        return (Spiele.PoolFuer(game)?.DeckIds ?? Array.Empty<string>())
            .Where(id => !_ownedUploads.ContainsKey(id) && OwnsDeck(session, id))
            .Concat(_ownedUploads.Where(pair => (pair.Value.Owner == owner || HasRejoinedDeckAccess(session, pair.Key)) && pair.Value.Game == game
                && (format is null || pair.Value.Format == format)).Select(pair => pair.Key))
            .Distinct(StringComparer.Ordinal).OrderBy(id => id, StringComparer.Ordinal).ToArray();
    }

    public IReadOnlyDictionary<string, string> DeckNamesFor(Session session, string game) =>
        AvailableDecksFor(session, game).Where(id => UploadedName(game, id) is not null)
            .ToDictionary(id => id, id => UploadedName(game, id)!, StringComparer.Ordinal);

    public IReadOnlyDictionary<string, string> DeckNamesFor(Session session) =>
        DeckNamesFor(session, session.LobbyId is { } roomId && _rooms.TryGetValue(roomId, out var room)
            ? room.SpielId ?? ServerEdition.DefaultGameId : ServerEdition.DefaultGameId);

    private string RememberedDeck(Session session, string game, string format, int? botSeat = null)
    {
        var rejoined = botSeat is null ? RejoinedDeckFor(session, game, format) : string.Empty;
        if (rejoined.Length > 0) return rejoined;
        if (DeckStore is null) return string.Empty;
        var id = DeckStore.SelectedDeckId(UserDeckStore.OwnerHash(UserDeckStore.PrincipalOf(session)), game, format, botSeat);
        return !string.IsNullOrWhiteSpace(id) && OwnsDeck(session, id) && UploadedProblem(game, format, id) is null ? id : string.Empty;
    }

    private bool RememberSelection(Session session, MatchRoom room, string deckId, int? botSeat, out string? error)
    {
        error = null;
        if (DeckStore is null || !_ownedUploads.ContainsKey(deckId)) return true;
        // Table-local reuse is not a transfer or a durable selection for this new principal.
        if (botSeat is null && !OwnsDeck(session, deckId) && HasRejoinedDeckAccess(session, deckId)) return true;
        return DeckStore.TrySelect(UserDeckStore.OwnerHash(UserDeckStore.PrincipalOf(session)), room.SpielId ?? ServerEdition.DefaultGameId, RoomFormat(room), deckId, botSeat, out error);
    }

    private DeckListLoader.Result ImportOwnedDeck(Session session, string name, string text, string? lobbyId, int? targetSeat, out string? error)
    {
        error = null;
        DeckListLoader.Result Refuse(string reason)
        {
            return new DeckListLoader.Result(string.Empty, name, string.Empty, null, 0, new[] { reason });
        }
        var currentId = string.IsNullOrWhiteSpace(lobbyId) ? session.LobbyId : lobbyId;
        if (currentId is null || currentId != session.LobbyId || !_rooms.TryGetValue(currentId, out var room))
        { error = "Der Import benötigt den aktuellen Raum."; return Refuse(error); }
        var view = room.Snapshot();
        if (view.Started) { error = "Die Partie wurde bereits gestartet."; return Refuse(error); }
        if (targetSeat is { } seat)
        {
            if (view.HostSessionId != session.Id || !view.Seats.Any(s => s.Index == seat && s.IsBot && s.Occupied))
            { error = "Nur der Host darf einem vorhandenen Bot-Platz ein Deck zuweisen."; return Refuse(error); }
        }
        else if (!view.Seats.Any(s => s.SessionId == session.Id && s.Occupied && !s.IsBot))
        { error = "Zuschauer müssen zuerst einen Platz am Tisch nehmen."; return Refuse(error); }
        var game = room.SpielId ?? ServerEdition.DefaultGameId; var format = RoomFormat(room); var source = UploadSource(game, format);
        if (source is null) { error = "Das TCG oder der Spielmodus wird nicht unterstützt."; return Refuse(error); }
        if (!UploadedDeckParser.TryParse(source, name, text, out var parsed, out error)) return Refuse(error ?? "Ungültige Deckliste.");
        var deck = parsed!;
        // Parsing remains usable for incomplete drafts; certify the actual owned upload before persistence.
        if (source is MagicDeckSource magicSource && source.Rules.SupportsCommander
            && magicSource.ValidateUpload(deck.CardIds, deck.Commander, deck.SignatureSpell, deck.Partner) is { } problem)
        { error = problem; return Refuse(problem); }
        var magic = Spiele.PoolFuer(game) as MagicCardPool;
        // The format says which kinds may lead a deck (Brawl: a legendary creature or planeswalker); every
        // other Magic format keeps the legendary creature it always required.
        var commanderFormat = MagicFormat.ByName(format) ?? MagicFormat.Commander;
        if (deck.Commander is { } commander && (magic is null || source.Find(commander) is not { } definition
            || !CommanderDeckLegality.IsCommanderKind(commanderFormat, definition) || deck.CardIds.Count(id => id == commander) != 1))
        { error = CommanderDeckLegality.CommanderRefusal(commanderFormat); return Refuse(error); }
        var owner = UserDeckStore.OwnerHash(UserDeckStore.PrincipalOf(session));
        var guest = IsGuest(session);
        if (guest && GuestUploadRefusal(text) is { } tooMuch) { error = tooMuch; return Refuse(tooMuch); }
        string savedId;
        lock (_ownedUploadGate)
        {
            if (!DeckStore!.TrySave(owner, game, format, deck.Name, text, out savedId, out error)) return Refuse(error ?? "Speichern fehlgeschlagen.");
            _ownedUploads[savedId] = new OwnedUpload(owner, game, format, deck, guest);
            _deckOwners[savedId] = owner;
            magic?.RegisterUploadedCommander(savedId, deck.CardIds, deck.Commander);
            magic?.RegisterUploadedSignatureSpell(savedId, deck.CardIds, deck.SignatureSpell);
            magic?.RegisterUploadedPartner(savedId, deck.CardIds, deck.Partner);
            // Persist before advertising success; a failed assignment leaves the saved deck available for correction.
        }
        bool assigned;
        if (targetSeat is { } bot)
            assigned = TryAssignBotDeck(session, currentId, bot, savedId, out error);
        else
            assigned = TryChooseDeck(session, currentId, savedId, out error);
        return new DeckListLoader.Result(assigned ? savedId : string.Empty, deck.Name, format, deck.Leader, deck.CardIds.Count,
            error is null ? Array.Empty<string>() : new[] { error })
        {
            FinishesNotKept = deck.FinishesNotKept,
            PrintingsReplaced = deck.PrintingsReplaced,
        };
    }


    private void RestoreOwnedDecks()
    {
        if (DeckStore is null) return;
        foreach (var stored in DeckStore.ListAll())
        {
            var source = UploadSource(stored.Game, stored.Format);
            if (source is null || !UploadedDeckParser.TryParse(source, stored.Name, stored.Text, out var parsed, out _)) continue;
            if (source is MagicDeckSource magicSource && source.Rules.SupportsCommander
                && magicSource.ValidateUpload(parsed!.CardIds, parsed.Commander, parsed.SignatureSpell, parsed.Partner) is not null) continue;
            if (Spiele.PoolFuer(stored.Game) is MagicCardPool magic)
            {
                try
                {
                    magic.RegisterUploadedCommander(stored.DeckId, parsed!.CardIds, parsed.Commander);
                    magic.RegisterUploadedSignatureSpell(stored.DeckId, parsed.CardIds, parsed.SignatureSpell);
                    magic.RegisterUploadedPartner(stored.DeckId, parsed.CardIds, parsed.Partner);
                }
                catch (ArgumentException) { continue; }
            }
            _ownedUploads[stored.DeckId] = new OwnedUpload(stored.OwnerHash, stored.Game, stored.Format, parsed!);
            _deckOwners[stored.DeckId] = stored.OwnerHash;
        }
    }
}
