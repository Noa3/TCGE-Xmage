namespace TCGEngine.XMage;

/// <summary>
/// The readers that turn what an XMage server pushes during a game into typed C#.
///
/// WHAT ARRIVES, AND WHERE THAT IS STATED. A game message comes in on a callback socket as a
/// <see cref="XmageCallback"/> whose <see cref="XmageCallback.Method"/> is a constant of
/// <c>mage.interfaces.callback.ClientCallbackMethod</c>
/// (<c>scratch/xmage-bridge/mage-src/Mage.Common/src/main/java/mage/interfaces/callback/ClientCallbackMethod.java:12-80</c>)
/// and whose payload is one of four classes: a <c>GameView</c> for <c>GAME_INIT</c> and
/// <c>GAME_UPDATE</c>, a <c>GameClientMessage</c> for every prompt and for <c>GAME_OVER</c>
/// (<c>Mage.Server/src/main/java/mage/server/game/GameSessionPlayer.java:56-135</c> is where the
/// server builds each one), an <c>AbilityPickerView</c> for <c>GAME_CHOOSE_ABILITY</c>
/// (<c>GameSessionPlayer.java:83-88</c>), or a <c>GameEndView</c> for <c>END_GAME_INFO</c>
/// (<c>GameSessionPlayer.java:137-142</c>). Everything a field is called, and the class it lives in,
/// is the Java source's naming — see <see cref="XmageGameClasses"/> for the descriptors and
/// <c>XmageJavaSourceContractTests</c> for the check that they still agree.
///
/// WHAT THIS DELIBERATELY DOES NOT DO. No interpretation of the game, no projection into
/// TCGEngine's own <c>PlayerView</c>, no deciding what a player meant. XMage's text fields are HTML
/// with its own markup (<c>&lt;br&gt;</c>, <c>&lt;hintstart/&gt;</c>, card-name windows) and are kept
/// here exactly as they arrived, because unescaping them is presentation and belongs to M3b. The one
/// thing this layer does decide is what it cannot read: an unmapped prompt kind or an unexpected
/// class raises <see cref="XmageProtocolException"/> instead of yielding an empty zone, since a
/// silently empty battlefield is how a bridge ends up lying to a player.
/// </summary>
public static class XmageGame
{
    /// <summary>The push that carries a plain view, with no message and no prompt.</summary>
    public static readonly IReadOnlySet<string> ViewMethods =
        new HashSet<string>(StringComparer.Ordinal) { "GAME_INIT", "GAME_UPDATE", "GAME_UPDATE_AND_INFORM", "GAME_INFORM_PERSONAL" };

    /// <summary>The push whose payload is a <c>GameEndView</c> rather than a view or a message.</summary>
    public const string EndGameInfoMethod = "END_GAME_INFO";

    /// <summary>The pushes that are prompts: a DIALOG in XMage's own classification, each answered by one call (<see cref="XmageChoices"/>).</summary>
    public static readonly IReadOnlyDictionary<string, XmagePromptKind> PromptMethods =
        new Dictionary<string, XmagePromptKind>(StringComparer.Ordinal)
        {
            // ClientCallbackMethod constants, in the order the Java enum lists them.
            ["GAME_ASK"] = XmagePromptKind.Ask,
            ["GAME_TARGET"] = XmagePromptKind.Target,
            ["GAME_SELECT"] = XmagePromptKind.Select,
            ["GAME_PLAY_MANA"] = XmagePromptKind.PlayMana,
            ["GAME_PLAY_XMANA"] = XmagePromptKind.PlayXMana,
            ["GAME_CHOOSE_ABILITY"] = XmagePromptKind.ChooseAbility,
            ["GAME_CHOOSE_PILE"] = XmagePromptKind.ChoosePile,
            ["GAME_CHOOSE_CHOICE"] = XmagePromptKind.ChooseChoice,
            ["GAME_GET_AMOUNT"] = XmagePromptKind.GetAmount,
            ["GAME_GET_MULTI_AMOUNT"] = XmagePromptKind.GetMultiAmount,
        };

    /// <summary>
    /// Every constant of <c>mage.interfaces.callback.ClientCallbackMethod</c>, in the order its source
    /// lists them (<c>scratch/xmage-bridge/mage-src/Mage.Common/src/main/java/mage/interfaces/callback/ClientCallbackMethod.java:12-80</c>).
    /// A push whose method is not in here comes from a server that has outgrown this build, and that is
    /// worth saying out loud: the alternative is reading it as "no change" and letting the table stall
    /// while the bridge looks healthy.
    /// </summary>
    public static readonly IReadOnlySet<string> KnownCallbackMethods =
        new HashSet<string>(StringComparer.Ordinal)
        {
            "CHATMESSAGE", "SHOW_USERMESSAGE", "SERVER_MESSAGE", "JOINED_TABLE", "START_TOURNAMENT",
            "TOURNAMENT_INIT", "TOURNAMENT_UPDATE", "TOURNAMENT_OVER", "START_DRAFT", "SIDEBOARD",
            "CONSTRUCT", "DRAFT_OVER", "DRAFT_INIT", "DRAFT_PICK", "DRAFT_UPDATE", "SHOW_TOURNAMENT",
            "WATCHGAME", "VIEW_LIMITED_DECK", "VIEW_SIDEBOARD", "USER_REQUEST_DIALOG",
            "GAME_REDRAW_GUI", "START_GAME", "GAME_INIT", "GAME_UPDATE_AND_INFORM",
            "GAME_INFORM_PERSONAL", "GAME_ERROR", "GAME_UPDATE", "GAME_TARGET", "GAME_CHOOSE_ABILITY",
            "GAME_CHOOSE_PILE", "GAME_CHOOSE_CHOICE", "GAME_ASK", "GAME_SELECT", "GAME_PLAY_MANA",
            "GAME_PLAY_XMANA", "GAME_GET_AMOUNT", "GAME_GET_MULTI_AMOUNT", "GAME_OVER",
            "END_GAME_INFO", "REPLAY_GAME", "REPLAY_INIT", "REPLAY_UPDATE", "REPLAY_DONE",
        };

    /// <summary>The name XMage gives its poison counter, from <c>mage.counters.CounterType.POISON("poison")</c>.</summary>
    public const string PoisonCounterName = "poison";

    /// <summary>
    /// Reads one pushed game message: the callback's method decides the payload's shape.
    /// </summary>
    /// <remarks>
    /// The payload of a prompt is a <c>GameClientMessage</c> that also carries the current
    /// <c>GameView</c> (<c>Mage.Common/src/main/java/mage/view/GameClientMessage.java:26</c>), so one
    /// push updates the state and asks the question; the reference client reads it the same way
    /// (<c>scratch/xmage-bridge/xmage-rust/src/game.rs:835-871</c>).
    /// </remarks>
    /// <param name="callback">The push.</param>
    /// <param name="unreadableView">
    /// Takes the fault when the board inside the push cannot be read. The rest of the push then still arrives, without a view:
    /// a question nobody hears of stops the table for good, one over a board that is one step old can be answered. Without
    /// this parameter the fault is thrown.
    /// </param>
    /// <exception cref="XmageProtocolException">The payload is not the class this method is defined to carry.</exception>
    public static XmageGameEvent Read(XmageCallback callback, Action<Exception>? unreadableView = null)
    {
        var method = callback.Method;
        var payload = callback.Payload
            ?? throw new XmageProtocolException($"a {method} push arrived with no payload");

        if (method == EndGameInfoMethod)
        {
            return new XmageGameEvent(method, callback.MessageId, callback.ObjectId, null, null,
                ReadGameEnd(payload), null, XmageGameEventKind.End);
        }

        if (method == "GAME_CHOOSE_ABILITY")
        {
            // The one prompt whose payload is not a GameClientMessage at all: an AbilityPickerView,
            // which holds only its map of ability id -> label and no view (GameSessionPlayer.java:83-88).
            var picker = Checked(payload, XmageGameClasses.AbilityPickerClass);
            var ability = new XmagePrompt(
                XmagePromptKind.ChooseAbility, method, "", null, null,
                Array.Empty<XmageCard>(), Array.Empty<XmageCard>(), Array.Empty<Guid>(), false,
                null, null, null, Array.Empty<XmageAmount>(), ReadAbilityPicker(picker),
                new Dictionary<string, string>(StringComparer.Ordinal), null,
                new Dictionary<string, JavaValue>(StringComparer.Ordinal));
            return new XmageGameEvent(method, callback.MessageId, callback.ObjectId, null, null, null,
                ability, XmageGameEventKind.Prompt);
        }

        var envelope = payload.ClassName == XmageGameClasses.GameClientMessageClass ? ReadMessageFields(payload.AsObject(), unreadableView) : null;
        var view = envelope is not null ? envelope.View : payload.ClassName == XmageGameClasses.GameViewClass ? Board(payload, unreadableView) : null;

        if (payload.ClassName == XmageGameClasses.GameViewClass)
        {
            return new XmageGameEvent(method, callback.MessageId, callback.ObjectId, view, null, null,
                null, ViewMethods.Contains(method) ? XmageGameEventKind.View : XmageGameEventKind.Update);
        }

        if (envelope is null)
        {
            // A push this reader has no shape for is reported, never dropped: an unknown payload class
            // means the server changed the protocol, and a bridge that read it as "no change" would
            // freeze the table while looking healthy.
            throw new XmageProtocolException(
                $"a {method} push carried {payload.ClassName}, which is neither {XmageGameClasses.GameViewClass} "
                + $"nor {XmageGameClasses.GameClientMessageClass}");
        }

        var kind = method switch
        {
            "GAME_OVER" => XmageGameEventKind.EndMessage,
            "GAME_UPDATE_AND_INFORM" => XmageGameEventKind.Status,
            "GAME_INFORM_PERSONAL" => XmageGameEventKind.Personal,
            "GAME_ERROR" => XmageGameEventKind.Error,
            _ when PromptMethods.ContainsKey(method) => XmageGameEventKind.Prompt,
            _ => XmageGameEventKind.Update,
        };
        var prompt = PromptMethods.TryGetValue(method, out var promptKind)
            ? ReadPrompt(promptKind, method, envelope, view)
            : null;

        // A push this build has never seen, or a message that carries the parts of a dialog without
        // being a method it knows how to answer, is reported as unmapped: its text and view still come
        // through, but the prompt is marked and XmageChoices refuses to answer it rather than guessing.
        var unmapped = !KnownCallbackMethods.Contains(method) || (prompt is null && LooksLikeADialog(payload.AsObject()));
        return unmapped
            ? new XmageGameEvent(method, callback.MessageId, callback.ObjectId, view, envelope.Message, null,
                new XmagePrompt(
                    XmagePromptKind.Unmapped, method, envelope.Message, envelope.SecondMessage, null,
                    envelope.Cards, envelope.SecondCards, envelope.Targets, envelope.Required,
                    envelope.Min, envelope.Max, null, envelope.Amounts,
                    new Dictionary<Guid, string>(), envelope.Options, null, envelope.RawOptions),
                XmageGameEventKind.Unmapped)
            : new XmageGameEvent(method, callback.MessageId, callback.ObjectId, view, envelope.Message,
                null, prompt, kind);
    }

