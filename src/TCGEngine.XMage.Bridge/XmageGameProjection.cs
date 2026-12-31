// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;
using TCGEngine.Server;
using TCGEngine.XMage;

namespace TCGEngine.XMage.Bridge;

/// <summary>
/// XMage's pushed <c>mage.view.GameView</c> becomes this protocol's <see cref="PlayerView"/>.
/// </summary>
/// <remarks>
/// <para>
/// <b>Why a bridge may build a view at all.</b> <see cref="PlayerView"/> is a set of data records
/// (<c>src/TCGEngine.Core/PlayerView.cs:10-90</c>): <c>DefaultPlayerViewBuilder</c> is one producer of it,
/// not its owner, and <c>IPlayerViewBuilder</c> (<c>PlayerView.cs:262</c>) exists so the producer can be
/// somebody else. The protocol carries whatever the authoritative side built
/// (<c>src/TCGEngine.Protocol/Protocol.cs:845-853</c>) and the client stores it verbatim
/// (the client's <c>ClientModel</c>). For an XMage table the authoritative
/// side is the XMage server, so this class is a second producer of the same records. It never runs a rule
/// and never decides anything: it moves fields.
/// </para>
/// <para>
/// <b>Every value on the way out is XMage's.</b> A name, a type line, a power, a set code, a rules text, a
/// tapped flag, a counter, an offered action: each comes from <see cref="XmageCard"/> or
/// <see cref="XmagePlayerView"/>, and where XMage has nothing this projection leaves the protocol's default
/// rather than writing something plausible. That is the plan's acceptance line
/// (<c>execplan/xmage-bridge.md</c>: nothing a player sees may be a state the bridge made up).
/// </para>
/// <para>
/// <b>Hidden information stays hidden the way the own server hides it.</b> A library is a count and not a
/// list of ids - <c>PlayerView.cs:339-347</c> withholds the same thing for the same reason, that real ids
/// would let a viewer follow cards through draws and shuffles. XMage's view carries no library contents at
/// all, so there is nothing here to withhold; an opponent's hand arrives as <c>handCount</c> plus, and only
/// when XMage decided this player may see it, an entry in <c>opponentHands</c>/<c>watchedHands</c>
/// (<c>Mage.Common/src/main/java/mage/view/GameView.java:50-78</c>).
/// </para>
/// </remarks>
public sealed partial class XmageGameProjection
{
    private readonly Guid _gameId;
    private readonly Dictionary<Guid, PlayerId> _seats = new();
    private readonly Dictionary<Guid, CardInstanceId> _objects = new();
    private readonly Dictionary<CardInstanceId, Guid> _byObject = new();

    /// <summary>Piles whose XMage heading this protocol has no zone kind for, in the order they appeared.</summary>
    private readonly Dictionary<string, ZoneId> _labelledPiles = new(StringComparer.Ordinal);

    private long _nextObject;

    public XmageGameProjection(Guid gameId) => _gameId = gameId;

    /// <summary>The game this projection belongs to - the id every answer is addressed to.</summary>
    public Guid GameId => _gameId;

    /// <summary>This connection's seat in XMage's sense, or null for a push addressed to a watcher.</summary>
    public Guid? MyPlayerId { get; private set; }

    /// <summary>The seat the view is built for; <see cref="PlayerId.None"/> for a watcher or before the first view.</summary>
    public PlayerId Viewer { get; private set; } = PlayerId.None;

    /// <summary>Whether this side watches rather than plays (XMage sends <c>myPlayerId = null</c> to a watcher).</summary>
    public bool IsWatcher => MyPlayerId is null;

    /// <summary>
    /// Indexes the seats in the order XMage sent them and remembers which one this side is.
    /// </summary>
    /// <remarks>
    /// <see cref="PlayerId"/> is a seat number (<c>src/TCGEngine.Core/Ids.cs:4</c>) and XMage's order in
    /// <c>GameView.players</c> is the seat order its own clients draw. Re-deriving the numbers per push
    /// would move a player between two views, so a pairing, once made, is never revisited.
    /// </remarks>
    public void IndexSeats(XmageGameView view)
    {
        foreach (var seat in view.Players)
            if (!_seats.ContainsKey(seat.Id)) _seats[seat.Id] = new PlayerId(_seats.Count);

        MyPlayerId = view.MyPlayerId;
        Viewer = view.MyPlayerId is { } mine && _seats.TryGetValue(mine, out var number) ? number : PlayerId.None;
    }

    /// <summary>The protocol id of one XMage object, allocated on first sight and stable for the game.</summary>
    /// <remarks>
    /// <b>A per-game UUID is exactly the id this needs.</b> <c>mage.view.CardView.getId()</c> is one UUID
    /// per object for the life of the game, so it survives every push and separates two Mountains - which
    /// is what <see cref="CardInstanceId"/> is for (<c>Ids.cs:13-21</c>). The protocol's id is a positive
    /// <see cref="long"/>, so the bridge keeps a per-game pairing rather than hashing the UUID into a
    /// number and hoping.
    /// </remarks>
    public CardInstanceId IdOf(Guid xmageId)
    {
        if (_objects.TryGetValue(xmageId, out var known)) return known;
        var allocated = new CardInstanceId(++_nextObject);
        _objects[xmageId] = allocated;
        _byObject[allocated] = xmageId;
        return allocated;
    }

    /// <summary>The XMage object behind a protocol id, false for one this projection never allocated.</summary>
    public bool TryGuid(CardInstanceId id, out Guid xmageId) => _byObject.TryGetValue(id, out xmageId);

    /// <summary>The seat an XMage player id names, or <see cref="PlayerId.None"/> for a player never seated.</summary>
    public PlayerId Seat(Guid playerId) => _seats.TryGetValue(playerId, out var seat) ? seat : PlayerId.None;