    /// <summary>
    /// Reads a <c>mage.view.GameView</c>: the whole table as the server currently shows it to one
    /// player (or to a watcher, for whom <c>myPlayerId</c> is null).
    /// </summary>
    /// <remarks>
    /// Field by field this is <c>Mage.Common/src/main/java/mage/view/GameView.java:50-78</c>; the set
    /// of fields worth reading out of them is the reference client's
    /// (<c>scratch/xmage-bridge/xmage-rust/src/game.rs:875-964</c>), which has to work against a live
    /// server. Fields the reference ignores are still reachable here when they are cheap
    /// (<c>priorityTime</c>, <c>bufferTime</c>, <c>totalErrorsCount</c>), and the ones it does not
    /// model at all are left in the stream rather than invented.
    /// </remarks>
    public static XmageGameView ReadView(JavaValue value)
    {
        var view = Checked(value, XmageGameClasses.GameViewClass);

        var players = new List<XmagePlayerView>();
        foreach (var item in Sequence(view.Field("players"))) players.Add(ReadPlayer(item.AsObject()));

        // canPlayObjects is the server's own answer to "what may this player act on right now": a
        // mage.players.PlayableObjectsList whose `objects` map is keyed by the object's UUID
        // (Mage/src/main/java/mage/players/PlayableObjectsList.java:19). A watcher gets null.
        var playable = new Dictionary<Guid, XmagePlayable>();
        if (view.TryField("canPlayObjects", out var canPlay) && canPlay is JavaObject list && !list.IsNull)
        {
            foreach (var entry in MapItems(list.Field("objects")))
            {
                if (GuidOf(entry.Key) is { } id && entry.Value is JavaObject stats && !stats.IsNull)
                {
                    playable[id] = ReadPlayable(stats);
                }
            }
        }

        var zones = new List<XmageZone>();
        foreach (var item in Sequence(view.Field("exiles")))
        {
            // An ExileView IS a CardsView with a name (mage.view.ExileView extends mage.view.CardsView),
            // unlike RevealedView/LookedAtView which hold their cards in a `cards` field.
            var zone = item.AsObject();
            zones.Add(new XmageZone(Text(zone, "name"), ReadCards(zone)));
        }
        foreach (var field in new[] { "revealed", "lookedAt", "companion" })
        {
            foreach (var item in Sequence(view.Field(field)))
            {
                var zone = item.AsObject();
                zones.Add(new XmageZone(
                    Text(zone, "name"),
                    ReadCards(zone.TryField("cards", out var cards) ? cards : JavaValue.Null)));
            }
        }

        var combat = new List<XmageCombatGroup>();
        foreach (var item in Sequence(view.Field("combat")))
        {
            var group = item.AsObject();
            combat.Add(new XmageCombatGroup(
                GuidOf(Value(group, "defenderId")),
                Text(group, "defenderName"),
                ReadCards(group.Field("attackers")),
                ReadCards(group.Field("blockers")),
                group.BooleanField("isBlocked")));
        }

        return new XmageGameView(
            (int)view.IntegerField("turn"),
            EnumName(Value(view, "phase")),
            EnumName(Value(view, "step")),
            GuidOf(Value(view, "activePlayerId")),
            Text(view, "activePlayerName"),
            Text(view, "priorityPlayerName"),
            GuidOf(Value(view, "myPlayerId")),
            players,
            ReadCards(view.Field("myHand")),
            ReadCards(view.Field("stack")),
            ReadCards(view.Field("myHelperEmblems")),
            zones,
            combat,
            playable,
            ReadHands(view, "opponentHands"),
            ReadHands(view, "watchedHands"),
            view.BooleanField("special"),
            view.BooleanField("rollbackTurnsAllowed"),
            (int)view.IntegerField("priorityTime"),
            (int)view.IntegerField("bufferTime"));
    }

    /// <summary>
    /// Reads one seat: <c>mage.view.PlayerView</c>.
    /// </summary>
    /// <remarks>
    /// This is XMage's own view class and NOT TCGEngine's <c>TCGEngine.Core.PlayerView</c>; the two
    /// share a name and M3b is the translation between them. The field list is
    /// <c>Mage.Common/src/main/java/mage/view/PlayerView.java:25-61</c>.
    ///
    /// POISON HAS NO FIELD. What a seat carries is <c>counters</c>, a list of
    /// <c>mage.view.CounterView</c> whose <c>name</c> is the counter's own name
    /// (<c>CounterView.java:15-19</c> copies <c>counter.getName()</c>, and
    /// <c>Mage/src/main/java/mage/counters/CounterType.java:189</c> spells poison as
    /// <c>"poison"</c>). <see cref="XmagePlayerView.Counter"/> looks that up instead of a
    /// <c>poison</c> field that XMage does not have.
    /// </remarks>
    public static XmagePlayerView ReadPlayer(JavaObject view)
    {
        var seat = Checked(view, XmageGameClasses.PlayerViewClass);
        var counters = new List<XmageCounter>();
        foreach (var item in Sequence(Value(seat, "counters")))
        {
            var counter = item.AsObject();
            counters.Add(new XmageCounter(Text(counter, "name"), (int)counter.IntegerField("count")));
        }

        var mana = Value(seat, "manaPool");
        var pool = mana is JavaObject poolValue && !poolValue.IsNull
            ? new XmageManaPool(
                Number(poolValue, "white"), Number(poolValue, "blue"), Number(poolValue, "black"),
                Number(poolValue, "red"), Number(poolValue, "green"), Number(poolValue, "colorless"))
            : XmageManaPool.Empty;

        var command = new List<XmageCard>();
        foreach (var item in Sequence(Value(seat, "commandList")))
        {
            // commandList holds CommandObjectView values - a CommanderView, an EmblemView or a
            // DungeonView - all of which carry an `id` and a `name`, so they read as cards.
            if (!item.IsNull) command.Add(ReadCard(item));
        }

        // The battlefield arrives as a map keyed by the permanent's UUID
        // (PlayerView.java:44, a LinkedHashMap<UUID, PermanentView>); the key and the value's own `id`
        // are the same object id, and the value is what holds the state.
        var battlefield = new List<XmageCard>();
        if (seat.TryField("battlefield", out var field) && field is JavaObject board && !board.IsNull)
        {
            foreach (var entry in MapItems(field)) battlefield.Add(ReadCard(entry.Value));
        }

        var userData = Value(seat, "userData");

        return new XmagePlayerView(
            GuidOf(Value(seat, "playerId")) ?? Guid.Empty,
            Text(seat, "name"),
            seat.BooleanField("controlled"),
            seat.BooleanField("isHuman"),
            (int)seat.IntegerField("life"),
            counters,
            (int)seat.IntegerField("wins"),
            (int)seat.IntegerField("winsNeeded"),
            (int)seat.IntegerField("libraryCount"),
            (int)seat.IntegerField("handCount"),
            seat.BooleanField("isActive"),
            seat.BooleanField("hasPriority"),
            seat.BooleanField("timerActive"),
            seat.BooleanField("hasLeft"),
            pool,
            ReadCards(seat.Field("graveyard")),
            ReadCards(seat.Field("exile")),
            ReadCards(seat.Field("sideboard")),
            ReadCards(seat.Field("helperCards")),
            battlefield,
            command,
            seat.TryField("topCard", out var top) && !top.IsNull ? ReadCard(top) : null,
            ReadStrings(Value(seat, "designationNames")),
            Guids(Value(seat, "attachments")),
            seat.BooleanField("monarch"),
            seat.BooleanField("initiative"),
            (int)Number(seat, "statesSavedSize"),
            ClockSeconds(seat),
            (int)Math.Max(0, Number(seat, "bufferTimeLeft")),
            Text(userData, "flagName"),
            Passed: ReadPassFlags(seat));
    }

    /// <summary>
    /// Reads one card, permanent, spell or ability. Every view of that family extends
    /// <c>mage.view.CardView</c>, so the same field names cover them and the concrete class is kept as
    /// <see cref="XmageCard.ViewClass"/>.
    /// </summary>
    public static XmageCard ReadCard(JavaValue value)
    {
        if (value is not JavaObject card || card.IsNull)
        {
            throw new XmageProtocolException($"expected a card view, got {value.ClassName}");
        }

        if (!XmageGameClasses.IsKnown(card.ClassName) && !card.ClassName.StartsWith("mage.view.", StringComparison.Ordinal))
        {
            throw new XmageProtocolException($"{card.ClassName} is not one of XMage's card views");
        }

        var counters = new List<XmageCounter>();
        foreach (var item in Sequence(Value(card, "counters")))
        {
            var counter = item.AsObject();
            counters.Add(new XmageCounter(Text(counter, "name"), (int)counter.IntegerField("count")));
        }

        return new XmageCard(
            card.ClassName,
            GuidOf(Value(card, "id")) ?? Guid.Empty,
            Text(card, "expansionSetCode"),
            Text(card, "cardNumber"),
            Text(card, "name"),
            Text(card, "displayName"),
            Text(card, "displayFullName"),
            Texts(Value(card, "rules")),
            Text(card, "power"),
            Text(card, "toughness"),
            Text(card, "loyalty"),
            Text(card, "defense"),
            Text(card, "startingLoyalty"),
            Text(card, "startingDefense"),
            Symbols(card, "manaCostLeftStr") + Symbols(card, "manaCostRightStr"),
            (int)Number(card, "manaValue"),
            ReadStrings(Value(card, "cardTypes")),
            ReadStrings(Value(card, "subTypes")),
            ReadStrings(Value(card, "superTypes")),
            Text(card, "rarity"),
            EnumName(Value(card, "mageObjectType")),
            EnumName(Value(card, "zone")),
            Boolean(card, "tapped"),
            Boolean(card, "flipped"),
            !Boolean(card, "phasedIn", whenAbsent: true) && card.ClassName == XmageGameClasses.PermanentViewClass,
            Boolean(card, "summoningSickness"),
            (int)Number(card, "damage"),
            GuidOf(Value(card, "attachedTo")),
            Guids(Value(card, "attachments")),
            Boolean(card, "isAbility"),
            EnumName(Value(card, "abilityType")),
            card.TryField("ability", out var ability) && ability is JavaObject inner && !inner.IsNull
                ? GuidOf(Value(inner, "id"))
                : null,
            card.TryField("sourceCard", out var source) && source is JavaObject sourceValue && !sourceValue.IsNull
                ? GuidOf(Value(sourceValue, "id"))
                : null,
            // An ability on the stack is called "Ability"; what it comes from says only the card it carries.
            Text(card, "sourceName") is { Length: > 0 } sourceName ? sourceName
                : card.TryField("sourceCard", out var carried) && carried is JavaObject from && !from.IsNull
                    ? Text(from, "displayName") is { Length: > 0 } shown ? shown : Text(from, "name") : string.Empty,
            Boolean(card, "faceDown"),
            Boolean(card, "isToken"),
            Boolean(card, "transformable"),
            Boolean(card, "transformed"),
            Text(card, "alternateName"),
            card.TryField("secondCardFace", out var other) && other is JavaObject otherValue && !otherValue.IsNull
                ? GuidOf(Value(otherValue, "id"))
                : null,
            Boolean(card, "canAttack"),
            Boolean(card, "canBlock"),
            Boolean(card, "isChoosable"),
            Boolean(card, "isSelected"),
            card.TryField("playableStats", out var stats) && stats is JavaObject statsValue && !statsValue.IsNull
                ? ReadPlayable(statsValue)
                : XmagePlayable.None,
            counters,
            Guids(Value(card, "targets")),
            Text(card, "nameOwner"),
            Text(card, "nameController"),
            Boolean(card, "controlledByOwner"));
    }