    /// <summary>The XMage player behind a protocol seat, null for a seat this projection never saw.</summary>
    public Guid? GuidOf(PlayerId seat)
    {
        foreach (var entry in _seats)
            if (entry.Value == seat) return entry.Key;

        return null;
    }

    /// <summary>
    /// The seat a *name* names, for the fields XMage sends as text only.
    /// </summary>
    /// <remarks>
    /// A card view carries <c>controllerName</c>/<c>ownerName</c> and the game view
    /// <c>priorityPlayerName</c>/<c>activePlayerName</c> - names, not ids
    /// (<c>Mage.Common/src/main/java/mage/view/CardView.java</c>, <c>GameView.java:50-78</c>). Matching the
    /// exact string is the only reading available, and an unknown name yields <see cref="PlayerId.None"/>,
    /// which reads as "no controller" on screen, rather than a guess at one.
    /// </remarks>
    public PlayerId SeatByName(string name, XmageGameView view)
    {
        foreach (var seat in view.Players)
            if (string.Equals(seat.Name, name, StringComparison.Ordinal)) return Seat(seat.Id);

        return PlayerId.None;
    }

    /// <summary>
    /// Builds this side's view of the table.
    /// </summary>
    /// <param name="view">The table as of this push.</param>
    /// <param name="decisions">The question this side is being asked, already translated when it is mapped.</param>
    /// <param name="log">XMage's own lines about this table, oldest first.</param>
    /// <param name="promptPending">Whether a dialog is open even when it could not be translated. The view
    /// then says "somebody has to decide" instead of looking idle while the bridge waits on a prompt it
    /// cannot show - which is the difference between a stalled player who knows and one who does not.</param>
    /// <param name="result">The game's result, when XMage has sent one.</param>
    /// <param name="window">What XMage lets this seat start by itself right now; the view offers actions only for an
    /// open window. A pass sent into any other question is a boolean XMage reads as "nothing chosen" and asks again.</param>
    /// <param name="dialog">The open question: for the cards of its own window that lie nowhere on the table (a
    /// library being searched), which the client can then show and not only name, and for the cost of a payment.</param>
    /// <param name="logOffset">How many lines were said before the first one in <paramref name="log"/>.</param>
    public PlayerView Project(XmageGameView view, IReadOnlyList<DecisionView> decisions,
        IReadOnlyList<string> log, bool promptPending = false, MatchOutcome? result = null,
        XmageWindow window = XmageWindow.Priority, XmagePrompt? dialog = null, long logOffset = 0)
    {
        IndexSeats(view);
        var inspections = new List<CardInspectionView>();
        var zones = new List<ZoneView>();
        var known = new List<CardView>();

        // ---- the stack first: its objects are on the table too, and a spell must not be projected twice.
        var stackRefs = new List<CardRefView>();
        var stack = new List<StackView>();
        // XMage iterates its stack from the top (SpellStack is an ArrayDeque it pushes to); the protocol counts from the
        // bottom, as the own rules module builds it and the client's stack panel reads it.
        foreach (var card in view.Stack.Reverse())
        {
            var id = IdOf(card.Id);
            stackRefs.Add(Reference(card, view));
            stack.Add(new StackView(
                new StackItemId(id.Value),
                StackDescription(card),
                StackController(card, view, announcing: dialog is not null && window != XmageWindow.Priority && ReferenceEquals(card, view.Stack[0])),
                card.Targets.Select(target => KnownCard(target, view))
                    .Where(other => other is not null)
                    .Select(other => Reference(other!, view))
                    .ToList()));
        }

        zones.Add(new ZoneView(ZoneId.Stack, stackRefs, stackRefs.Count));

        // ---- one set of piles per seat.
        foreach (var seat in view.Players)
        {
            var player = Seat(seat.Id);
            var mine = seat.Id == view.MyPlayerId;

            zones.Add(new ZoneView(ZoneId.Of(ZoneKind.Library, player), Array.Empty<CardRefView>(), seat.LibraryCount));

            var hand = new List<CardRefView>();
            if (mine)
            {
                foreach (var card in view.Hand)
                {
                    hand.Add(Reference(card, view));
                    known.Add(Detail(card, view));
                }
            }
            else
            {
                foreach (var shown in ShownHands(view, seat.Id)) hand.Add(Reference(shown, view));
            }

            zones.Add(new ZoneView(ZoneId.Of(ZoneKind.Hand, player), hand, seat.HandCount));
            zones.Add(Pile(ZoneKind.Battlefield, player, seat.Battlefield, view, known));
            zones.Add(Pile(ZoneKind.Graveyard, player, seat.Graveyard, view, known));
            zones.Add(Pile(ZoneKind.Exile, player, seat.Exile, view, known));

            // XMage's `commandList` holds a seat's emblems, commanders, companions and dungeons. `myHelperEmblems`,
            // which arrives beside it, is not a pile of the game: every player of every game gets the same three
            // there - a source for rad counters ("This is not a real emblem") and two carriers of on-screen hints
            // (GameImpl.initGameDefaultHelperEmblems) - and as a zone they read "Command zone 3" in a game that has
            // no command zone. They stay known to the view for lookups (XmageGameView.FindCard).
            var command = seat.CommandZone.ToList();
            command.AddRange(seat.HelperCards.Where(helper => command.All(other => other.Id != helper.Id)));
            zones.Add(Pile(ZoneKind.CommandZone, player, command, view, known));
            zones.Add(Pile(ZoneKind.SideDeck, player, seat.Sideboard, view, known));

            // A revealed top-of-library card has exactly one honest channel: the protocol's authorized
            // printed identity, for inspection only, never current characteristics
            // (PlayerView.cs:153-165, and the client reads it for the library preview
            // - Scripts/Presentation/MatchScreen.Preview.cs:36).
            if (seat.TopCard is { } top)
            {
                inspections.Add(Inspection(top, player));
            }
        }

        // ---- the piles XMage names itself (exiles, revealed, lookedAt, companion).
        foreach (var zone in view.Zones.Where(pile => pile.Cards.Count > 0))
        {
            var references = new List<CardRefView>();
            foreach (var card in zone.Cards)
            {
                references.Add(Reference(card, view));
                known.Add(Detail(card, view));
            }

            zones.Add(new ZoneView(PileOf(zone.Label), references, references.Count));
        }

        if (dialog is not null)
        {
            var onTable = known.Select(card => card.Id).Concat(inspections.Select(card => card.Id)).ToHashSet();
            foreach (var card in dialog.Cards.Concat(dialog.SecondCards))
                if (!card.FaceDown && card.Name.Length > 0 && onTable.Add(IdOf(card.Id))) inspections.Add(Inspection(card, Viewer));
        }

        var (phase, step) = PhaseOf(view, window, decisions.Count > 0 || promptPending);
        return new PlayerView
        {
            Viewer = Viewer,
            // XMage counts zero until the first turn begins; the opening hands belong to turn one here.
            TurnNumber = Math.Max(1, view.Turn),
            Phase = phase,
            PhaseStep = step,
            ActivePlayer = view.ActivePlayerId is { } active ? Seat(active) : SeatByName(view.ActivePlayerName, view),
            PriorityPlayer = SeatByName(view.PriorityHolderName, view),
            RequiredActionPlayer = promptPending && !IsWatcher ? Viewer : null,
            Players = view.Players.Select(seat => Entry(seat, mine: seat.Id == view.MyPlayerId)).ToList(),
            Opponents = view.Players.Where(seat => seat.Id != view.MyPlayerId && !seat.HasLeft)
                .Select(seat => Seat(seat.Id)).ToList(),
            Zones = zones,
            Stack = stack,
            AllKnownCards = known,
            InspectableCards = inspections,
            PendingDecisions = decisions,
            LegalActions = Offers(view, window, dialog),
            Outcome = result,
            Log = log,
            LogOffset = logOffset,
            // XMage's PlayerView carries no starting-life field, so the protocol's own life default stands
            // and is named as a default (PlayerView.cs:93-99) rather than this bridge claiming 20 or 40.
            Score = ScoreView.Default,
        };
    }