    /// <summary>
    /// Reads a zone: whatever class XMage sends the list in.
    /// </summary>
    /// <remarks>
    /// A zone is a <c>mage.view.CardsView</c>, which is a <c>LinkedHashMap&lt;UUID, CardView&gt;</c>
    /// (<c>Mage.Common/src/main/java/mage/view/CardsView.java:25</c>), so the entries arrive as
    /// key/value pairs like any other Java map; a <c>SimpleCardsView</c> is the same shape with
    /// lighter values (a hidden hand), an <c>ArrayList</c> shows up in a combat group's
    /// <c>attackers</c> when the server has no map to send, and a null zone is an empty one.
    /// Accepting the map, the list and the array is not latitude: it is the three shapes the sources
    /// use, and a reader that took only one would drop cards.
    /// </remarks>
    public static IReadOnlyList<XmageCard> ReadCards(JavaValue value)
    {
        if (value is not JavaObject zone || zone.IsNull) return Array.Empty<XmageCard>();
        var cards = new List<XmageCard>();
        if (JavaCollections.TryEntries(zone, out var entries))
        {
            foreach (var entry in entries) cards.Add(ReadCard(entry.Value));
            return cards;
        }

        if (JavaCollections.TryItems(zone, out var items))
        {
            foreach (var item in items) if (!item.IsNull) cards.Add(ReadCard(item));
            return cards;
        }

        if (zone.Kind == JavaKind.ObjectArray)
        {
            foreach (var item in zone.AsItems()) if (!item.IsNull) cards.Add(ReadCard(item));
            return cards;
        }

        throw new XmageProtocolException($"{zone.ClassName} is neither a Java map nor a Java list, so its cards cannot be read");
    }

    /// <summary>Reads the ability picker of a <c>GAME_CHOOSE_ABILITY</c> push: ability id to its own label.</summary>
    public static IReadOnlyDictionary<Guid, string> ReadAbilityPicker(JavaObject picker)
    {
        var found = new Dictionary<Guid, string>();
        if (!picker.TryField("choices", out var choices) || choices.IsNull) return found;
        foreach (var entry in MapItems(choices))
        {
            if (GuidOf(entry.Key) is { } id) found[id] = entry.Value.AsText();
        }

        return found;
    }

    /// <summary>
    /// Reads the pending prompt of a <c>GameClientMessage</c>.
    /// </summary>
    /// <remarks>
    /// The fields are <c>Mage.Common/src/main/java/mage/view/GameClientMessage.java:26-46</c> and the
    /// meaning of each is what the server puts into it, read where it is built
    /// (<c>Mage.Server/src/main/java/mage/server/game/GameSessionPlayer.java:56-135</c>):
    /// <list type="bullet">
    ///   <item><c>message</c> is the question, in XMage's markup;</item>
    ///   <item><c>flag</c> is the <c>required</c> argument of a target dialog
    ///   (<c>GameSessionPlayer.java:68-73</c>) - false means the player may answer with nothing;</item>
    ///   <item><c>targets</c> is the set already chosen, <c>cardsView1</c>/<c>cardsView2</c> the card
    ///   windows, <c>min</c>/<c>max</c> the bounds of an amount dialog, <c>choice</c> the
    ///   <c>mage.choices.Choice</c> of a choose dialog, <c>messages</c> the rows of a multi-amount
    ///   dialog;</item>
    ///   <item><c>options</c> is a free-form <c>Map&lt;String, Serializable&gt;</c> whose keys the
    ///   server writes at the call sites; the ones a client needs are named by the reference client
    ///   (<c>xmage-rust/src/game.rs:1740-1890</c>) and listed at
    ///   <see cref="XmagePrompt.Option"/>.</item>
    /// </list>
    /// A method that is not in <see cref="PromptMethods"/> never reaches this reader:
    /// <see cref="Read"/> classifies it as a status or an update instead, and a DIALOG-typed push this
    /// layer does not map raises <see cref="XmageUnmappedPromptException"/> rather than answering an
    /// empty prompt.
    /// </remarks>
    public static XmagePrompt ReadPrompt(XmagePromptKind kind, string method, XmageGameMessage message, XmageGameView? view)
    {
        var options = message.Options;
        return new XmagePrompt(
            kind,
            method,
            message.Message,
            message.SecondMessage,
            kind == XmagePromptKind.ChooseChoice ? ReadChoice(Required(message.Choice, method)) : null,
            message.Cards,
            message.SecondCards,
            message.Targets,
            message.Required,
            message.Min,
            message.Max,
            Amount(message),
            message.Amounts,
            kind == XmagePromptKind.ChooseAbility
                ? new Dictionary<Guid, string>()
                : (IReadOnlyDictionary<Guid, string>)EmptyAbilities,
            options,
            SpecialButton(options, view),
            message.RawOptions);
    }

    private static readonly IReadOnlyDictionary<Guid, string> EmptyAbilities =
        new Dictionary<Guid, string>();

    /// <summary>
    /// Reads a <c>mage.choices.ChoiceImpl</c> or one of its subclasses: the question, the items, the
    /// hints, the sort order and the special button.
    /// </summary>
    /// <remarks>
    /// Fields from <c>Mage/src/main/java/mage/choices/ChoiceImpl.java:22-45</c>. The items come in two
    /// shapes and both are used on the wire: <c>keyChoices</c> (a key with a label per row) or
    /// <c>choices</c> (a bare set of strings that are their own label) - the reference client reads
    /// the keys first and falls back to the set (<c>xmage-rust/src/game.rs:1911-1932</c>). What the
    /// player sends back is the key for the first shape and the string itself for the second
    /// (<c>Choice.java:57-79</c>: <c>setChoice(String)</c> versus <c>setChoiceByKey(String)</c>), so
    /// both are kept apart here rather than merged.
    /// </remarks>
    public static XmageChoice ReadChoice(JavaValue value)
    {
        if (value is not JavaObject choice || choice.IsNull)
        {
            throw new XmageProtocolException($"a choose-choice prompt carried {value.ClassName} instead of a Choice");
        }

        var items = new List<XmageChoiceItem>();
        if (choice.TryField("keyChoices", out var keyed) && keyed is JavaObject keyedMap && !keyedMap.IsNull)
        {
            foreach (var entry in MapItems(keyedMap))
            {
                items.Add(new XmageChoiceItem(entry.Key.AsText(), entry.Value.AsText(), KeyChoice: true));
            }
        }

        var bare = items.Count == 0;
        if (bare && choice.TryField("choices", out var set) && set is JavaObject setValue && !setValue.IsNull)
        {
            foreach (var item in SetItems(setValue))
            {
                items.Add(new XmageChoiceItem(item.AsText(), item.AsText(), KeyChoice: false));
            }
        }

        // hintData maps a key to [type, hint], with `hintType` as the default type for keys that have
        // no entry of their own (ChoiceImpl.java:31 and the reference's fall-through, game.rs:1933-1965).
        var hints = new Dictionary<string, XmageChoiceHint>(StringComparer.Ordinal);
        if (choice.TryField("hintData", out var hintData) && hintData is JavaObject hintMap && !hintMap.IsNull)
        {
            foreach (var entry in MapItems(hintMap))
            {
                var parts = Sequence(entry.Value).ToList();
                if (parts.Count < 2) continue;
                hints[entry.Key.AsText()] = new XmageChoiceHint(parts[0].AsText(), parts[1].AsText());
            }
        }

        var sort = new Dictionary<string, int>(StringComparer.Ordinal);
        if (choice.TryField("sortData", out var sortData) && sortData is JavaObject sortMap && !sortMap.IsNull)
        {
            foreach (var entry in MapItems(sortMap))
            {
                sort[entry.Key.AsText()] = (int)Number(entry.Value, "value");
            }
        }

        return new XmageChoice(
            choice.ClassName,
            Text(choice, "message"),
            Text(choice, "subMessage"),
            items,
            bare,
            choice.BooleanField("required"),
            Boolean(choice, "searchEnabled", whenAbsent: true),
            EnumName(Value(choice, "hintType")) ?? "TEXT",
            hints,
            sort,
            choice.BooleanField("specialEnabled"),
            Text(choice, "specialText"),
            Text(choice, "specialHint"),
            choice.BooleanField("specialCanBeEmpty"),
            Boolean(choice, "manaColorChoice"),
            Text(choice, "choice"),
            Text(choice, "choiceKey"));
    }

    /// <summary>
    /// Reads the <c>mage.view.GameEndView</c> an <c>END_GAME_INFO</c> push carries.
    /// </summary>
    /// <remarks>
    /// Fields from <c>Mage.Common/src/main/java/mage/view/GameEndView.java:19-30</c>. The three text
    /// fields are sentences the server built
    /// (<c>GameEndView.java:66-73,107-118</c>), so they stay text; the per-player rows are the same
    /// <c>mage.view.PlayerView</c> as during the game.
    /// </remarks>
    public static XmageGameEnd ReadGameEnd(JavaValue value)
    {
        var end = Checked(value, XmageGameClasses.GameEndViewClass);
        var players = new List<XmagePlayerView>();
        foreach (var item in Sequence(end.Field("players"))) players.Add(ReadPlayer(item.AsObject()));
        var match = Value(end, "matchView");
        return new XmageGameEnd(
            Text(end, "gameInfo"),
            Text(end, "matchInfo"),
            Text(end, "additionalInfo"),
            end.BooleanField("won"),
            (int)end.IntegerField("wins"),
            (int)end.IntegerField("loses"),
            (int)end.IntegerField("winsNeeded"),
            players,
            players.FirstOrDefault(player => player.IsThisClient)?.Id,
            XmageLobby.OptionalMillis(end, "startTime"),
            XmageLobby.OptionalMillis(end, "endTime"),
            match is JavaObject matchValue && !matchValue.IsNull ? Text(matchValue, "result") : "",
            match is JavaObject typed && !typed.IsNull ? Text(typed, "gameType") : "",
            match is JavaObject games && !games.IsNull
                ? Sequence(Value(games, "games")).Count()
                : 0);
    }