    /// <summary>One whole <see cref="ViewMessage"/> about this game, including the clock and the seats.</summary>
    public ViewMessage View(string lobbyId, XmageGameView? view, IReadOnlyList<DecisionView> decisions,
        IReadOnlyList<string> log, long presenceRevision, bool promptPending, MatchOutcome? result = null,
        XmageWindow window = XmageWindow.Priority, XmagePrompt? dialog = null, long logOffset = 0)
    {
        if (view is null)
            return new ViewMessage { LobbyId = lobbyId, TurnSecondsLeft = -1 };

        IndexSeats(view);
        var mySeat = view.MySeat;
        var projected = Project(view, decisions, log, promptPending, result, window, dialog, logOffset);
        // The client's undo control is driven by this state (ClientModel.UndoMoeglich). XMage's
        // GameView states whether the table allows rollback; its turn number is the only honest
        // "there is a previous turn" gate the bridge has. The request itself still asks XMage.
        var rollback = !IsWatcher && view.RollbackAllowed
            ? new RollbackStateMessage
            {
                LobbyId = lobbyId,
                Enabled = true,
                AvailablePoints = view.Turn > 1 ? 1 : 0,
            }
            : null;
        return new ViewMessage
        {
            LobbyId = lobbyId,
            View = projected,
            Rollback = rollback,
            // The countdown is the reader's own number (Protocol.cs:856-869): XMage sends it per seat as
            // `priorityTimeLeftSecs`, and a table without a clock sends int.MaxValue, which the reader
            // already turns into null (XmageGame.cs:796-801) and -1 here means "no limit", never 0.
            TurnSecondsLeft = mySeat?.ClockSeconds ?? -1,
            TurnLimitSeconds = view.PrioritySeconds,
            TurnClockEligible = mySeat?.TimerActive == true,
            Presence = Presence(view, decisions.Count > 0 || promptPending, presenceRevision),
        };
    }

    /// <summary>
    /// Who is at the table, as far as XMage's view says.
    /// </summary>
    /// <remarks>
    /// <c>Connected</c> is XMage's <c>hasLeft</c> read from the other side
    /// (<c>Mage.Common/src/main/java/mage/view/PlayerView.java:38,244</c>): the protocol's field means
    /// "reachable" (<c>src/TCGEngine.Protocol/Protocol.Presence.cs:15</c>) and a seat XMage reports as left
    /// is the closest fact it sends. <c>WaitingForReconnect</c> stays false because no field of a
    /// <c>GameView</c> says the game is holding for anybody - that would be the bridge's claim, not the
    /// server's.
    /// </remarks>
    public MatchPresenceView Presence(XmageGameView view, bool choiceRequired, long revision)
        => new()
        {
            Revision = revision,
            Players = view.Players.Select(seat => new PlayerPresenceView(
                Seat(seat.Id).Value,
                !seat.HasLeft,
                !seat.Human,
                seat.HasLeft ? 0 : null)).ToList(),
            WaitingForReconnect = false,
            ChoiceRequired = choiceRequired,
            // A game dialog is fired at one user (GameSessionPlayer.ask, Mage.Server/src/main/java/mage/
            // server/game/GameSessionPlayer.java:56-60), so a prompt that reached this socket is this
            // socket's to answer.
            CanChoose = choiceRequired && !IsWatcher,
        };

    // ------------------------------------------------------------------ the pieces

    /// <summary>The printed identity of a card this side may read although it lies in no open pile, as a library card.</summary>
    private CardInspectionView Inspection(XmageCard card, PlayerId owner)
        => new(
            IdOf(card.Id),
            ZoneId.Of(ZoneKind.Library, owner),
            Display(card),
            XmageText.Rules(card.Rules),
            TypeLine(card),
            Stat(card.Power),
            Stat(card.Toughness),
            card.SetCode,
            card.CardNumber)
        {
            PrintedManaCost = card.ManaCost.Length > 0 ? card.ManaCost : null,
        };

    private CardRefView Reference(XmageCard card, XmageGameView view)
        => new(IdOf(card.Id), Display(card), !card.FaceDown, card.Tapped, view.IsAttacking(card.Id),
            view.Combat.Any(group => group.Blocked
                && group.Blockers.Any(other => other.Id == card.Id)));

    /// <summary>A target of a stack object, resolved through the objects this view names.</summary>
    private XmageCard? KnownCard(Guid id, XmageGameView view) => view.FindCard(id);

    private ZoneView Pile(ZoneKind kind, PlayerId owner, IReadOnlyList<XmageCard> cards, XmageGameView view,
        List<CardView> known)
    {
        var id = new ZoneId(kind, owner.IsValid ? owner : null);
        var references = new List<CardRefView>();
        foreach (var card in cards)
        {
            references.Add(Reference(card, view));
            known.Add(Detail(card, view));
        }

        return new ZoneView(id, references, references.Count);
    }

    /// <summary>
    /// Whose spell or ability this is.
    /// </summary>
    /// <remarks>
    /// XMage's stack views carry no controller (<c>GameView</c> builds them from <c>CardView</c>, and only a
    /// <c>PermanentView</c> has the name). An ability of a permanent belongs to whoever controls that permanent; a
    /// spell belongs to whom XMage's own game log named: "ta1 casts Shock". That line comes once the spell is paid for:
    /// while it is not, the newest entry is the one this side is being asked about. What nothing says stays unknown, and
    /// the first reading of an entry is kept while it is on the stack, so a second Shock does not rename the first.
    /// </remarks>
    private PlayerId StackController(XmageCard card, XmageGameView view, bool announcing)
    {
        var named = SeatByName(card.ControllerName, view);
        if (named.IsValid) return named;
        if (_stackControllers.TryGetValue(card.Id, out var before)) return before;
        var source = view.Players.SelectMany(seat => seat.Battlefield)
            .FirstOrDefault(permanent => permanent.Id == card.SourceCardId || permanent.Id == card.Id);
        // An ability is announced by nobody: the line of a spell with its source's name is about that spell.
        var name = card.SourceName.Length > 0 && card.Name != AbilityName ? card.SourceName : card.Name;
        PlayerId controller;
        if (source is not null) controller = SeatByName(source.ControllerName, view);
        else if (announcing && Viewer.IsValid)
        {
            controller = Viewer;
            _casting = (view.MySeat?.Name ?? string.Empty, name);
        }
        // One line names one cast, so it is used up: the next spell of that name has a line of its own.
        else controller = _announcers.Remove(name, out var player) ? SeatByName(player, view) : PlayerId.None;

        if (controller.IsValid) _stackControllers[card.Id] = controller;
        return controller;
    }

    /// <summary>Remembers who announced a card, from a marked line of XMage's game log.</summary>
    public void Announced(string line)
    {
        if (Announcement.Match(line) is not { Success: true } said) return;
        var player = System.Net.WebUtility.HtmlDecode(said.Groups["player"].Value);
        var card = System.Net.WebUtility.HtmlDecode(said.Groups["card"].Value);
        // The spell this side was asked about is known already; its line is about no other.
        if (_casting == (player, card)) _casting = null;
        else _announcers[card] = player;
    }

    private readonly Dictionary<Guid, PlayerId> _stackControllers = new();
    private readonly Dictionary<string, string> _announcers = new(StringComparer.Ordinal);
    private (string Player, string Card)? _casting;

    /// <summary>"&lt;font&gt;Player&lt;/font&gt; casts &lt;font object_id='...'&gt;Card&lt;/font&gt;" (<c>Spell.getActivatedMessage</c>, <c>GameLog</c>).</summary>
    private static readonly System.Text.RegularExpressions.Regex Announcement = new(
        @"<font[^>]*>(?<player>[^<]+)</font> casts [^<]*<font[^>]*object_id=[^>]*>(?<card>[^<]+)</font>",
        System.Text.RegularExpressions.RegexOptions.CultureInvariant);

    /// <summary>What XMage calls this object, in the words it would show.</summary>
    private static string Display(XmageCard card)
        => card.DisplayName.Length > 0 ? card.DisplayName : card.Name;

    /// <summary>The name XMage gives every ability on the stack (<c>StackAbilityView</c>).</summary>
    private const string AbilityName = "Ability";

    /// <summary>The stack line: the spell or ability, and the object XMage says it came from.</summary>
    /// <remarks>
    /// A <c>mage.view.AbilityView</c> is the only card view with a <c>sourceName</c>
    /// (<c>src/TCGEngine.XMage/XmageGame.cs:458-462</c>, from
    /// <c>Mage.Common/src/main/java/mage/view/AbilityView.java</c>), and it is the one thing that makes a
    /// stack readable: "Exploit" alone says nothing, "Exploit (Goblin Guide)" does.
    /// </remarks>
    private static string StackDescription(XmageCard card)
    {
        var name = Display(card);
        if (name == AbilityName && card.SourceName.Length > 0) return $"Ability of {card.SourceName}";
        return card.SourceName.Length > 0 && !string.Equals(card.SourceName, name, StringComparison.Ordinal)
            ? $"{name} ({card.SourceName})"
            : name;
    }