    /// <summary>The lists of <c>mage.players.PlayableObjectStats</c>, in the server's own order, and what each one holds.</summary>
    private static readonly (string Field, XmageAbilityKind Kind)[] PlayableLists =
    {
        ("basicManaAbilities", XmageAbilityKind.BasicMana),
        ("basicPlayAbilities", XmageAbilityKind.PlayLand),
        ("basicCastAbilities", XmageAbilityKind.Cast),
        ("other", XmageAbilityKind.Other),
    };

    /// <summary>The playable abilities of one object, with the description text XMage wrote for each.</summary>
    public static XmagePlayable ReadPlayable(JavaObject stats)
    {
        var abilities = new List<XmageAbility>();
        // The four lists of mage.players.PlayableObjectStats are the same abilities sorted by kind;
        // XMage's own client shows them in popups and puts the "important" ones (activated abilities)
        // on the card icon (PlayableObjectStats.getPlayableImportantAmount).
        foreach (var (field, kind) in PlayableLists)
        {
            foreach (var item in Sequence(Value(stats, field)))
            {
                var record = item.AsObject();
                abilities.Add(new XmageAbility(
                    GuidOf(Value(record, "id")) ?? Guid.Empty,
                    Text(record, "value"),
                    Important: kind == XmageAbilityKind.Other)
                {
                    Kind = kind,
                });
            }
        }

        return new XmagePlayable(abilities);
    }

    /// <summary>The six <c>mage.view.ManaPoolView</c> counters of a seat, in the order the source names them.</summary>
    private static int Number(JavaValue value, string field)
        => value is JavaObject objectValue
            ? (int)(XmageLobby.OptionalInteger(objectValue, field) ?? 0)
            : value is JavaInteger number ? (int)number.Value : 0;

    /// <summary>
    /// A card's mana symbols, as one cost string.
    /// </summary>
    /// <remarks>
    /// <b>The field is a list, not a string.</b> <c>mage.view.CardView</c> declares
    /// <c>protected List&lt;String&gt; manaCostLeftStr</c> and <c>manaCostRightStr</c>
    /// (<c>scratch/xmage-bridge/mage-src/Mage.Common/src/main/java/mage/view/CardView.java:85-86</c>), filled
    /// from <c>card.getManaCost().getSymbolSymbols()</c>
    /// (<c>CardView.java:430-437</c> for the split cases) - one entry per symbol, so a real server hands this
    /// reader a <c>java.util.ArrayList</c> where a plain string helper would throw. Joining the items with no
    /// separator is how XMage's own clients draw a cost: <c>{G}{G}</c>, not <c>{G} {G}</c>.
    /// </remarks>
    private static string Symbols(JavaObject card, string field)
    {
        if (!card.TryField(field, out var value) || value.IsNull) return string.Empty;
        return value switch
        {
            JavaString text => text.Value,
            JavaEnum constant => constant.Name,
            _ when JavaCollections.TryItems(value, out var parts)
                => string.Concat(parts.Select(item => item.AsText())),
            JavaObjectArray array => string.Concat(array.Items.Select(item => item.AsText())),
            // A card with no printed cost (a land played from a zone with no cost, a token) sends the field
            // unset rather than empty, and an empty cost is the honest reading of that.
            _ => string.Empty,
        };
    }

    private static string Text(JavaValue? value, string field)
        => value is JavaObject objectValue && objectValue.TryField(field, out var found) && !found.IsNull
            ? found switch
            {
                JavaString text => text.Value,
                JavaEnum constant => constant.Name,
                _ => found.AsText(),
            }
            : "";

    private static bool Boolean(JavaObject value, string field, bool whenAbsent = false)
        => value.TryField(field, out var found) && found is JavaBoolean flag ? flag.Value : whenAbsent;

    private static JavaValue Value(JavaObject value, string field)
        => value.TryField(field, out var found) ? found : JavaValue.Null;

    private static JavaValue Required(JavaValue value, string method)
        => value.IsNull
            ? throw new XmageProtocolException($"a {method} prompt carried no choice object")
            : value;

    private static string? EnumName(JavaValue value) => value switch
    {
        JavaEnum constant => constant.Name,
        JavaString text => text.Value.Length > 0 ? text.Value : null,
        _ => null,
    };

    private static Guid? GuidOf(JavaValue value)
        => value is JavaObject objectValue && objectValue.TryGetGuid(out var id) ? id : (Guid?)null;

    private static IReadOnlyList<string> Texts(JavaValue value) => ReadStrings(value);

    private static IReadOnlyList<string> ReadStrings(JavaValue value)
        => Sequence(value).Select(item => item.AsText()).ToList();

    private static IReadOnlyList<Guid> Guids(JavaValue value)
        => Sequence(value).Select(GuidOf).Where(id => id is not null).Select(id => id!.Value).ToList();

    /// <summary>The items of a list, an array or a set, and nothing at all for an absent field.</summary>
    private static IEnumerable<JavaValue> Sequence(JavaValue value) => value switch
    {
        null or JavaNull => Array.Empty<JavaValue>(),
        JavaObject objectValue when objectValue.IsNull => Array.Empty<JavaValue>(),
        _ when JavaCollections.TryItems(value, out var items) => items,
        _ when JavaCollections.TryEntries(value, out var entries) => entries.Select(entry => entry.Value),
        _ => throw new XmageProtocolException($"{value.ClassName} is not a Java list, set or array"),
    };

    /// <summary>The entries of a Java map, whether it is a HashMap or one of XMage's LinkedHashMap views.</summary>
    private static IEnumerable<JavaMapEntry> MapItems(JavaValue value) => value switch
    {
        JavaNull or null => Array.Empty<JavaMapEntry>(),
        _ when JavaCollections.TryEntries(value, out var entries) => entries,
        _ when JavaCollections.TryItems(value, out var items) => items
            .Select(item => new JavaMapEntry(Value(item.AsObject(), "key"), Value(item.AsObject(), "value"))),
        _ => throw new XmageProtocolException($"{value.ClassName} is not a Java map"),
    };

    private static IEnumerable<JavaValue> SetItems(JavaObject value)
        => JavaCollections.TryItems(value, out var items)
            ? items
            : throw new XmageProtocolException($"a Choice carries its items as a Java set, got {value.Class.Name}");

    /// <summary>The typed keys of the <c>options</c> map, read as text where the server sent text.</summary>
    private static IReadOnlyDictionary<string, string> ReadOptions(JavaObject message)
    {
        var options = new Dictionary<string, string>(StringComparer.Ordinal);
        if (!message.TryField("options", out var value) || value is not JavaObject map || map.IsNull) return options;
        foreach (var entry in MapItems(map))
        {
            if (entry.Key is JavaString key
                && entry.Value is JavaString or JavaEnum or JavaInteger or JavaBoolean)
            {
                options[key.Value] = entry.Value.AsText();
            }
        }

        return options;
    }

    /// <summary>Hands the server shows this client because it controls another player's turn.</summary>
    private static IReadOnlyList<XmageZone> ReadHands(JavaObject view, string field)
    {
        var hands = new List<XmageZone>();
        if (!view.TryField(field, out var value) || value is not JavaObject map || map.IsNull) return hands;
        foreach (var entry in MapItems(map))
        {
            hands.Add(new XmageZone(entry.Key.AsText(), ReadCards(entry.Value)));
        }

        return hands;
    }

    /// <summary>The bounds of an amount prompt, with the server's default when it sent one.</summary>
    private static XmageAmount? Amount(XmageGameMessage message)
        => message.Min is { } min && message.Max is { } max
            ? new XmageAmount(message.Message, min, max, message.DefaultValue ?? min)
            : null;

    /// <summary>The special button a select prompt may offer, which XMage only names in the options.</summary>
    private static string? SpecialButton(IReadOnlyDictionary<string, string> options, XmageGameView? view)
        => options.TryGetValue("specialButton", out var text)
            ? text
            : view?.Special == true ? "Special action" : null;

    private static XmagePassFlags ReadPassFlags(JavaObject seat) => new(
        seat.BooleanField("passedTurn"),
        seat.BooleanField("passedUntilEndOfTurn"),
        seat.BooleanField("passedUntilNextMain"),
        seat.BooleanField("passedUntilStackResolved"),
        seat.BooleanField("passedAllTurns"),
        seat.BooleanField("passedUntilEndStepBeforeMyTurn"));

    /// <summary>
    /// The seconds this seat has left on its clock.
    /// </summary>
    /// <remarks>
    /// A table with no timer sends <c>Integer.MAX_VALUE</c>, which is not "almost infinite time" but
    /// "no clock at all" - the reference client filters exactly that value away
    /// (<c>xmage-rust/src/game.rs:1016-1019</c>) and so does this reader, reporting null.
    /// </remarks>
    private static int? ClockSeconds(JavaObject seat)
    {
        if (!seat.BooleanField("timerActive")) return null;
        var seconds = Number(seat, "priorityTimeLeftSecs");
        return seconds >= int.MaxValue ? null : seconds;
    }

    private static JavaObject Checked(JavaValue value, string expected)
        => value is JavaObject objectValue && objectValue.ClassName == expected
            ? objectValue
            : throw new XmageProtocolException($"expected {expected}, got {value.ClassName}");