    /// <summary>
    /// One seat as this protocol's HUD entry.
    /// </summary>
    /// <remarks>
    /// <b>The mana pool keeps this protocol's Magic keys.</b> XMage's <c>mage.view.ManaPoolView</c> is six
    /// counters, and the keys <c>mana:White</c> … <c>mana:Colorless</c> are what this repository's Magic
    /// naming already uses (<c>src/TCGEngine.Games.Magic/MagicVocabulary.cs:25-28</c>) and what the client's
    /// mana panel is built from
    /// (the client's <c>DuelPlayerHud.ManaPool</c>). It travels as the
    /// viewer's private pool exactly as the own server sends it (<c>PlayerView.cs:445-454</c>), so an
    /// opponent's pool never reaches this client.
    /// </remarks>
    private PlayerViewEntry Entry(XmagePlayerView seat, bool mine)
    {
        var pool = seat.ManaPool;
        var colours = new (string Key, int Amount)[]
        {
            ("mana:White", pool.White), ("mana:Blue", pool.Blue), ("mana:Black", pool.Black),
            ("mana:Red", pool.Red), ("mana:Green", pool.Green), ("mana:Colorless", pool.Colorless),
        };

        // What a seat carries besides life: its counters, by XMage's own names (poison included, because
        // XMage has no poison field - XmageGame.cs:263-268), and its designations. Both go into the public
        // resource dictionary, which the seat panel renders as "name value" pairs
        // (Scripts/Presentation/PlayerHudPresentation.cs:67-88).
        var resources = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        foreach (var counter in seat.Counters)
        {
            if (counter.Name.Length == 0) continue;
            resources[XmageText.Word(counter.Name).Replace(' ', '-').ToLowerInvariant()] = counter.Count;
        }

        // The monarch and initiative plaques the client already draws
        // (Scripts/Presentation/PlayerMonuments.cs:23) read these two keys. XMage's seat says both as a
        // boolean, so the key is this protocol's word for a fact the server stated.
        if (seat.Monarch) resources["magic.designation.monarch"] = 1;
        if (seat.Initiative) resources["magic.designation.initiative"] = 1;
        foreach (var designation in seat.Designations)
        {
            if (designation.Length == 0) continue;
            resources["magic.designation." + designation.ToLowerInvariant().Replace(' ', '-')] = 1;
        }

        return new PlayerViewEntry(
            Seat(seat.Id),
            seat.Name,
            seat.Life,
            seat.HandCount,
            resources,
            seat.HasLeft,
            seat.HasLeft ? "XMage reports this player has left the game." : null,
            seat.Life,
            ScoreIsPublic: true,
            PrivatePools: mine
                ? colours.Where(colour => colour.Amount != 0).ToList()
                : Array.Empty<(string, int)>());
    }

    /// <summary>
    /// One card's detail, from XMage's fields only.
    /// </summary>
    /// <remarks>
    /// <b>Where the printed identity comes from.</b> The artwork a client shows is keyed by the view's own
    /// <c>Name</c>/<c>SetCode</c>/<c>CollectorNumber</c>
    /// (the client's <c>CardFace.Artwork</c>), and XMage sends those
    /// three as <c>name</c>, <c>expansionSetCode</c> and <c>cardNumber</c>. A card this repository's
    /// catalogue never heard of therefore still shows its name, type line, rules text and numbers - the
    /// client's text face (<c>CardFace.cs:62-78</c>) - with "NO IMAGE" where the art would be. Nothing is
    /// dropped, nothing is substituted, and no card of XMage's ~25 000 is unrenderable.
    /// </remarks>
    private CardView Detail(XmageCard card, XmageGameView view)
    {
        var group = view.Combat.FirstOrDefault(entry =>
            entry.Attackers.Any(attacker => attacker.Id == card.Id) || entry.Blockers.Any(other => other.Id == card.Id));
        var attacking = group is not null && view.IsAttacking(card.Id);
        var controller = SeatByName(card.ControllerName, view);
        var counters = card.Counters.Select(counter => (counter.Name, counter.Count)).ToList();

        // Loyalty and defense are counters by the rules (CR 122.2 speaks of loyalty counters on a
        // planeswalker), and XMage sends them as their own text fields on a permanent rather than inside
        // `counters`. As counters they reach the card face, which prints a counter summary
        // (CardFace.cs:119-123).
        AddNamedCounter(counters, "loyalty", card.Loyalty);
        AddNamedCounter(counters, "defense", card.Defense);

        return new CardView(
            IdOf(card.Id),
            card.Name,
            XmageText.Rules(card.Rules),
            TypeLine(card),
            // XMage's card view carries no keyword list; those words are inside the rules text it sent, and
            // the client reads them from there. An empty list is the honest answer, not an omission.
            Array.Empty<string>(),
            counters,
            Stat(card.Power),
            Stat(card.Toughness),
            card.Damage,
            card.Tapped,
            attacking ? (controller.IsValid ? controller : null) : null,
            group is null ? Array.Empty<CardInstanceId>()
                : group.Blockers.Select(other => IdOf(other.Id)).ToList(),
            controller.IsValid ? controller : null,
            card.Token || string.Equals(card.ObjectType, "TOKEN", StringComparison.Ordinal),
            Array.Empty<string>())
        {
            SetCode = card.SetCode,
            CollectorNumber = card.CardNumber,
            DefendingPlayer = attacking
                ? group!.DefenderId is { } defender ? Seat(defender) : SeatByName(group.DefenderName, view)
                : null,
            AttachedTo = card.AttachedTo is { } host ? IdOf(host) : null,
            PrintedManaCost = card.ManaCost.Length > 0 ? card.ManaCost : null,
        };
    }

    private static void AddNamedCounter(List<(string Name, int Count)> counters, string name, string text)
    {
        if (text.Length == 0 || counters.Any(counter => counter.Name == name)) return;
        var value = Stat(text);
        if (value > 0) counters.Add((name, value));
    }

    /// <summary>Supertype, type and subtype, in XMage's order.</summary>
    private static IReadOnlyList<string> TypeLine(XmageCard card)
        => card.SuperTypes.Concat(card.CardTypes).Concat(card.SubTypes)
            .Select(XmageText.Word)
            .Where(word => word.Length > 0)
            .ToList();

    /// <summary>
    /// A number out of XMage's text.
    /// </summary>
    /// <remarks>
    /// XMage sends power, toughness, loyalty and defense as strings because they can hold what a number
    /// cannot: <c>*</c> for a characteristic-defining value. The protocol's field is an <see cref="int"/>
    /// (<c>src/TCGEngine.Core/PlayerView.cs:187-188</c>) and there is no honest way to put <c>*</c> in it, so
    /// such a value reads as 0 while the card's own rules text, which XMage wrote, says what it really is.
    /// Stated as a limit of this projection rather than hidden inside it.
    /// </remarks>
    private static int Stat(string? text)
        => int.TryParse(text, System.Globalization.NumberStyles.Integer,
            System.Globalization.CultureInfo.InvariantCulture, out var value) ? value : 0;

    /// <summary>The hands of another player that XMage showed this one, keyed by that player's id.</summary>
    private static IEnumerable<XmageCard> ShownHands(XmageGameView view, Guid playerId)
    {
        foreach (var hand in view.OpponentHands.Concat(view.WatchedHands))
        {
            // `opponentHands` and `watchedHands` are maps keyed by the player's UUID
            // (`Mage.Common/src/main/java/mage/view/GameView.java:77-78`), so the label the reader kept is
            // that id as text.
            if (Guid.TryParse(hand.Label, out var owner) && owner == playerId)
                foreach (var card in hand.Cards) yield return card;
        }
    }

    /// <summary>
    /// The zone kind for a pile XMage names itself.
    /// </summary>
    /// <remarks>
    /// <b>The heading is XMage's and the protocol has no field for it.</b> <c>GameView</c> sends
    /// <c>exiles</c> as <c>ExileView</c> - a named pile - plus <c>revealed</c>, <c>lookedAt</c> and
    /// <c>companion</c>. <c>ZoneKind</c> is a fixed enum
    /// (<c>src/TCGEngine.Core/Cards.cs:6-35</c>) that this stage may not extend, so the nearest kind is
    /// chosen and XMage's heading is lost in the client's pile inspector, which labels by kind
    /// (the client's <c>MatchScreen</c>). The cards are never
    /// dropped, and that is the part that would hide a game state.
    /// <list type="table">
    ///   <item><c>exile…</c> → <see cref="ZoneKind.Exile"/></item>
    ///   <item><c>companion</c> → <see cref="ZoneKind.CommandZone"/>: CR 729.1 puts a companion in the
    ///   command zone, so that row is a rule and not a convenience</item>
    ///   <item>anything else → <see cref="ZoneKind.OutsideTheGame"/>, one slot per heading, so two different
    ///   piles never merge into one</item>
    /// </list>
    /// </remarks>
    private static ZoneKind PileKind(string label)
    {
        if (label.Contains("exile", StringComparison.OrdinalIgnoreCase)) return ZoneKind.Exile;
        if (label.Contains("companion", StringComparison.OrdinalIgnoreCase)) return ZoneKind.CommandZone;
        return ZoneKind.OutsideTheGame;
    }

    private ZoneId PileOf(string label)
    {
        if (_labelledPiles.TryGetValue(label, out var known)) return known;
        var kind = PileKind(label);
        var slot = kind == ZoneKind.OutsideTheGame
            ? _labelledPiles.Values.Count(entry => entry.Kind == ZoneKind.OutsideTheGame) + 1
            : 0;
        var allocated = new ZoneId(kind, null, slot);
        _labelledPiles[label] = allocated;
        return allocated;
    }