    /// <summary>Reads one <c>mage.view.GameClientMessage</c> into the flat record the prompt reader works from.</summary>
    internal static XmageGameMessage ReadMessageFields(JavaObject envelope, Action<Exception>? unreadableView = null)
    {
        var checkedEnvelope = Checked(envelope, XmageGameClasses.GameClientMessageClass);
        var amounts = new List<XmageAmount>();
        foreach (var item in Sequence(Value(checkedEnvelope, "messages")))
        {
            var row = item.AsObject();
            var min = (int)row.IntegerField("min");
            amounts.Add(new XmageAmount(
                Text(row, "message"), min, (int)row.IntegerField("max"), (int)Number(row, "defaultValue")));
        }

        return new XmageGameMessage(
            checkedEnvelope.TryField("gameView", out var view) && !view.IsNull ? Board(view, unreadableView) : null,
            Text(checkedEnvelope, "message"),
            OptionText(ReadOptions(checkedEnvelope), "secondMessage"),
            ReadCards(Value(checkedEnvelope, "cardsView1")),
            ReadCards(Value(checkedEnvelope, "cardsView2")),
            Targets(checkedEnvelope),
            checkedEnvelope.BooleanField("flag"),
            checkedEnvelope.TryField("min", out var minField) ? (int)minField.AsInteger() : null,
            checkedEnvelope.TryField("max", out var maxField) ? (int)maxField.AsInteger() : null,
            checkedEnvelope.TryField("defaultValue", out var defaultValue) && defaultValue is JavaInteger number
                ? (int)number.Value
                : null,
            amounts,
            Value(checkedEnvelope, "choice"),
            ReadOptions(checkedEnvelope),
            RawOptions(checkedEnvelope));
    }

    private static XmageGameView? Board(JavaValue value, Action<Exception>? unreadable)
    {
        if (unreadable is null) return ReadView(value);
        try
        {
            return ReadView(value);
        }
        catch (Exception fault) when (fault is XmageProtocolException or JavaStreamException or InvalidCastException or FormatException)
        {
            unreadable(fault);
            return null;
        }
    }

    /// <summary>The chosen targets of a target prompt: a <c>Set&lt;UUID&gt;</c>, or the list a card window keeps.</summary>
    private static IReadOnlyList<Guid> Targets(JavaObject envelope)
    {
        if (!envelope.TryField("targets", out var value) || value is not JavaObject set || value.IsNull)
        {
            return Array.Empty<Guid>();
        }

        return SetItems(set).Select(GuidOf).Where(id => id is not null).Select(id => id!.Value).ToList();
    }

    /// <summary>Every value of the options map, unconverted, for a key this layer has no type for.</summary>
    private static IReadOnlyDictionary<string, JavaValue> RawOptions(JavaObject envelope)
    {
        var raw = new Dictionary<string, JavaValue>(StringComparer.Ordinal);
        if (!envelope.TryField("options", out var value) || value is not JavaObject map || map.IsNull) return raw;
        foreach (var entry in MapItems(map))
        {
            if (entry.Key is JavaString key) raw[key.Value] = entry.Value;
        }

        return raw;
    }

    /// <summary>Whether a message carries the parts of a dialog: a choice, a card window, targets or bounds.</summary>
    private static bool LooksLikeADialog(JavaObject envelope)
        => (envelope.TryField("choice", out var choice) && !choice.IsNull)
            || (envelope.TryField("cardsView1", out var cards) && !cards.IsNull)
            || (envelope.TryField("messages", out var rows) && !rows.IsNull)
            || (envelope.TryField("min", out var min) && min.AsInteger() != 0)
            || (envelope.TryField("max", out var max) && max.AsInteger() != 0);

    private static string? OptionText(IReadOnlyDictionary<string, string> options, string key)
        => options.TryGetValue(key, out var text) && text.Length > 0 ? text : null;
}

/// <summary>What a pushed game message was: a view, a sentence, a prompt or the end.</summary>
public enum XmageGameEventKind
{
    /// <summary><c>GAME_INIT</c>/<c>GAME_UPDATE</c>: the view only.</summary>
    View,

    /// <summary><c>GAME_UPDATE_AND_INFORM</c>: the view plus a line for the log.</summary>
    Update,

    /// <summary>A status line for everyone at the table.</summary>
    Status,

    /// <summary>A line addressed to this player.</summary>
    Personal,

    /// <summary>A game error the server reported to this player.</summary>
    Error,

    /// <summary>A dialog the server is waiting on - see <see cref="XmageGame.PromptMethods"/>.</summary>
    Prompt,

    /// <summary><c>GAME_OVER</c>: the server's sentence; the summary arrives separately as <see cref="XmageGameEventKind.End"/>.</summary>
    EndMessage,

    /// <summary><c>END_GAME_INFO</c>: the <c>mage.view.GameEndView</c>.</summary>
    End,

    /// <summary>
    /// A push this build does not know, or one that carries a dialog it cannot answer. Its view and its
    /// text are still decoded; its prompt is marked <see cref="XmagePromptKind.Unmapped"/> and answering
    /// it is refused, never guessed.
    /// </summary>
    Unmapped,
}

/// <summary>One pushed game message, decoded.</summary>
/// <param name="Method">The <c>ClientCallbackMethod</c> constant name, as the push carried it.</param>
/// <param name="MessageId">The server's callback counter, which a reply quotes back.</param>
/// <param name="GameId">The game this push is about.</param>
/// <param name="View">The table as of this push, when the push carried one.</param>
/// <param name="Message">XMage's own text, markup and all, when the push carried one.</param>
/// <param name="End">The end-of-game summary, for <c>END_GAME_INFO</c>.</param>
/// <param name="Prompt">The pending dialog, for a prompt push.</param>
/// <param name="Kind">How to treat the push.</param>
public sealed record XmageGameEvent(
    string Method,
    long MessageId,
    Guid? GameId,
    XmageGameView? View,
    string? Message,
    XmageGameEnd? End,
    XmagePrompt? Prompt,
    XmageGameEventKind Kind);

/// <summary>
/// A <c>mage.view.GameView</c>: one player's picture of the table.
/// </summary>
/// <param name="Turn">XMage's turn counter (<c>turn</c>).</param>
/// <param name="Phase">The <c>mage.constants.TurnPhase</c> constant name.</param>
/// <param name="Step">The <c>mage.constants.PhaseStep</c> constant name - <c>DECLARE_ATTACKERS</c>, <c>CLEANUP</c>, …</param>
/// <param name="ActivePlayerId">Whose turn it is (<c>activePlayerId</c>).</param>
/// <param name="ActivePlayerName">The same player as the server spells it.</param>
/// <param name="PriorityHolderName">Who is being asked now (<c>priorityPlayerName</c>).</param>
/// <param name="MyPlayerId">This client's seat, or <c>null</c> for a watcher.</param>
/// <param name="Players">Every seat, in the server's order.</param>
/// <param name="Hand">This client's hand (<c>myHand</c>); a watcher and an opponent see nothing here.</param>
/// <param name="Stack">The objects on the stack, innermost first.</param>
/// <param name="HelperEmblems">This player's helper emblems (<c>myHelperEmblems</c>).</param>
/// <param name="Zones">The named extra zones: <c>exiles</c>, <c>revealed</c>, <c>lookedAt</c>, <c>companion</c>.</param>
/// <param name="Combat">One row per attacker group: who is attacked, who attacks, who blocks.</param>
/// <param name="Playable">What the server says this player may act on, keyed by object id.</param>
/// <param name="OpponentHands">Hands shown because this player controls another's turn.</param>
/// <param name="WatchedHands">Hands this player asked to see and was allowed to.</param>
/// <param name="Special">Whether the server offers a special action (<c>special</c>).</param>
/// <param name="RollbackAllowed">Whether the table allows rolling back turns.</param>
/// <param name="PrioritySeconds">The table's turn length, from <c>priorityTime</c>.</param>
/// <param name="BufferSeconds">The table's buffer, from <c>bufferTime</c>.</param>
public sealed record XmageGameView(
    int Turn,
    string? Phase,
    string? Step,
    Guid? ActivePlayerId,
    string ActivePlayerName,
    string PriorityHolderName,
    Guid? MyPlayerId,
    IReadOnlyList<XmagePlayerView> Players,
    IReadOnlyList<XmageCard> Hand,
    IReadOnlyList<XmageCard> Stack,
    IReadOnlyList<XmageCard> HelperEmblems,
    IReadOnlyList<XmageZone> Zones,
    IReadOnlyList<XmageCombatGroup> Combat,
    IReadOnlyDictionary<Guid, XmagePlayable> Playable,
    IReadOnlyList<XmageZone> OpponentHands,
    IReadOnlyList<XmageZone> WatchedHands,
    bool Special,
    bool RollbackAllowed,
    int PrioritySeconds,
    int BufferSeconds)
{
    /// <summary>The seat this client plays, or <c>null</c> for a watcher.</summary>
    public XmagePlayerView? MySeat => MyPlayerId is { } id
        ? Players.FirstOrDefault(seat => seat.Id == id)
        : null;

    /// <summary>
    /// The objects this player may act on, each with the abilities the server named for it.
    /// </summary>
    /// <remarks>
    /// This is the join of <c>canPlayObjects</c> (the ids, and the ability id plus description per
    /// id) with the card views those ids appear in. XMage draws the descriptions beside a card, and
    /// they are the words a player chooses between, so they are carried out of the view rather than
    /// re-derived. "Attacking" and "Blocking" are not among them: XMage uses those two words for the
    /// filter predicates <c>AttackingPredicate</c>/<c>BlockingPredicate</c>
    /// (<c>Mage/src/main/java/mage/filter/predicate/permanent/AttackingPredicate.java:21</c>), which
    /// is why they reach a client inside a prompt's text; the state itself comes from
    /// <see cref="Combat"/> and is exposed as <see cref="IsAttacking"/> and <see cref="IsBlocking"/>.
    /// </remarks>
    public IEnumerable<XmageSelectableObject> SelectableObjects()
    {
        var known = new Dictionary<Guid, XmageCard>();
        foreach (var card in AllCards()) known[card.Id] = card;
        foreach (var seat in Players) foreach (var card in seat.Battlefield) known[card.Id] = card;
        foreach (var entry in Playable)
        {
            known.TryGetValue(entry.Key, out var card);
            yield return new XmageSelectableObject(entry.Key, card, entry.Value);
        }
    }

    /// <summary>Every card the view names, in every zone, for a lookup by object id.</summary>
    public IEnumerable<XmageCard> AllCards()
    {
        foreach (var card in Hand) yield return card;
        foreach (var card in Stack) yield return card;
        foreach (var card in HelperEmblems) yield return card;
        foreach (var zone in Zones) foreach (var card in zone.Cards) yield return card;
        foreach (var hand in OpponentHands.Concat(WatchedHands)) foreach (var card in hand.Cards) yield return card;
        foreach (var group in Combat)
        {
            foreach (var card in group.Attackers.Concat(group.Blockers)) yield return card;
        }

        foreach (var seat in Players)
        {
            foreach (var card in seat.Battlefield.Concat(seat.Graveyard).Concat(seat.Exile)
                         .Concat(seat.CommandZone).Concat(seat.Sideboard)) yield return card;
            if (seat.TopCard is { } top) yield return top;
        }
    }

    /// <summary>Finds any card of the view by object id.</summary>
    public XmageCard? FindCard(Guid id) => AllCards().FirstOrDefault(card => card.Id == id);

    /// <summary>Whether a card is currently declared as an attacker, from the combat groups.</summary>
    public bool IsAttacking(Guid id) => Combat.Any(group => group.Attackers.Any(card => card.Id == id));

    /// <summary>Whether a card is currently declared as a blocker, from the combat groups.</summary>
    public bool IsBlocking(Guid id) => Combat.Any(group => group.Blockers.Any(card => card.Id == id));
}