    /// <summary>
    /// What XMage says this player may act on, as this protocol's offered actions.
    /// </summary>
    /// <remarks>
    /// <para>
    /// <b>Where the two interaction models meet.</b> XMage's <c>canPlayObjects</c> map is the server's own
    /// answer to "what may this player do right now", keyed by object with the ability's text per entry
    /// (<c>Mage/src/main/java/mage/players/PlayableObjectsList.java:19</c>); this protocol's
    /// <see cref="LegalAction"/> is the same answer in the client's shape
    /// (<c>src/TCGEngine.Core/Actions.cs:435</c>). Nothing is derived - the offer list is copied, with
    /// XMage's own description as the label the player reads.
    /// </para>
    /// <para>
    /// <b>And an offer is answered by naming the object.</b> <c>HumanPlayer.priority</c> waits for a response
    /// and reads a UUID answer as "use this object"
    /// (<c>Mage.Server.Plugins/Mage.Player.Human/src/mage/player/human/HumanPlayer.java:1450-1498</c>:
    /// <c>game.getObject(responseId)</c> → <c>getPlayableActivatedAbilities</c> → <c>activateAbility</c>), a
    /// boolean as a pass (<c>:1437-1443</c>) and the string <c>special</c> as the special action
    /// (<c>:1446-1448</c>). <see cref="XmageGameCalls"/> turns these offers back into those calls.
    /// </para>
    /// <para>
    /// <b>The own server's words where they mean the same.</b> A land drop and a plain cast travel as the
    /// <see cref="PlayCardAction"/> the client's hand is built around, everything else as an
    /// <see cref="ActivateAbilityAction"/>. A mana ability that only taps for fixed mana carries its symbols and its
    /// gain, as the own rules module's offers do, so a land lights up and pays the way it does there.
    /// </para>
    /// <para>
    /// <b>Only in an open window</b> (<see cref="XmageWindow"/>). A payment takes mana abilities and nothing else:
    /// XMage's map still lists every castable card then, and naming one of those pays nothing.
    /// </para>
    /// </remarks>
    private IReadOnlyList<LegalAction> Offers(XmageGameView view, XmageWindow window, XmagePrompt? dialog)
    {
        var offers = new List<LegalAction>();
        if (IsWatcher) return offers;
        if (window == XmageWindow.None) return SkipOffers(view, window, dialog, offers);

        var selectables = view.SelectableObjects().ToList();
        // XMage lists an ability of a split or double-faced card under the half and under the whole card; only the
        // whole card is on the table, and the half would read as a second, nameless offer of the same thing.
        var described = selectables.Where(selectable => selectable.Card is not null)
            .SelectMany(selectable => selectable.Playable.Abilities.Select(ability => ability.Id)).ToHashSet();
        foreach (var selectable in selectables)
        {
            var name = selectable.Card is { } card ? Display(card) : string.Empty;
            var plays = selectable.Playable.Abilities.Count(IsPlay);
            foreach (var ability in selectable.Playable.Abilities)
            {
                if (selectable.Card is null && described.Contains(ability.Id)) continue;
                var words = Words(ability, selectable.Card, name);
                if (window == XmageWindow.Payment && !MakesMana(ability, words)) continue;

                // The ability's own UUID rides on the action that names it (ActivateAbilityAction.AbilityId
                // is a string, src/TCGEngine.Core/Actions.cs:121), because that UUID is the answer when XMage
                // asks which of several abilities the player meant. It is XMage's id, so nothing here is
                // invented and nothing has to be guessed back out of a label. A card played has room for it only
                // when there is something to tell apart: two ways to play one card are two modes of it.
                GameAction action = IsPlay(ability)
                    ? new PlayCardAction
                    {
                        Player = Viewer,
                        Card = IdOf(selectable.Id),
                        ChosenModes = plays > 1 ? new[] { ability.Id.ToString("N") } : Array.Empty<string>(),
                    }
                    : new ActivateAbilityAction
                    {
                        Player = Viewer,
                        Card = IdOf(selectable.Id),
                        AbilityId = ability.Id.ToString("N"),
                    };
                var label = IsPlay(ability) && name.Length > 0 && (words == "Cast " + name || words == "Play " + name)
                    ? "Play " + name
                    : words;
                var mana = action is ActivateAbilityAction ? FixedMana(words) : null;
                offers.Add(new LegalAction(action, label, name.Length > 0 ? name : null)
                {
                    DisplaySymbol = mana?.Symbols,
                    ResourceGain = mana?.OnlyTaps == true ? Gain(mana.Value.Symbols) : null,
                });
            }
        }

        if (window == XmageWindow.Payment && dialog is not null)
            offers = XmagePayment.Useful(XmageText.Plain(dialog.Message), offers).ToList();

        if (window == XmageWindow.Priority)
            offers.Add(new LegalAction(new PassPriorityAction { Player = Viewer }, "Pass"));

        if (view.Special)
            offers.Add(new LegalAction(
                new TakeSpecialAction { Player = Viewer, PermissionId = XmageGameCalls.SpecialAction },
                "Special action"));

        return SkipOffers(view, window, dialog, offers);
    }

    /// <summary>
    /// The mana source to use next for a payment nobody wants to make by hand, or null when that takes the player.
    /// </summary>
    public LegalAction? AutomaticPayment(XmageGameView view, XmagePrompt prompt)
        => IsWatcher ? null : XmagePayment.Choose(XmageText.Plain(prompt.Message),
            Project(view, Array.Empty<DecisionView>(), Array.Empty<string>(), window: XmageWindow.Payment, dialog: prompt), careful: true);

    /// <summary>
    /// The XMage ability an action from <see cref="Offers"/> stands for, or null when it names none this view knows.
    /// </summary>
    /// <remarks>
    /// The answer to XMage's follow-up question. Naming an object with several usable abilities makes XMage ask
    /// which one (<c>HumanPlayer.activateAbility</c> → <c>GAME_CHOOSE_ABILITY</c>), although the player already
    /// chose it by pressing that ability's own button.
    /// </remarks>
    public Guid? AbilityOf(GameAction action, XmageGameView? view)
    {
        switch (action)
        {
            case ActivateAbilityAction use:
                return Guid.TryParse(use.AbilityId, out var used) ? used : null;
            case PlayCardAction { ChosenModes.Count: 1 } play:
                return Guid.TryParse(play.ChosenModes[0], out var mode) ? mode : null;
            case PlayCardAction play when view is not null && TryGuid(play.Card, out var card)
                && view.Playable.TryGetValue(card, out var playable):
                var plays = playable.Abilities.Where(IsPlay).ToList();
                return plays.Count == 1 ? plays[0].Id : null;
            default:
                return null;
        }
    }

    private static bool IsPlay(XmageAbility ability) => ability.Kind is XmageAbilityKind.PlayLand or XmageAbilityKind.Cast;

    /// <summary>
    /// What an ability says, whole and with the card's name in it.
    /// </summary>
    /// <remarks>
    /// <c>PlayableObjectStats.load</c> cuts an ability's text at fifty characters and leaves XMage's own
    /// <c>{this}</c> in it. The card's rules lines hold the same sentence complete, so a cut text is replaced by the
    /// line it begins; one that begins no line stays as the server sent it.
    /// </remarks>
    private static string Words(XmageAbility ability, XmageCard? card, string name)
    {
        var text = Named(XmageText.Plain(ability.Description), name);
        if (card is null || !text.EndsWith("...", StringComparison.Ordinal)) return text;
        var start = text[..^3];
        // A cut inside "{T}" or "{this}" leaves half a symbol no rules line begins with.
        if (start.LastIndexOf('{') is var open and >= 0 && start.IndexOf('}', open) < 0) start = start[..open];
        return start.Length == 0 ? text
            : card.Rules.Select(rule => Named(XmageText.Plain(rule), name))
                .FirstOrDefault(rule => rule.StartsWith(start, StringComparison.Ordinal)) ?? text;
    }