/// <summary>One seat of a game: XMage's <c>mage.view.PlayerView</c>, not TCGEngine's <c>PlayerView</c>.</summary>
/// <param name="Id">The player's UUID, which every call about this seat quotes.</param>
/// <param name="Name">The name at the table.</param>
/// <param name="IsThisClient">XMage's <c>controlled</c> flag: this row describes the player this connection is.</param>
/// <param name="Human">Whether a person sits here rather than a computer.</param>
/// <param name="Life">The life total.</param>
/// <param name="Counters">Every counter on the player, poison included - see <see cref="Counter"/>.</param>
/// <param name="Wins">Games this player has taken in the match.</param>
/// <param name="WinsNeeded">Games needed to win the match.</param>
/// <param name="LibraryCount">Cards left to draw.</param>
/// <param name="HandCount">Cards held. Only this player's own hand comes with the cards.</param>
/// <param name="Active">Whose turn it is.</param>
/// <param name="HasPriority">Who is being asked to act now.</param>
/// <param name="TimerActive">Whether the table's clock is running for this seat.</param>
/// <param name="HasLeft">Out of the game but still at the table.</param>
/// <param name="ManaPool">What is sitting in the pool.</param>
/// <param name="Graveyard">The graveyard.</param>
/// <param name="Exile">The exile zone.</param>
/// <param name="Sideboard">The sideboard, which XMage fills for a player's own seat and for computers.</param>
/// <param name="HelperCards">Helper cards of this seat.</param>
/// <param name="Battlefield">The permanents, phased-out ones included.</param>
/// <param name="CommandZone">Commanders, companions, emblems and dungeons (<c>commandList</c>).</param>
/// <param name="TopCard">The revealed top library card, when the seat shows one.</param>
/// <param name="Designations">Monarch-style designations XMage lists as text.</param>
/// <param name="Attachments">Auras attached to the player.</param>
/// <param name="Monarch">Whether this player is the monarch.</param>
/// <param name="Initiative">Whether this player has initiative.</param>
/// <param name="SavedStates">How far back an undo could go (<c>statesSavedSize</c>).</param>
/// <param name="ClockSeconds">Seconds left on the clock, or <c>null</c> when the table has none.</param>
/// <param name="BufferSeconds">Buffer seconds left.</param>
/// <param name="Flag">The player's flag, from the seat's own <c>UserData</c>.</param>
/// <param name="Passed">Which pass shortcuts this seat has set (F4-F11 in XMage's client).</param>
public sealed record XmagePlayerView(
    Guid Id,
    string Name,
    bool IsThisClient,
    bool Human,
    int Life,
    IReadOnlyList<XmageCounter> Counters,
    int Wins,
    int WinsNeeded,
    int LibraryCount,
    int HandCount,
    bool Active,
    bool HasPriority,
    bool TimerActive,
    bool HasLeft,
    XmageManaPool ManaPool,
    IReadOnlyList<XmageCard> Graveyard,
    IReadOnlyList<XmageCard> Exile,
    IReadOnlyList<XmageCard> Sideboard,
    IReadOnlyList<XmageCard> HelperCards,
    IReadOnlyList<XmageCard> Battlefield,
    IReadOnlyList<XmageCard> CommandZone,
    XmageCard? TopCard,
    IReadOnlyList<string> Designations,
    IReadOnlyList<Guid> Attachments,
    bool Monarch,
    bool Initiative,
    int SavedStates,
    int? ClockSeconds,
    int BufferSeconds,
    string Flag,
    XmagePassFlags Passed)
{
    /// <summary>Permanent counters of this name, or zero. XMage has no poison field: the counter named <c>poison</c> is the count.</summary>
    public int Counter(string name)
        => Counters.Where(counter => string.Equals(counter.Name, name, StringComparison.OrdinalIgnoreCase))
            .Sum(counter => counter.Count);

    /// <summary>Poison counters, from the counter <c>CounterType.POISON</c> names <c>poison</c>.</summary>
    public int Poison => Counter(XmageGame.PoisonCounterName);

    /// <summary>The permanents that are in play, phased-out ones excluded.</summary>
    public IEnumerable<XmageCard> InPlay => Battlefield.Where(card => !card.PhasedOut);

    /// <summary>The permanents that are phased out and therefore not in play.</summary>
    public IEnumerable<XmageCard> PhasedOut => Battlefield.Where(card => card.PhasedOut);
}

/// <summary>A counter on a player or a permanent: <c>mage.view.CounterView</c>.</summary>
/// <param name="Name">The counter's own name, as <c>Counter.getName()</c> says it - <c>poison</c>, <c>+1/+1</c>, <c>loyalty</c>.</param>
/// <param name="Count">How many.</param>
public sealed record XmageCounter(string Name, int Count);

/// <summary>A player's mana pool: the six counters of <c>mage.view.ManaPoolView</c>.</summary>
public sealed record XmageManaPool(int White, int Blue, int Black, int Red, int Green, int Colorless)
{
    /// <summary>An empty pool, which is what a seat with no <c>manaPool</c> has.</summary>
    public static XmageManaPool Empty { get; } = new(0, 0, 0, 0, 0, 0);

    /// <summary>Whether the pool holds anything.</summary>
    public bool IsEmpty => White == 0 && Blue == 0 && Black == 0 && Red == 0 && Green == 0 && Colorless == 0;
}

/// <summary>The pass shortcuts a seat has set, as the six booleans of <c>mage.view.PlayerView</c>.</summary>
public sealed record XmagePassFlags(
    bool Turn,
    bool UntilEndOfTurn,
    bool UntilNextMain,
    bool UntilStackResolved,
    bool AllTurns,
    bool UntilEndStepBeforeMyTurn);

/// <summary>
/// A card, permanent, spell or ability as one of XMage's card views.
/// </summary>
/// <param name="ViewClass">The view class it arrived as, which says what the extra fields mean:
/// <c>mage.view.PermanentView</c> on the battlefield, <c>mage.view.StackAbilityView</c> and
/// <c>mage.view.AbilityView</c> on the stack, <c>mage.view.EmblemView</c> or
/// <c>mage.view.CommanderView</c> in a command zone.</param>
/// <param name="Id">The object's UUID: the key in every zone map and the target of every choice.</param>
/// <param name="SetCode">The printing's set code.</param>
/// <param name="CardNumber">The collector number within that set.</param>
/// <param name="Name">The name a player reads. A face-down card's name is XMage's placeholder, not the hidden card.</param>
/// <param name="DisplayName">The name XMage draws, which differs for a split or modal card.</param>
/// <param name="DisplayFullName">Both halves of a two-faced card, joined as XMage joins them.</param>
/// <param name="Rules">The rules text lines, in XMage's markup.</param>
/// <param name="Power">Power as text, because XMage sends text ("<c>*</c>" is a real value).</param>
/// <param name="Toughness">Toughness, same reason.</param>
/// <param name="Loyalty">Loyalty counters, for a planeswalker.</param>
/// <param name="Defense">Defense counters, for a battle.</param>
/// <param name="StartingLoyalty">Printed loyalty.</param>
/// <param name="StartingDefense">Printed defense.</param>
/// <param name="ManaCost">The mana symbols XMage drew, left half then right half.</param>
/// <param name="ManaValue">The converted mana value.</param>
/// <param name="CardTypes">The <c>mage.constants.CardType</c> constant names.</param>
/// <param name="SubTypes">The subtype names.</param>
/// <param name="SuperTypes">The supertype names.</param>
/// <param name="Rarity">The <c>mage.constants.Rarity</c> constant name.</param>
/// <param name="ObjectType">The <c>mage.constants.MageObjectType</c> constant name: <c>PERMANENT</c>, <c>SPELL</c>, <c>TOKEN</c>, <c>CARD</c>.</param>
/// <param name="Zone">The <c>mage.constants.Zone</c> constant name, when the view states one.</param>
/// <param name="Tapped">A permanent's tapped state.</param>
/// <param name="Flipped">A permanent's flipped state.</param>
/// <param name="PhasedOut">A permanent whose <c>phasedIn</c> is false.</param>
/// <param name="SummoningSickness">Whether it can be used yet.</param>
/// <param name="Damage">Marked damage.</param>
/// <param name="AttachedTo">What this enchantment or equipment sits on.</param>
/// <param name="Attachments">What sits on this permanent.</param>
/// <param name="IsAbility">Whether this view is an ability rather than a card.</param>
/// <param name="AbilityType">The <c>mage.constants.AbilityType</c> constant name.</param>
/// <param name="AbilityId">The ability object this card view shows the ability of.</param>
/// <param name="SourceCardId">For an ability on the stack, the card it came from.</param>
/// <param name="SourceName">The source's name, as an <c>AbilityView</c> spells it.</param>
/// <param name="FaceDown">Whether it is face down.</param>
/// <param name="Token">Whether it is a token.</param>
/// <param name="Transformable">Whether the client may offer the other face.</param>
/// <param name="Transformed">Whether it is on its other face.</param>
/// <param name="AlternateName">The other face's or the copy's name.</param>
/// <param name="SecondFaceId">The other face's object id, when the view carries one.</param>
/// <param name="CanAttack">The server's own "may attack" flag, set during the declare-attackers step.</param>
/// <param name="CanBlock">The server's own "may block" flag, set during the declare-blockers step.</param>
/// <param name="Choosable">The <c>SelectableObjectView</c> flag: a dialog may take this object.</param>
/// <param name="Selected">The <c>SelectableObjectView</c> flag: the server has this one chosen already.</param>
/// <param name="Playable">The abilities XMage says are playable on this object, with their descriptions.</param>
/// <param name="Counters">Counters on the object.</param>
/// <param name="Targets">The targets a spell on the stack already has.</param>
/// <param name="OwnerName">The owner, when it differs from the controller.</param>
/// <param name="ControllerName">The controller.</param>
/// <param name="ControlledByOwner">Whether controller and owner agree.</param>
public sealed record XmageCard(
    string ViewClass,
    Guid Id,
    string SetCode,
    string CardNumber,
    string Name,
    string DisplayName,
    string DisplayFullName,
    IReadOnlyList<string> Rules,
    string Power,
    string Toughness,
    string Loyalty,
    string Defense,
    string StartingLoyalty,
    string StartingDefense,
    string ManaCost,
    int ManaValue,
    IReadOnlyList<string> CardTypes,
    IReadOnlyList<string> SubTypes,
    IReadOnlyList<string> SuperTypes,
    string Rarity,
    string? ObjectType,
    string? Zone,
    bool Tapped,
    bool Flipped,
    bool PhasedOut,
    bool SummoningSickness,
    int Damage,
    Guid? AttachedTo,
    IReadOnlyList<Guid> Attachments,
    bool IsAbility,
    string? AbilityType,
    Guid? AbilityId,
    Guid? SourceCardId,
    string SourceName,
    bool FaceDown,
    bool Token,
    bool Transformable,
    bool Transformed,
    string AlternateName,
    Guid? SecondFaceId,
    bool CanAttack,
    bool CanBlock,
    bool Choosable,
    bool Selected,
    XmagePlayable Playable,
    IReadOnlyList<XmageCounter> Counters,
    IReadOnlyList<Guid> Targets,
    string OwnerName,
    string ControllerName,
    bool ControlledByOwner)
{
    /// <summary>Whether this view came from the stack rather than a zone of cards.</summary>
    public bool OnStack => ViewClass is "mage.view.StackAbilityView" or "mage.view.AbilityView";

    /// <summary>Whether this is a creature the player may attack with right now.</summary>
    public bool MayAttack => CanAttack && CardTypes.Contains("CREATURE");

    /// <summary>Whether this is a creature the player may block with right now.</summary>
    public bool MayBlock => CanBlock && CardTypes.Contains("CREATURE");

    /// <summary>The object's name and short id, as XMage writes it in its own texts.</summary>
    public string IdName => $"{Name} [{Id.ToString("N")[..3]}]";
}

/// <summary>The abilities XMage says an object can be used for, from <c>mage.players.PlayableObjectStats</c>.</summary>
/// <param name="Abilities">Every playable ability, in the server's order.</param>
public sealed record XmagePlayable(IReadOnlyList<XmageAbility> Abilities)
{
    /// <summary>An object with nothing playable on it.</summary>
    public static XmagePlayable None { get; } = new(Array.Empty<XmageAbility>());

    /// <summary>How many abilities are playable, which is XMage's own <c>getPlayableAmount()</c>.</summary>
    public int Count => Abilities.Count;

    /// <summary>Whether the server offers this object as playable.</summary>
    public bool IsPlayable => Count > 0;
}

/// <summary>
/// One playable ability: an entry of <c>mage.players.PlayableObjectRecord</c>, which holds the
/// ability's UUID and the short text XMage built from it.
/// </summary>
/// <param name="Id">The ability's id. A <c>GAME_CHOOSE_ABILITY</c> prompt is answered with it.</param>
/// <param name="Description">The ability as XMage wrote it out: <c>Cast Lightning Bolt</c>, <c>Tap: Add …</c>, <c>Play Mountain</c>. Up to 50 characters, the server's own limit.</param>
/// <param name="Important">Whether this is an activated ability of the <c>other</c> list, the ones XMage draws as an icon.</param>
public sealed record XmageAbility(Guid Id, string Description, bool Important)
{
    /// <summary>What kind of use this is, from the list of <c>PlayableObjectStats</c> XMage sorted it into.</summary>
    public XmageAbilityKind Kind { get; init; } = XmageAbilityKind.Other;
}

/// <summary>
/// The four lists <c>mage.players.PlayableObjectStats.load</c> sorts the playable abilities into
/// (<c>Mage/src/main/java/mage/players/PlayableObjectStats.java</c>).
/// </summary>
public enum XmageAbilityKind
{
    /// <summary>Everything else: activated abilities, non-basic mana abilities, alternative casts.</summary>
    Other = 0,

    /// <summary>A <c>BasicManaAbility</c>: the tap of a basic land.</summary>
    BasicMana = 1,

    /// <summary>A <c>PlayLandAbility</c>: play this card as a land.</summary>
    PlayLand = 2,

    /// <summary>A <c>SpellAbility</c> of the type <c>BASE</c>: cast this card the plain way.</summary>
    Cast = 3,
}

/// <summary>
/// An object the player may act on, with what the server says can be done with it.
/// </summary>
/// <param name="Id">The object's UUID, from <c>canPlayObjects</c>.</param>
/// <param name="Card">The card view of that object, when the view happens to carry one - a card in a
/// hidden zone is playable without being described.</param>
/// <param name="Playable">The abilities and their descriptions.</param>
public sealed record XmageSelectableObject(Guid Id, XmageCard? Card, XmagePlayable Playable)
{
    /// <summary>What a player would be choosing, in words: the ability texts, most specific first.</summary>
    public IEnumerable<string> Actions => Playable.Abilities
        .OrderByDescending(ability => ability.Important)
        .Select(ability => ability.Description);
}

/// <summary>A named pile of cards: one of <c>GameView</c>'s <c>exiles</c>, <c>revealed</c>, <c>lookedAt</c> or <c>companion</c> entries.</summary>
/// <param name="Label">The zone's name as the server wrote it.</param>
/// <param name="Cards">Its cards.</param>
public sealed record XmageZone(string Label, IReadOnlyList<XmageCard> Cards);

/// <summary>One attacker group of <c>mage.view.CombatGroupView</c>.</summary>
/// <param name="DefenderId">The player, planeswalker or battle being attacked.</param>
/// <param name="DefenderName">Its name.</param>
/// <param name="Attackers">The creatures attacking it.</param>
/// <param name="Blockers">The creatures blocking them.</param>
/// <param name="Blocked">Whether the attack is fully blocked (<c>isBlocked</c>).</param>
public sealed record XmageCombatGroup(
    Guid? DefenderId,
    string DefenderName,
    IReadOnlyList<XmageCard> Attackers,
    IReadOnlyList<XmageCard> Blockers,
    bool Blocked);

/// <summary>
/// The flat reading of one <c>mage.view.GameClientMessage</c>, kept apart from the prompt so a status
/// line and a dialog can share it.
/// </summary>
public sealed record XmageGameMessage(
    XmageGameView? View,
    string Message,
    string? SecondMessage,
    IReadOnlyList<XmageCard> Cards,
    IReadOnlyList<XmageCard> SecondCards,
    IReadOnlyList<Guid> Targets,
    bool Required,
    int? Min,
    int? Max,
    int? DefaultValue,
    IReadOnlyList<XmageAmount> Amounts,
    JavaValue Choice,
    IReadOnlyDictionary<string, string> Options,
    IReadOnlyDictionary<string, JavaValue> RawOptions);

/// <summary>One row of an amount dialog: the bounds and what the server suggests.</summary>
/// <param name="Label">XMage's text for this row.</param>
/// <param name="Min">The lowest allowed answer.</param>
/// <param name="Max">The highest allowed answer.</param>
/// <param name="Initial">The starting value. A <c>GameClientMessage</c> has no <c>defaultValue</c> field, so an amount prompt starts at its minimum; a <c>mage.util.MultiAmountMessage</c> row has one.</param>
public sealed record XmageAmount(string Label, int Min, int Max, int Initial)
{
    /// <summary>Whether a number is inside the bounds the server stated.</summary>
    public bool Contains(int value) => value >= Min && value <= Max;
}

/// <summary>The kinds of dialog XMage asks a player, one per <c>ClientCallbackMethod</c> DIALOG constant.</summary>
public enum XmagePromptKind
{
    /// <summary><c>GAME_ASK</c>: yes or no, with the button labels in the options.</summary>
    Ask,

    /// <summary><c>GAME_TARGET</c>: pick objects from a card window.</summary>
    Target,

    /// <summary><c>GAME_SELECT</c>: pick objects, attackers and blockers among them.</summary>
    Select,

    /// <summary><c>GAME_PLAY_MANA</c>: put mana into the pool.</summary>
    PlayMana,

    /// <summary><c>GAME_PLAY_XMANA</c>: pay an <c>X</c> cost, then confirm.</summary>
    PlayXMana,

    /// <summary><c>GAME_CHOOSE_ABILITY</c>: pick one of several triggered abilities.</summary>
    ChooseAbility,

    /// <summary><c>GAME_CHOOSE_PILE</c>: pick one of two piles.</summary>
    ChoosePile,

    /// <summary><c>GAME_CHOOSE_CHOICE</c>: pick one item of a <c>mage.choices.Choice</c>.</summary>
    ChooseChoice,

    /// <summary><c>GAME_GET_AMOUNT</c>: answer with a number between bounds.</summary>
    GetAmount,

    /// <summary><c>GAME_GET_MULTI_AMOUNT</c>: answer with several numbers at once.</summary>
    GetMultiAmount,

    /// <summary>
    /// A dialog this build has no reader for. Kept rather than dropped, and never guessed at:
    /// a bridge must refuse it in words, which is what <see cref="XmageUnmappedPromptException"/> is for.
    /// </summary>
    Unmapped,
}