    private static string Named(string text, string name)
        => name.Length == 0 ? text
            : text.Replace("{this}", name, StringComparison.Ordinal).Replace("{source}", name, StringComparison.Ordinal);

    /// <summary>Whether an ability makes mana, which is what a payment takes: a basic land's tap, or a text that adds mana.</summary>
    private static bool MakesMana(XmageAbility ability, string words)
        => ability.Kind == XmageAbilityKind.BasicMana || (!IsPlay(ability) && AddsMana.IsMatch(words));

    private static readonly System.Text.RegularExpressions.Regex AddsMana = new(
        @"\b[Aa]dd (\{|[^.]*\bmana\b)", System.Text.RegularExpressions.RegexOptions.CultureInvariant);

    /// <summary>
    /// The symbols a mana ability produces, when its text fixes them, and whether tapping is all it costs.
    /// </summary>
    /// <remarks>
    /// <c>ActionSelection.FixedManaSymbols</c>
    /// (the client's <c>ActionSelection</c>) draws
    /// <c>DisplaySymbol</c> when it is a whole number of <c>{W}</c>-style triplets on an activation of an own
    /// battlefield permanent. Only a sentence that ends with the symbols qualifies ("{T}: Add {G}{G}."): a choice of
    /// colours, a condition or a second effect behind them would make the picture say more than the ability does.
    /// The gain is what the own rules module fills for a free tap only (<c>MagicRules.FixedResourceGain</c>), and the
    /// client's empty-combat pass reads it as "nothing but mana here".
    /// </remarks>
    private static (string Symbols, bool OnlyTaps)? FixedMana(string words)
    {
        var match = FixedManaText.Match(words);
        if (!match.Success) return null;
        return (match.Groups["mana"].Value, match.Groups["cost"].Value is "{T}" or "Tap");
    }

    private static readonly System.Text.RegularExpressions.Regex FixedManaText = new(
        @"^(?<cost>[^:]*): Add (?<mana>(\{[WUBRGC]\}){1,6})\.?$", System.Text.RegularExpressions.RegexOptions.CultureInvariant);

    private static IReadOnlyDictionary<string, int> Gain(string symbols)
        => symbols.Where(char.IsAsciiLetter).GroupBy(letter => letter switch
        {
            'W' => "mana:White", 'U' => "mana:Blue", 'B' => "mana:Black",
            'R' => "mana:Red", 'G' => "mana:Green", _ => "mana:Colorless",
        }).ToDictionary(colour => colour.Key, colour => colour.Count());

    /// <summary>
    /// XMage's step in the words the own Magic module uses for the same moment.
    /// </summary>
    /// <remarks>
    /// <para>
    /// The protocol's phase is a string (<c>PlayerView.cs:16-19</c>), and the client reads the own module's strings:
    /// its turn guide, the "your action" caption and the passing of empty combat steps all go by them
    /// (<c>PlayerHudPresentation.MagicGuide</c>, <c>MagicCombatAutoPass</c>). XMage's constants reached the screen as
    /// <c>PRECOMBAT_MAIN</c> instead.
    /// </para>
    /// <para>
    /// The own module tells the declaration in a combat step from the priority after it; XMage has one step for both.
    /// An open priority window is the later one, and so is a step whose creatures already stand while nobody asks this
    /// seat. A name XMage may add one day travels as it came.
    /// </para>
    /// </remarks>
    private static (string Phase, string? Step) PhaseOf(XmageGameView view, XmageWindow window, bool asked)
    {
        var after = window == XmageWindow.Priority;
        return view.Step switch
        {
            // Before the first untap step there is no step at all: the opening hands are being decided.
            null or "" => view.Phase is { Length: > 0 } phase ? (phase, null) : ("Untap", null),
            "UNTAP" => ("Untap", null),
            "UPKEEP" => ("Upkeep", null),
            "DRAW" => ("Draw", null),
            "PRECOMBAT_MAIN" => ("PrecombatMain", null),
            "BEGIN_COMBAT" => ("Combat", "BeginningOfCombatPriority"),
            // Nobody attacked: combat is over but for this window (CR 508.8 skips the blocks and the damage). XMage stops
            // here in every turn of every player; named as what it is, a window with nothing to do in it is passed by the
            // client's own setting for empty combat steps.
            "DECLARE_ATTACKERS" when after && view.Combat.All(group => group.Attackers.Count == 0) => ("Combat", "EndOfCombatPriority"),
            "DECLARE_ATTACKERS" => ("Combat", after || (!asked && view.Combat.Any(group => group.Attackers.Count > 0))
                ? "BeforeBlockersPriority" : "DeclareAttackers"),
            "DECLARE_BLOCKERS" => ("Combat", after || (!asked && view.Combat.Any(group => group.Blockers.Count > 0))
                ? "BeforeDamagePriority" : "DeclareBlockers"),
            "FIRST_COMBAT_DAMAGE" or "COMBAT_DAMAGE" => ("Combat", asked ? "AssignDamage" : "AfterDamagePriority"),
            "END_COMBAT" => ("Combat", "EndOfCombatPriority"),
            "POSTCOMBAT_MAIN" => ("PostcombatMain", null),
            "END_TURN" => ("End", null),
            "CLEANUP" => ("Cleanup", null),
            _ => (view.Phase ?? string.Empty, view.Step),
        };
    }
}