/// <summary>
/// A pending dialog: what the server asked, the objects and bounds it offered, and what it is
/// waiting to be answered with.
/// </summary>
/// <param name="Kind">The mapped kind, or <see cref="XmagePromptKind.Unmapped"/>.</param>
/// <param name="Method">The <c>ClientCallbackMethod</c> constant the push arrived under.</param>
/// <param name="Message">XMage's question, in its markup.</param>
/// <param name="SecondMessage">The detail XMage puts in <c>options.secondMessage</c>, when it does.</param>
/// <param name="Choice">The items, for <see cref="XmagePromptKind.ChooseChoice"/>.</param>
/// <param name="Cards">The card window (<c>cardsView1</c>).</param>
/// <param name="SecondCards">The second pile, for <see cref="XmagePromptKind.ChoosePile"/>.</param>
/// <param name="Targets">The objects already chosen.</param>
/// <param name="Required">Whether an answer is forced (<c>GameClientMessage.flag</c>).</param>
/// <param name="Min">The lower bound of an amount prompt.</param>
/// <param name="Max">The upper bound of an amount prompt.</param>
/// <param name="Amount">The bounds as one value, when the prompt has them.</param>
/// <param name="Amounts">The rows of a multi-amount prompt.</param>
/// <param name="Abilities">The abilities of a choose-ability prompt, id to label.</param>
/// <param name="Options">The <c>options</c> map. The keys a client needs, named where the server
/// writes them: <c>UI.left.btn.text</c> and <c>UI.right.btn.text</c> (the two buttons of an ask),
/// <c>autoAnswerMessage</c>, <c>originalId</c>, <c>possibleTargets</c>, <c>chosenTargets</c>,
/// <c>queryType</c>, <c>possibleAttackers</c>, <c>possibleBlockers</c>, <c>specialButton</c>,
/// <c>title</c>, <c>header</c>, <c>canCancel</c> and <c>secondMessage</c>.</param>
/// <param name="SpecialButton">The label of the extra button a select prompt offers.</param>
/// <param name="RawOptions">The same map with its values unconverted. A client needs it: XMage sends the
/// interesting keys as <c>ArrayList</c> of <c>java.util.UUID</c> - <c>possibleTargets</c>,
/// <c>chosenTargets</c>, <c>possibleAttackers</c>, <c>possibleBlockers</c> - and <c>canCancel</c> as a
/// boxed <c>java.lang.Boolean</c>, none of which is text
/// (<c>scratch/xmage-bridge/xmage-rust/src/game.rs:1741-1886</c> reads them as what they are).</param>
public sealed record XmagePrompt(
    XmagePromptKind Kind,
    string Method,
    string Message,
    string? SecondMessage,
    XmageChoice? Choice,
    IReadOnlyList<XmageCard> Cards,
    IReadOnlyList<XmageCard> SecondCards,
    IReadOnlyList<Guid> Targets,
    bool Required,
    int? Min,
    int? Max,
    XmageAmount? Amount,
    IReadOnlyList<XmageAmount> Amounts,
    IReadOnlyDictionary<Guid, string> Abilities,
    IReadOnlyDictionary<string, string> Options,
    string? SpecialButton,
    IReadOnlyDictionary<string, JavaValue> RawOptions)
{
    /// <summary>One of the option keys, as text, when the server sent it.</summary>
    public string? Option(string key)
        => Options.TryGetValue(key, out var value) && value.Length > 0 ? value : null;

    /// <summary>The left button's label; XMage's client defaults these to Yes and No.</summary>
    public string YesLabel => Option("UI.left.btn.text") ?? "Yes";

    /// <summary>The right button's label.</summary>
    public string NoLabel => Option("UI.right.btn.text") ?? "No";

    /// <summary>Whether this is the keep-or-mulligan question, which XMage asks as a plain ask with those two labels.</summary>
    public bool IsMulligan => Kind == XmagePromptKind.Ask && YesLabel == "Mulligan" && NoLabel == "Keep";

    /// <summary>The object ids XMage lists under an option key, for the keys it sends as a list of UUIDs.</summary>
    public IReadOnlyList<Guid> OptionIds(string key)
        => RawOptions.TryGetValue(key, out var value) && JavaCollections.TryItems(value, out var items)
            ? items
                .Select(item => item is JavaObject id && id.TryGetGuid(out var parsed) ? parsed : (Guid?)null)
                .Where(id => id is not null)
                .Select(id => id!.Value)
                .ToList()
            : Array.Empty<Guid>();
}

/// <summary>
/// A <c>mage.choices.ChoiceImpl</c> or one of its subclasses, as a choose-choice prompt sends it.
/// </summary>
/// <param name="ViewClass">The concrete class the server sent (<c>mage.choices.ChoiceColor</c>,
/// <c>mage.choices.ChoiceCardType</c>, …). They add no serialized fields of their own, so the class
/// name is the only difference and it is worth keeping.</param>
/// <param name="Message">The question.</param>
/// <param name="SubMessage">The second line XMage shows under it.</param>
/// <param name="Items">The rows, in the order the server sent them.</param>
/// <param name="UsesBareChoices">Whether the rows came from <c>choices</c> (each string is its own
/// label and its own answer) rather than <c>keyChoices</c> (a key answered, a label shown).</param>
/// <param name="Required">Whether an answer is forced.</param>
/// <param name="SearchEnabled">Whether XMage's client offers a search field.</param>
/// <param name="HintType">The <c>mage.choices.ChoiceHintType</c> constant name: <c>TEXT</c>,
/// <c>CARD</c>, <c>CARD_DUNGEON</c> or <c>GAME_OBJECT</c>.</param>
/// <param name="Hints">A per-row hint that overrides the type's default.</param>
/// <param name="SortData">The server's own ordering, when it cares about one.</param>
/// <param name="SpecialEnabled">Whether the dialog has the extra free-text button.</param>
/// <param name="SpecialText">Its label.</param>
/// <param name="SpecialHint">Its tooltip.</param>
/// <param name="SpecialCanBeEmpty">Whether the special answer may be empty, which is how XMage offers "nothing".</param>
/// <param name="ManaColorChoice">XMage's flag for "this is a colour choice an auto-payment may answer".</param>
/// <param name="ChosenValue">The value already chosen. Null on a prompt that has just arrived.</param>
/// <param name="ChosenKey">The key already chosen.</param>
public sealed record XmageChoice(
    string ViewClass,
    string Message,
    string SubMessage,
    IReadOnlyList<XmageChoiceItem> Items,
    bool UsesBareChoices,
    bool Required,
    bool SearchEnabled,
    string HintType,
    IReadOnlyDictionary<string, XmageChoiceHint> Hints,
    IReadOnlyDictionary<string, int> SortData,
    bool SpecialEnabled,
    string SpecialText,
    string SpecialHint,
    bool SpecialCanBeEmpty,
    bool ManaColorChoice,
    string? ChosenValue,
    string? ChosenKey)
{
    /// <summary>The rows in the order XMage's client would show them.</summary>
    public IEnumerable<XmageChoiceItem> OrderedItems()
    {
        if (SortData.Count == 0) return Items;
        return Items.OrderBy(item => SortData.TryGetValue(item.Key, out var rank) ? rank : int.MaxValue)
            .ThenBy(item => item.Label, StringComparer.Ordinal);
    }

    /// <summary>The hint for one row: its own when the server gave it one, otherwise its type applied to the key.</summary>
    public XmageChoiceHint? HintOf(XmageChoiceItem item)
        => Hints.TryGetValue(item.Key, out var hint) ? hint : new XmageChoiceHint(HintType, item.Key);
}

/// <summary>One row of a choice dialog.</summary>
/// <param name="Key">What the player answers with.</param>
/// <param name="Label">What the server shows; the same string for a bare choice.</param>
/// <param name="KeyChoice">Whether this row came from <c>keyChoices</c>.</param>
public sealed record XmageChoiceItem(string Key, string Label, bool KeyChoice);

/// <summary>
/// A choice row's hint: what to show when a player rests on it.
/// </summary>
/// <param name="Type">The <c>ChoiceHintType</c> constant name.</param>
/// <param name="Value">A card or dungeon name, a game object's UUID as text, or plain text.</param>
public sealed record XmageChoiceHint(string Type, string Value);

/// <summary>
/// The <c>mage.view.GameEndView</c>: how the game ended and what became of the match.
/// </summary>
/// <param name="GameInfo">XMage's sentence about the game, with the turn number in it.</param>
/// <param name="MatchInfo">Its sentence about the match.</param>
/// <param name="AdditionalInfo">Quit, idle and timer notes, as one text.</param>
/// <param name="Won">Whether this player won the game.</param>
/// <param name="Wins">This player's games taken.</param>
/// <param name="Loses">Games lost.</param>
/// <param name="WinsNeeded">Games needed for the match.</param>
/// <param name="Players">Every seat as the game ended.</param>
/// <param name="ClientPlayerId">This client's seat, from <c>clientPlayer</c>.</param>
/// <param name="StartMillis">When the game started, from its <c>java.util.Date</c>.</param>
/// <param name="EndMillis">When it ended.</param>
/// <param name="MatchResult">The score line of the <c>MatchView</c>.</param>
/// <param name="MatchGameType">The match's game type.</param>
/// <param name="MatchGames">How many games the match has had.</param>
/// <summary>
/// XMage's permission dialog: the server is waiting for this player to accept or refuse something
/// another player asked for.
/// </summary>
/// <param name="Title">The dialog heading, XMage's own words.</param>
/// <param name="Message">The question, XMage's own words.</param>
/// <param name="GameId">The game it belongs to, when XMage named one.</param>
/// <param name="Buttons">The offered buttons, in order; a button's action is the PlayerAction to send.</param>
public sealed record XmageUserRequest(
    string Title,
    string Message,
    Guid? GameId,
    IReadOnlyList<XmageUserRequestButton> Buttons)
{
    /// <summary>Reads one <c>mage.view.UserRequestMessage</c>.</summary>
    public static XmageUserRequest Read(JavaValue value)
    {
        var request = value is JavaObject objectValue && objectValue.ClassName == XmageGameClasses.UserRequestMessageClass
            ? objectValue
            : throw new XmageProtocolException($"expected {XmageGameClasses.UserRequestMessageClass}, got {value.ClassName}");
        var buttons = new List<XmageUserRequestButton>();
        for (var index = 1; index <= 3; index++)
        {
            var label = XmageLobby.OptionalText(request, $"button{index}Text");
            if (string.IsNullOrWhiteSpace(label)) continue;
            buttons.Add(new XmageUserRequestButton(label, XmageLobby.OptionalText(request, $"button{index}Action")));
        }

        return new XmageUserRequest(
            XmageLobby.OptionalText(request, "title") ?? string.Empty,
            XmageLobby.OptionalText(request, "message") ?? string.Empty,
            XmageLobby.OptionalGuid(request, "gameId"),
            buttons);
    }
}

/// <summary>One button of <see cref="XmageUserRequest"/>; a null action is a button that sends nothing.</summary>
public sealed record XmageUserRequestButton(string Text, string? Action);

public sealed record XmageGameEnd(
    string GameInfo,
    string MatchInfo,
    string AdditionalInfo,
    bool Won,
    int Wins,
    int Loses,
    int WinsNeeded,
    IReadOnlyList<XmagePlayerView> Players,
    Guid? ClientPlayerId,
    long? StartMillis,
    long? EndMillis,
    string MatchResult,
    string MatchGameType,
    int MatchGames)
{
    /// <summary>How long the game ran, as far as the server's clock says.</summary>
    public TimeSpan? Duration => StartMillis is { } start && EndMillis is { } end ? TimeSpan.FromMilliseconds(end - start) : null;
}

/// <summary>A prompt this build cannot answer.</summary>
/// <remarks>
/// Raised by <see cref="XmageChoices"/> when a dialog is
/// <see cref="XmagePromptKind.Unmapped"/>, and by a reader when a class it cannot describe turns up.
/// The plan's rule is that an unknown XMage choice type refuses loudly
/// (<c>execplan/xmage-bridge.md</c>, Decision Log), because a silently unanswered prompt stalls a
/// table with nobody able to say why.
/// </remarks>
public sealed class XmageUnmappedPromptException : XmageException
{
    public XmageUnmappedPromptException(string method, string detail)
        : base($"XMage asked with '{method}', which this build does not model: {detail}")
    {
        Method = method;
    }

    /// <summary>The <c>ClientCallbackMethod</c> constant that is not modelled.</summary>
    public string Method { get; }
}
