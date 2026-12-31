namespace TCGEngine.XMage;

/// <summary>
/// The class contract of the game messages an XMage server pushes while a game is played, and of the
/// choice classes those messages carry.
///
/// WHERE EVERY NAME, UID AND FIELD HERE COMES FROM. The Java sources of the very XMage build this
/// bridge speaks, cloned at <c>scratch/xmage-bridge/mage-src</c> - for instance
/// <c>Mage.Common/src/main/java/mage/view/GameClientMessage.java</c>. Nothing was copied from a
/// table or a memory: each declaration below cites its source file, and
/// <c>XmageJavaSourceContractTests</c> re-reads those files and compares name, UID, parent chain and
/// field order. That is a stronger check than the lobby catalog in <see cref="XmageClasses"/> has,
/// because that one is only as good as the capture behind it, and the captures in
/// <c>tests/fixtures/xmage/2026-12-11-beta/</c> hold a lobby and never a game.
///
/// WHY A CATALOG FOR CLASSES THIS BRIDGE ONLY READS. The reader takes descriptors off the stream and
/// needs none of this. Three things do:
/// <list type="bullet">
///   <item>the field names the reader asks for have to be pinned somewhere with their source, or the
///   reader becomes folklore (see <see cref="XmageGame"/>, which looks every one of them up here by
///   name before it reads a value);</item>
///   <item>the tests that prove the reader has to build a message, and building one means declaring
///   every field of every class in it;</item>
///   <item>the parent chain is part of the protocol: <c>mage.view.PermanentView</c> is a
///   <c>CardView</c>, so a card read out of the battlefield has its superclass's fields in front of
///   its own, and a reader that assumed a flat object would be off by twenty fields.</item>
/// </list>
///
/// WHAT <c>UidSource.Computed</c> MEANS, AND WHY IT MATTERS. Several of these classes declare no
/// <c>serialVersionUID</c> at all - <c>mage.view.SimpleCardView</c>, <c>mage.view.CardsView</c>,
/// <c>mage.view.CommanderView</c>, <c>mage.view.MatchView</c>, <c>mage.view.GameEndView</c>,
/// <c>mage.view.RevealedView</c>, <c>mage.view.LookedAtView</c>, <c>mage.view.DeckView</c>,
/// <c>mage.view.EmblemView</c>, <c>mage.view.DungeonView</c> and every class in
/// <c>mage.choices</c>. For those the JVM computes the UID from the class's own shape, so no source
/// read from disk can state it and this bridge must never write one: a client that guessed would be
/// refused. Reading them is unaffected - the stream carries the UID the server's JVM computed. That
/// is also the reason the answer side (<see cref="XmageChoices"/>) sends a prompt's reply as the
/// boxed JDK types the <c>MageServer</c> interface declares rather than as a <c>Choice</c> object.
///
/// THE TWO <c>PlayerView</c> CLASSES. <c>mage.view.PlayerView</c> (this file,
/// <see cref="PlayerView"/>) is what an XMage game sends. TCGEngine's own
/// <c>TCGEngine.Core.PlayerView</c> is what the bridge will eventually send its client. They are
/// different types in different protocols and M3b is exactly the translation between them, so every
/// mention in this project is qualified in its comment.
/// </summary>
public static class XmageGameClasses
{
    /// <summary><c>mage.view.GameClientMessage</c>, from <c>Mage.Common/src/main/java/mage/view/GameClientMessage.java</c>, which declares `serialVersionUID = 1L`.</summary>
    public static readonly JavaClassDesc GameClientMessage = Class(
        "mage.view.GameClientMessage", 0x0000000000000001,
        null,
        Prim("flag", JavaFieldType.Boolean),
        Prim("max", JavaFieldType.Int32),
        Prim("min", JavaFieldType.Int32),
        Ref("cardsView1", "Lmage/view/CardsView;"),
        Ref("cardsView2", "Lmage/view/CardsView;"),
        Ref("choice", "Lmage/choices/Choice;"),
        Ref("gameView", "Lmage/view/GameView;"),
        Ref("message", "Ljava/lang/String;"),
        Ref("messages", "Ljava/util/List;"),
        Ref("options", "Ljava/util/Map;"),
        Ref("targets", "Ljava/util/Set;")
    );

    /// <summary><c>mage.view.GameView</c>, from <c>Mage.Common/src/main/java/mage/view/GameView.java</c>, which declares `serialVersionUID = 1L`.</summary>
    public static readonly JavaClassDesc GameView = Class(
        "mage.view.GameView", 0x0000000000000001,
        null,
        Prim("bufferTime", JavaFieldType.Int32),
        Prim("gameCycle", JavaFieldType.Int32),
        Prim("priorityTime", JavaFieldType.Int32),
        Prim("rollbackTurnsAllowed", JavaFieldType.Boolean),
        Prim("special", JavaFieldType.Boolean),
        Prim("totalEffectsCount", JavaFieldType.Int32),
        Prim("totalErrorsCount", JavaFieldType.Int32),
        Prim("turn", JavaFieldType.Int32),
        Ref("activePlayerId", "Ljava/util/UUID;"),
        Ref("activePlayerName", "Ljava/lang/String;"),
        Ref("canPlayObjects", "Lmage/players/PlayableObjectsList;"),
        Ref("combat", "Ljava/util/List;"),
        Ref("companion", "Ljava/util/List;"),
        Ref("exiles", "Ljava/util/List;"),
        Ref("lookedAt", "Ljava/util/List;"),
        Ref("myHand", "Lmage/view/CardsView;"),
        Ref("myHelperEmblems", "Lmage/view/CardsView;"),
        Ref("myPlayerId", "Ljava/util/UUID;"),
        Ref("opponentHands", "Ljava/util/Map;"),
        Ref("phase", "Lmage/constants/TurnPhase;"),
        Ref("players", "Ljava/util/List;"),
        Ref("priorityPlayerName", "Ljava/lang/String;"),
        Ref("revealed", "Ljava/util/List;"),
        Ref("stack", "Lmage/view/CardsView;"),
        Ref("step", "Lmage/constants/PhaseStep;"),
        Ref("watchedHands", "Ljava/util/Map;")
    );

    /// <summary><c>mage.view.PlayerView</c>, from <c>Mage.Common/src/main/java/mage/view/PlayerView.java</c>, which declares `serialVersionUID = 1L`.</summary>
    public static readonly JavaClassDesc PlayerView = Class(
        "mage.view.PlayerView", 0x0000000000000001,
        null,
        Prim("bufferTimeLeft", JavaFieldType.Int32),
        Prim("controlled", JavaFieldType.Boolean),
        Prim("handCount", JavaFieldType.Int32),
        Prim("hasLeft", JavaFieldType.Boolean),
        Prim("hasPriority", JavaFieldType.Boolean),
        Prim("initiative", JavaFieldType.Boolean),
        Prim("isActive", JavaFieldType.Boolean),
        Prim("isHuman", JavaFieldType.Boolean),
        Prim("libraryCount", JavaFieldType.Int32),
        Prim("life", JavaFieldType.Int32),
        Prim("monarch", JavaFieldType.Boolean),
        Prim("passedAllTurns", JavaFieldType.Boolean),
        Prim("passedTurn", JavaFieldType.Boolean),
        Prim("passedUntilEndOfTurn", JavaFieldType.Boolean),
        Prim("passedUntilEndStepBeforeMyTurn", JavaFieldType.Boolean),
        Prim("passedUntilNextMain", JavaFieldType.Boolean),
        Prim("passedUntilStackResolved", JavaFieldType.Boolean),
        Prim("priorityTimeLeftSecs", JavaFieldType.Int32),
        Prim("priorityTimeSavedTimeMs", JavaFieldType.Int64),
        Prim("statesSavedSize", JavaFieldType.Int32),
        Prim("timerActive", JavaFieldType.Boolean),
        Prim("wins", JavaFieldType.Int32),
        Prim("winsNeeded", JavaFieldType.Int32),
        Ref("attachments", "Ljava/util/List;"),
        Ref("battlefield", "Ljava/util/Map;"),
        Ref("commandList", "Ljava/util/List;"),
        Ref("counters", "Ljava/util/List;"),
        Ref("designationNames", "Ljava/util/List;"),
        Ref("exile", "Lmage/view/CardsView;"),
        Ref("graveyard", "Lmage/view/CardsView;"),
        Ref("helperCards", "Lmage/view/CardsView;"),
        Ref("manaPool", "Lmage/view/ManaPoolView;"),
        Ref("name", "Ljava/lang/String;"),
        Ref("playerId", "Ljava/util/UUID;"),
        Ref("sideboard", "Lmage/view/CardsView;"),
        Ref("topCard", "Lmage/view/CardView;"),
        Ref("userData", "Lmage/players/net/UserData;")
    );

    /// <summary><c>mage.view.SimpleCardView</c>, from <c>Mage.Common/src/main/java/mage/view/SimpleCardView.java</c>, which declares NO `serialVersionUID`, so the JVM computes it from the class shape.</summary>
    public static readonly JavaClassDesc SimpleCardView = Class(
        "mage.view.SimpleCardView", 0x0000000000000000,
        null,
        Prim("gameObject", JavaFieldType.Boolean),
        Prim("isChoosable", JavaFieldType.Boolean),
        Prim("isSelected", JavaFieldType.Boolean),
        Prim("usesVariousArt", JavaFieldType.Boolean),
        Ref("cardNumber", "Ljava/lang/String;"),
        Ref("expansionSetCode", "Ljava/lang/String;"),
        Ref("id", "Ljava/util/UUID;"),
        Ref("playableStats", "Lmage/players/PlayableObjectStats;")
    );

    /// <summary><c>mage.view.CardView</c>, from <c>Mage.Common/src/main/java/mage/view/CardView.java</c>, which declares `serialVersionUID = 1L`.</summary>
    public static readonly JavaClassDesc CardView = Class(
        "mage.view.CardView", 0x0000000000000001,
        SimpleCardView,
        Prim("canAttack", JavaFieldType.Boolean),
        Prim("canBlock", JavaFieldType.Boolean),
        Prim("controlledByOwner", JavaFieldType.Boolean),
        Prim("extraDeckCard", JavaFieldType.Boolean),
        Prim("faceDown", JavaFieldType.Boolean),
        Prim("flipCard", JavaFieldType.Boolean),
        Prim("hideInfo", JavaFieldType.Boolean),
        Prim("imageNumber", JavaFieldType.Int32),
        Prim("inViewerOnly", JavaFieldType.Boolean),
        Prim("isAbility", JavaFieldType.Boolean),
        Prim("isDoubleFacedCard", JavaFieldType.Boolean),
        Prim("isSplitCard", JavaFieldType.Boolean),
        Prim("isToken", JavaFieldType.Boolean),
        Prim("manaValue", JavaFieldType.Int32),
        Prim("originalIsCopy", JavaFieldType.Boolean),
        Prim("paid", JavaFieldType.Boolean),
        Prim("rotate", JavaFieldType.Boolean),
        Prim("transformable", JavaFieldType.Boolean),
        Prim("transformed", JavaFieldType.Boolean),
        Ref("ability", "Lmage/view/CardView;"),
        Ref("abilityType", "Lmage/constants/AbilityType;"),
        Ref("alternateName", "Ljava/lang/String;"),
        Ref("artRect", "Lmage/cards/ArtRect;"),
        Ref("bandedCards", "Ljava/util/List;"),
        Ref("cardIcons", "Ljava/util/List;"),
        Ref("cardTypes", "Ljava/util/List;"),
        Ref("color", "Lmage/ObjectColor;"),
        Ref("counters", "Ljava/util/List;"),
        Ref("defense", "Ljava/lang/String;"),
        Ref("displayFullName", "Ljava/lang/String;"),
        Ref("displayName", "Ljava/lang/String;"),
        Ref("frameColor", "Lmage/ObjectColor;"),
        Ref("frameStyle", "Lmage/cards/FrameStyle;"),
        Ref("imageFileName", "Ljava/lang/String;"),
        Ref("leftSplitCostsStr", "Ljava/lang/String;"),
        Ref("leftSplitName", "Ljava/lang/String;"),
        Ref("leftSplitRules", "Ljava/util/List;"),
        Ref("leftSplitTypeLine", "Ljava/lang/String;"),
        Ref("loyalty", "Ljava/lang/String;"),
        Ref("mageObjectType", "Lmage/constants/MageObjectType;"),
        Ref("manaCostLeftStr", "Ljava/util/List;"),
        Ref("manaCostRightStr", "Ljava/util/List;"),
        Ref("name", "Ljava/lang/String;"),
        Ref("originalColorIdentity", "Ljava/lang/String;"),
        Ref("originalPower", "Lmage/MageInt;"),
        Ref("originalToughness", "Lmage/MageInt;"),
        Ref("pairedCard", "Ljava/util/UUID;"),
        Ref("parentId", "Ljava/util/UUID;"),
        Ref("power", "Ljava/lang/String;"),
        Ref("rarity", "Lmage/constants/Rarity;"),
        Ref("rightSplitCostsStr", "Ljava/lang/String;"),
        Ref("rightSplitName", "Ljava/lang/String;"),
        Ref("rightSplitRules", "Ljava/util/List;"),
        Ref("rightSplitSpellType", "Ljava/lang/String;"),
        Ref("rightSplitTypeLine", "Ljava/lang/String;"),
        Ref("rules", "Ljava/util/List;"),
        Ref("secondCardFace", "Lmage/view/CardView;"),
        Ref("startingDefense", "Ljava/lang/String;"),
        Ref("startingLoyalty", "Ljava/lang/String;"),
        Ref("subTypes", "Lmage/util/SubTypes;"),
        Ref("superTypes", "Ljava/util/List;"),
        Ref("targets", "Ljava/util/List;"),
        Ref("toughness", "Ljava/lang/String;"),
        Ref("zone", "Lmage/constants/Zone;")
    );

    /// <summary><c>mage.view.PermanentView</c>, from <c>Mage.Common/src/main/java/mage/view/PermanentView.java</c>, which declares `serialVersionUID = 1L`.</summary>
    public static readonly JavaClassDesc PermanentView = Class(
        "mage.view.PermanentView", 0x0000000000000001,
        CardView,
        Prim("attachedControllerDiffers", JavaFieldType.Boolean),
        Prim("attachedToPermanent", JavaFieldType.Boolean),
        Prim("cloaked", JavaFieldType.Boolean),
        Prim("controlled", JavaFieldType.Boolean),
        Prim("copy", JavaFieldType.Boolean),
        Prim("damage", JavaFieldType.Int32),
        Prim("disguised", JavaFieldType.Boolean),
        Prim("flipped", JavaFieldType.Boolean),
        Prim("manifested", JavaFieldType.Boolean),
        Prim("morphed", JavaFieldType.Boolean),
        Prim("mutated", JavaFieldType.Boolean),
        Prim("phasedIn", JavaFieldType.Boolean),
        Prim("summoningSickness", JavaFieldType.Boolean),
        Prim("tapped", JavaFieldType.Boolean),
        Ref("attachedTo", "Ljava/util/UUID;"),
        Ref("attachments", "Ljava/util/List;"),
        Ref("mutateView", "Lmage/view/MutateView;"),
        Ref("nameController", "Ljava/lang/String;"),
        Ref("nameOwner", "Ljava/lang/String;"),
        Ref("original", "Lmage/view/CardView;")
    );

    /// <summary><c>mage.view.StackAbilityView</c>, from <c>Mage.Common/src/main/java/mage/view/StackAbilityView.java</c>, which declares `serialVersionUID = 1L`.</summary>
    public static readonly JavaClassDesc StackAbilityView = Class(
        "mage.view.StackAbilityView", 0x0000000000000001,
        CardView,
        Ref("sourceCard", "Lmage/view/CardView;")
    );

    /// <summary><c>mage.view.AbilityView</c>, from <c>Mage.Common/src/main/java/mage/view/AbilityView.java</c>, which declares `serialVersionUID = 1L`.</summary>
    public static readonly JavaClassDesc AbilityView = Class(
        "mage.view.AbilityView", 0x0000000000000001,
        CardView,
        Ref("sourceCard", "Lmage/view/CardView;"),
        Ref("sourceName", "Ljava/lang/String;")
    );

    /// <summary><c>mage.view.CardsView</c>, from <c>Mage.Common/src/main/java/mage/view/CardsView.java</c>, which declares NO `serialVersionUID`, so the JVM computes it from the class shape.</summary>
    public static readonly JavaClassDesc CardsView = Class(
        "mage.view.CardsView", 0x0000000000000000,
        null
    );

    /// <summary><c>mage.view.SimpleCardsView</c>, from <c>Mage.Common/src/main/java/mage/view/SimpleCardsView.java</c>, which declares NO `serialVersionUID`, so the JVM computes it from the class shape.</summary>
    public static readonly JavaClassDesc SimpleCardsView = Class(
        "mage.view.SimpleCardsView", 0x0000000000000000,
        null
    );

    /// <summary><c>mage.view.ExileView</c>, from <c>Mage.Common/src/main/java/mage/view/ExileView.java</c>, which declares `serialVersionUID = 1L`.</summary>
    public static readonly JavaClassDesc ExileView = Class(
        "mage.view.ExileView", 0x0000000000000001,
        CardsView,
        Ref("id", "Ljava/util/UUID;"),
        Ref("name", "Ljava/lang/String;")
    );

    /// <summary><c>mage.view.RevealedView</c>, from <c>Mage.Common/src/main/java/mage/view/RevealedView.java</c>, which declares NO `serialVersionUID`, so the JVM computes it from the class shape.</summary>
    public static readonly JavaClassDesc RevealedView = Class(
        "mage.view.RevealedView", 0x0000000000000000,
        null,
        Ref("cards", "Lmage/view/CardsView;"),
        Ref("name", "Ljava/lang/String;")
    );

    /// <summary><c>mage.view.LookedAtView</c>, from <c>Mage.Common/src/main/java/mage/view/LookedAtView.java</c>, which declares NO `serialVersionUID`, so the JVM computes it from the class shape.</summary>
    public static readonly JavaClassDesc LookedAtView = Class(
        "mage.view.LookedAtView", 0x0000000000000000,
        null,
        Ref("cards", "Lmage/view/SimpleCardsView;"),
        Ref("name", "Ljava/lang/String;")
    );

    /// <summary><c>mage.view.CombatGroupView</c>, from <c>Mage.Common/src/main/java/mage/view/CombatGroupView.java</c>, which declares `serialVersionUID = 1L`.</summary>
    public static readonly JavaClassDesc CombatGroupView = Class(
        "mage.view.CombatGroupView", 0x0000000000000001,
        null,
        Prim("isBlocked", JavaFieldType.Boolean),
        Ref("attackers", "Lmage/view/CardsView;"),
        Ref("blockers", "Lmage/view/CardsView;"),
        Ref("defenderId", "Ljava/util/UUID;"),
        Ref("defenderName", "Ljava/lang/String;")
    );

    /// <summary><c>mage.view.CounterView</c>, from <c>Mage.Common/src/main/java/mage/view/CounterView.java</c>, which declares `serialVersionUID = 1L`.</summary>
    public static readonly JavaClassDesc CounterView = Class(
        "mage.view.CounterView", 0x0000000000000001,
        null,
        Prim("count", JavaFieldType.Int32),
        Ref("name", "Ljava/lang/String;")
    );

    /// <summary><c>mage.view.ManaPoolView</c>, from <c>Mage.Common/src/main/java/mage/view/ManaPoolView.java</c>, which declares `serialVersionUID = 1L`.</summary>
    public static readonly JavaClassDesc ManaPoolView = Class(
        "mage.view.ManaPoolView", 0x0000000000000001,
        null,
        Prim("black", JavaFieldType.Int32),
        Prim("blue", JavaFieldType.Int32),
        Prim("colorless", JavaFieldType.Int32),
        Prim("green", JavaFieldType.Int32),
        Prim("red", JavaFieldType.Int32),
        Prim("white", JavaFieldType.Int32)
    );

    /// <summary>
    /// <c>mage.view.UserRequestMessage</c>, from <c>Mage.Common/src/main/java/mage/view/UserRequestMessage.java</c>,
    /// which declares <c>serialVersionUID = 1L</c>.
    /// </summary>
    /// <remarks>
    /// XMage's permission dialog: a title, a sentence and up to three buttons whose
    /// <c>PlayerAction</c> is what the server expects back. Rollback is the first user; the same shape
    /// carries the "let this watcher see your hand" question.
    /// </remarks>
    public static readonly JavaClassDesc UserRequestMessage = Class(
        "mage.view.UserRequestMessage", 0x0000000000000001,
        null,
        Prim("windowSizeRatio", JavaFieldType.Double),
        Ref("button1Action", "Lmage/constants/PlayerAction;"),
        Ref("button1Text", "Ljava/lang/String;"),
        Ref("button2Action", "Lmage/constants/PlayerAction;"),
        Ref("button2Text", "Ljava/lang/String;"),
        Ref("button3Action", "Lmage/constants/PlayerAction;"),
        Ref("button3Text", "Ljava/lang/String;"),
        Ref("gameId", "Ljava/util/UUID;"),
        Ref("matchId", "Ljava/util/UUID;"),
        Ref("message", "Ljava/lang/String;"),
        Ref("relatedUserId", "Ljava/util/UUID;"),
        Ref("relatedUserName", "Ljava/lang/String;"),
        Ref("roomId", "Ljava/util/UUID;"),
        Ref("tableId", "Ljava/util/UUID;"),
        Ref("title", "Ljava/lang/String;"),
        Ref("tournamentId", "Ljava/util/UUID;")
    );

    /// <summary><c>mage.view.AbilityPickerView</c>, from <c>Mage.Common/src/main/java/mage/view/AbilityPickerView.java</c>, which declares `serialVersionUID = 1L`.</summary>
    public static readonly JavaClassDesc AbilityPickerView = Class(
        "mage.view.AbilityPickerView", 0x0000000000000001,
        null,
        Ref("choices", "Ljava/util/Map;"),
        Ref("gameView", "Lmage/view/GameView;"),
        Ref("message", "Ljava/lang/String;")
    );

    /// <summary><c>mage.view.CommanderView</c>, from <c>Mage.Common/src/main/java/mage/view/CommanderView.java</c>, which declares NO `serialVersionUID`, so the JVM computes it from the class shape.</summary>
    public static readonly JavaClassDesc CommanderView = Class(
        "mage.view.CommanderView", 0x0000000000000000,
        CardView
    );

    /// <summary><c>mage.view.EmblemView</c>, from <c>Mage.Common/src/main/java/mage/view/EmblemView.java</c>, which declares NO `serialVersionUID`, so the JVM computes it from the class shape.</summary>
    public static readonly JavaClassDesc EmblemView = Class(
        "mage.view.EmblemView", 0x0000000000000000,
        null,
        Prim("imageNumber", JavaFieldType.Int32),
        Prim("usesVariousArt", JavaFieldType.Boolean),
        Ref("cardNumber", "Ljava/lang/String;"),
        Ref("expansionSetCode", "Ljava/lang/String;"),
        Ref("id", "Ljava/util/UUID;"),
        Ref("imageFileName", "Ljava/lang/String;"),
        Ref("name", "Ljava/lang/String;"),
        Ref("playableStats", "Lmage/players/PlayableObjectStats;"),
        Ref("rules", "Ljava/util/List;")
    );

    /// <summary><c>mage.view.DungeonView</c>, from <c>Mage.Common/src/main/java/mage/view/DungeonView.java</c>, which declares NO `serialVersionUID`, so the JVM computes it from the class shape.</summary>
    public static readonly JavaClassDesc DungeonView = Class(
        "mage.view.DungeonView", 0x0000000000000000,
        null,
        Prim("imageNumber", JavaFieldType.Int32),
        Ref("expansionSetCode", "Ljava/lang/String;"),
        Ref("id", "Ljava/util/UUID;"),
        Ref("imageFileName", "Ljava/lang/String;"),
        Ref("name", "Ljava/lang/String;"),
        Ref("playableStats", "Lmage/players/PlayableObjectStats;"),
        Ref("rules", "Ljava/util/List;")
    );

    /// <summary><c>mage.view.MatchView</c>, from <c>Mage.Common/src/main/java/mage/view/MatchView.java</c>, which declares NO `serialVersionUID`, so the JVM computes it from the class shape.</summary>
    public static readonly JavaClassDesc MatchView = Class(
        "mage.view.MatchView", 0x0000000000000000,
        null,
        Prim("isTournament", JavaFieldType.Boolean),
        Prim("rated", JavaFieldType.Boolean),
        Prim("replayAvailable", JavaFieldType.Boolean),
        Ref("deckType", "Ljava/lang/String;"),
        Ref("endTime", "Ljava/util/Date;"),
        Ref("gameType", "Ljava/lang/String;"),
        Ref("games", "Ljava/util/List;"),
        Ref("matchId", "Ljava/util/UUID;"),
        Ref("matchName", "Ljava/lang/String;"),
        Ref("players", "Ljava/lang/String;"),
        Ref("result", "Ljava/lang/String;"),
        Ref("startTime", "Ljava/util/Date;"),
        Ref("tableId", "Ljava/util/UUID;")
    );

    /// <summary><c>mage.view.GameEndView</c>, from <c>Mage.Common/src/main/java/mage/view/GameEndView.java</c>, which declares NO `serialVersionUID`, so the JVM computes it from the class shape.</summary>
    public static readonly JavaClassDesc GameEndView = Class(
        "mage.view.GameEndView", 0x0000000000000000,
        null,
        Prim("loses", JavaFieldType.Int32),
        Prim("wins", JavaFieldType.Int32),
        Prim("winsNeeded", JavaFieldType.Int32),
        Prim("won", JavaFieldType.Boolean),
        Ref("additionalInfo", "Ljava/lang/String;"),
        Ref("clientPlayer", "Lmage/view/PlayerView;"),
        Ref("endTime", "Ljava/util/Date;"),
        Ref("gameInfo", "Ljava/lang/String;"),
        Ref("matchInfo", "Ljava/lang/String;"),
        Ref("matchView", "Lmage/view/MatchView;"),
        Ref("players", "Ljava/util/List;"),
        Ref("startTime", "Ljava/util/Date;")
    );

    /// <summary><c>mage.view.TableClientMessage</c>, from <c>Mage.Common/src/main/java/mage/view/TableClientMessage.java</c>, which declares `serialVersionUID = 1L`.</summary>
    public static readonly JavaClassDesc TableClientMessage = Class(
        "mage.view.TableClientMessage", 0x0000000000000001,
        null,
        Prim("flag", JavaFieldType.Boolean),
        Prim("time", JavaFieldType.Int32),
        Ref("currentTableId", "Ljava/util/UUID;"),
        Ref("deck", "Lmage/view/DeckView;"),
        Ref("gameId", "Ljava/util/UUID;"),
        Ref("parentTableId", "Ljava/util/UUID;"),
        Ref("playerId", "Ljava/util/UUID;"),
        Ref("roomId", "Ljava/util/UUID;")
    );

    /// <summary><c>mage.view.ChatMessage</c>, from <c>Mage.Common/src/main/java/mage/view/ChatMessage.java</c>, which declares `serialVersionUID = 1L`.</summary>
    public static readonly JavaClassDesc ChatMessage = Class(
        "mage.view.ChatMessage", 0x0000000000000001,
        null,
        Ref("color", "Lmage/view/ChatMessage$MessageColor;"),
        Ref("message", "Ljava/lang/String;"),
        Ref("messageType", "Lmage/view/ChatMessage$MessageType;"),
        Ref("soundToPlay", "Lmage/view/ChatMessage$SoundToPlay;"),
        Ref("time", "Ljava/util/Date;"),
        Ref("turnInfo", "Ljava/lang/String;"),
        Ref("username", "Ljava/lang/String;")
    );

    /// <summary><c>mage.view.DeckView</c>, from <c>Mage.Common/src/main/java/mage/view/DeckView.java</c>, which declares NO `serialVersionUID`, so the JVM computes it from the class shape.</summary>
    public static readonly JavaClassDesc DeckView = Class(
        "mage.view.DeckView", 0x0000000000000000,
        null,
        Ref("cards", "Lmage/view/SimpleCardsView;"),
        Ref("name", "Ljava/lang/String;"),
        Ref("sideboard", "Lmage/view/SimpleCardsView;")
    );

    /// <summary><c>mage.choices.ChoiceImpl</c>, from <c>Mage/src/main/java/mage/choices/ChoiceImpl.java</c>, which declares NO `serialVersionUID`, so the JVM computes it from the class shape.</summary>
    public static readonly JavaClassDesc ChoiceImpl = Class(
        "mage.choices.ChoiceImpl", 0x0000000000000000,
        null,
        Prim("chosenNormal", JavaFieldType.Boolean),
        Prim("chosenSpecial", JavaFieldType.Boolean),
        Prim("manaColorChoice", JavaFieldType.Boolean),
        Prim("required", JavaFieldType.Boolean),
        Prim("searchEnabled", JavaFieldType.Boolean),
        Prim("specialCanBeEmpty", JavaFieldType.Boolean),
        Prim("specialEnabled", JavaFieldType.Boolean),
        Ref("choice", "Ljava/lang/String;"),
        Ref("choiceKey", "Ljava/lang/String;"),
        Ref("choices", "Ljava/util/Set;"),
        Ref("hintData", "Ljava/util/Map;"),
        Ref("hintType", "Lmage/choices/ChoiceHintType;"),
        Ref("keyChoices", "Ljava/util/Map;"),
        Ref("message", "Ljava/lang/String;"),
        Ref("searchText", "Ljava/lang/String;"),
        Ref("sortData", "Ljava/util/Map;"),
        Ref("specialHint", "Ljava/lang/String;"),
        Ref("specialText", "Ljava/lang/String;"),
        Ref("subMessage", "Ljava/lang/String;")
    );

    /// <summary><c>mage.choices.ChoiceColor</c>, from <c>Mage/src/main/java/mage/choices/ChoiceColor.java</c>, which declares NO `serialVersionUID`, so the JVM computes it from the class shape.</summary>
    public static readonly JavaClassDesc ChoiceColor = Class(
        "mage.choices.ChoiceColor", 0x0000000000000000,
        ChoiceImpl
    );

    /// <summary><c>mage.choices.ChoiceCardType</c>, from <c>Mage/src/main/java/mage/choices/ChoiceCardType.java</c>, which declares NO `serialVersionUID`, so the JVM computes it from the class shape.</summary>
    public static readonly JavaClassDesc ChoiceCardType = Class(
        "mage.choices.ChoiceCardType", 0x0000000000000000,
        ChoiceImpl
    );

    /// <summary><c>mage.choices.ChoiceCreatureType</c>, from <c>Mage/src/main/java/mage/choices/ChoiceCreatureType.java</c>, which declares NO `serialVersionUID`, so the JVM computes it from the class shape.</summary>
    public static readonly JavaClassDesc ChoiceCreatureType = Class(
        "mage.choices.ChoiceCreatureType", 0x0000000000000000,
        ChoiceImpl
    );

    /// <summary><c>mage.choices.ChoiceLandType</c>, from <c>Mage/src/main/java/mage/choices/ChoiceLandType.java</c>, which declares NO `serialVersionUID`, so the JVM computes it from the class shape.</summary>
    public static readonly JavaClassDesc ChoiceLandType = Class(
        "mage.choices.ChoiceLandType", 0x0000000000000000,
        ChoiceImpl
    );

    /// <summary><c>mage.choices.ChoiceBasicLandType</c>, from <c>Mage/src/main/java/mage/choices/ChoiceBasicLandType.java</c>, which declares NO `serialVersionUID`, so the JVM computes it from the class shape.</summary>
    public static readonly JavaClassDesc ChoiceBasicLandType = Class(
        "mage.choices.ChoiceBasicLandType", 0x0000000000000000,
        ChoiceImpl
    );

    /// <summary><c>mage.choices.ChoicePlaneswalkerType</c>, from <c>Mage/src/main/java/mage/choices/ChoicePlaneswalkerType.java</c>, which declares NO `serialVersionUID`, so the JVM computes it from the class shape.</summary>
    public static readonly JavaClassDesc ChoicePlaneswalkerType = Class(
        "mage.choices.ChoicePlaneswalkerType", 0x0000000000000000,
        ChoiceImpl
    );

    /// <summary><c>mage.choices.ChoiceColorOrArtifact</c>, from <c>Mage/src/main/java/mage/choices/ChoiceColorOrArtifact.java</c>, which declares NO `serialVersionUID`, so the JVM computes it from the class shape.</summary>
    public static readonly JavaClassDesc ChoiceColorOrArtifact = Class(
        "mage.choices.ChoiceColorOrArtifact", 0x0000000000000000,
        ChoiceColor
    );

    /// <summary><c>mage.choices.ChoiceLeftOrRight</c>, from <c>Mage/src/main/java/mage/choices/ChoiceLeftOrRight.java</c>, which declares NO `serialVersionUID`, so the JVM computes it from the class shape.</summary>
    public static readonly JavaClassDesc ChoiceLeftOrRight = Class(
        "mage.choices.ChoiceLeftOrRight", 0x0000000000000000,
        ChoiceImpl
    );

    /// <summary><c>mage.players.PlayableObjectsList</c>, from <c>Mage/src/main/java/mage/players/PlayableObjectsList.java</c>, which declares NO `serialVersionUID`, so the JVM computes it from the class shape.</summary>
    public static readonly JavaClassDesc PlayableObjectsList = Class(
        "mage.players.PlayableObjectsList", 0x0000000000000000,
        null,
        Ref("objects", "Ljava/util/Map;")
    );

    /// <summary><c>mage.players.PlayableObjectStats</c>, from <c>Mage/src/main/java/mage/players/PlayableObjectStats.java</c>, which declares NO `serialVersionUID`, so the JVM computes it from the class shape.</summary>
    public static readonly JavaClassDesc PlayableObjectStats = Class(
        "mage.players.PlayableObjectStats", 0x0000000000000000,
        null,
        Ref("basicCastAbilities", "Ljava/util/List;"),
        Ref("basicManaAbilities", "Ljava/util/List;"),
        Ref("basicPlayAbilities", "Ljava/util/List;"),
        Ref("other", "Ljava/util/List;")
    );

    /// <summary><c>mage.players.PlayableObjectRecord</c>, from <c>Mage/src/main/java/mage/players/PlayableObjectStats.java</c>, which declares NO `serialVersionUID`, so the JVM computes it from the class shape.</summary>
    public static readonly JavaClassDesc PlayableObjectRecord = Class(
        "mage.players.PlayableObjectRecord", 0x0000000000000000,
        null,
        Ref("id", "Ljava/util/UUID;"),
        Ref("value", "Ljava/lang/String;")
    );

    /// <summary><c>mage.util.MultiAmountMessage</c>, from <c>Mage/src/main/java/mage/util/MultiAmountMessage.java</c>, which declares NO `serialVersionUID`, so the JVM computes it from the class shape.</summary>
    public static readonly JavaClassDesc MultiAmountMessage = Class(
        "mage.util.MultiAmountMessage", 0x0000000000000000,
        null,
        Prim("defaultValue", JavaFieldType.Int32),
        Prim("max", JavaFieldType.Int32),
        Prim("min", JavaFieldType.Int32),
        Ref("message", "Ljava/lang/String;")
    );

    /// <summary><c>mage.interfaces.callback.ClientCallbackMethod</c>, from <c>Mage.Common/src/main/java/mage/interfaces/callback/ClientCallbackMethod.java</c>, which is an enum class, whose descriptor Java writes with UID 0.</summary>
    public static readonly JavaClassDesc ClientCallbackMethod = EnumClass("mage.interfaces.callback.ClientCallbackMethod");

    /// <summary><c>mage.constants.PhaseStep</c>, from <c>Mage/src/main/java/mage/constants/PhaseStep.java</c>, which is an enum class, whose descriptor Java writes with UID 0.</summary>
    public static readonly JavaClassDesc PhaseStep = EnumClass("mage.constants.PhaseStep");

    /// <summary><c>mage.constants.TurnPhase</c>, from <c>Mage/src/main/java/mage/constants/TurnPhase.java</c>, which is an enum class, whose descriptor Java writes with UID 0.</summary>
    public static readonly JavaClassDesc TurnPhase = EnumClass("mage.constants.TurnPhase");

    /// <summary><c>mage.constants.Zone</c>, from <c>Mage/src/main/java/mage/constants/Zone.java</c>, which is an enum class, whose descriptor Java writes with UID 0.</summary>
    public static readonly JavaClassDesc Zone = EnumClass("mage.constants.Zone");

    /// <summary><c>mage.players.PlayerType</c>, from <c>Mage/src/main/java/mage/players/PlayerType.java</c>, which is an enum class, whose descriptor Java writes with UID 0.</summary>
    public static readonly JavaClassDesc PlayerType = EnumClass("mage.players.PlayerType");

    /// <summary><c>mage.constants.CardType</c>, from <c>Mage/src/main/java/mage/constants/CardType.java</c>, which is an enum class, whose descriptor Java writes with UID 0.</summary>
    public static readonly JavaClassDesc CardType = EnumClass("mage.constants.CardType");

    /// <summary><c>mage.constants.SuperType</c>, from <c>Mage/src/main/java/mage/constants/SuperType.java</c>, which is an enum class, whose descriptor Java writes with UID 0.</summary>
    public static readonly JavaClassDesc SuperType = EnumClass("mage.constants.SuperType");

    /// <summary><c>mage.constants.Rarity</c>, from <c>Mage/src/main/java/mage/constants/Rarity.java</c>, which is an enum class, whose descriptor Java writes with UID 0.</summary>
    public static readonly JavaClassDesc Rarity = EnumClass("mage.constants.Rarity");

    /// <summary><c>mage.constants.MageObjectType</c>, from <c>Mage/src/main/java/mage/constants/MageObjectType.java</c>, which is an enum class, whose descriptor Java writes with UID 0.</summary>
    public static readonly JavaClassDesc MageObjectType = EnumClass("mage.constants.MageObjectType");

    /// <summary><c>mage.constants.AbilityType</c>, from <c>Mage/src/main/java/mage/constants/AbilityType.java</c>, which is an enum class, whose descriptor Java writes with UID 0.</summary>
    public static readonly JavaClassDesc AbilityType = EnumClass("mage.constants.AbilityType");

    /// <summary><c>mage.choices.ChoiceHintType</c>, from <c>Mage/src/main/java/mage/choices/ChoiceHintType.java</c>, which is an enum class, whose descriptor Java writes with UID 0.</summary>
    public static readonly JavaClassDesc ChoiceHintType = EnumClass("mage.choices.ChoiceHintType");

    /// <summary>
    /// Every descriptor of this catalog with the file it was read from and whether that file declares
    /// the UID or the JVM computes it. <c>XmageJavaSourceContractTests</c> walks this list and nothing
    /// else, which is what makes an omission there visible.
    /// </summary>
    public static IReadOnlyList<XmageClassSource> Contract { get; } = new[]
    {
        ClassSource(GameClientMessage, "Mage.Common/src/main/java/mage/view/GameClientMessage.java", UidSource.Declared, null),
        ClassSource(GameView, "Mage.Common/src/main/java/mage/view/GameView.java", UidSource.Declared, null),
        ClassSource(PlayerView, "Mage.Common/src/main/java/mage/view/PlayerView.java", UidSource.Declared, null),
        ClassSource(SimpleCardView, "Mage.Common/src/main/java/mage/view/SimpleCardView.java", UidSource.Computed, null),
        ClassSource(CardView, "Mage.Common/src/main/java/mage/view/CardView.java", UidSource.Declared, "mage.view.SimpleCardView"),
        ClassSource(PermanentView, "Mage.Common/src/main/java/mage/view/PermanentView.java", UidSource.Declared, "mage.view.CardView"),
        ClassSource(StackAbilityView, "Mage.Common/src/main/java/mage/view/StackAbilityView.java", UidSource.Declared, "mage.view.CardView"),
        ClassSource(AbilityView, "Mage.Common/src/main/java/mage/view/AbilityView.java", UidSource.Declared, "mage.view.CardView"),
        ClassSource(CardsView, "Mage.Common/src/main/java/mage/view/CardsView.java", UidSource.Computed, "java.util.LinkedHashMap"),
        ClassSource(SimpleCardsView, "Mage.Common/src/main/java/mage/view/SimpleCardsView.java", UidSource.Computed, "java.util.LinkedHashMap"),
        ClassSource(ExileView, "Mage.Common/src/main/java/mage/view/ExileView.java", UidSource.Declared, "mage.view.CardsView"),
        ClassSource(RevealedView, "Mage.Common/src/main/java/mage/view/RevealedView.java", UidSource.Computed, null),
        ClassSource(LookedAtView, "Mage.Common/src/main/java/mage/view/LookedAtView.java", UidSource.Computed, null),
        ClassSource(CombatGroupView, "Mage.Common/src/main/java/mage/view/CombatGroupView.java", UidSource.Declared, null),
        ClassSource(CounterView, "Mage.Common/src/main/java/mage/view/CounterView.java", UidSource.Declared, null),
        ClassSource(ManaPoolView, "Mage.Common/src/main/java/mage/view/ManaPoolView.java", UidSource.Declared, null),
        ClassSource(AbilityPickerView, "Mage.Common/src/main/java/mage/view/AbilityPickerView.java", UidSource.Declared, null),
        ClassSource(CommanderView, "Mage.Common/src/main/java/mage/view/CommanderView.java", UidSource.Computed, "mage.view.CardView"),
        ClassSource(EmblemView, "Mage.Common/src/main/java/mage/view/EmblemView.java", UidSource.Computed, null),
        ClassSource(DungeonView, "Mage.Common/src/main/java/mage/view/DungeonView.java", UidSource.Computed, null),
        ClassSource(MatchView, "Mage.Common/src/main/java/mage/view/MatchView.java", UidSource.Computed, null),
        ClassSource(GameEndView, "Mage.Common/src/main/java/mage/view/GameEndView.java", UidSource.Computed, null),
        ClassSource(TableClientMessage, "Mage.Common/src/main/java/mage/view/TableClientMessage.java", UidSource.Declared, null),
        ClassSource(ChatMessage, "Mage.Common/src/main/java/mage/view/ChatMessage.java", UidSource.Declared, null),
        ClassSource(UserRequestMessage, "Mage.Common/src/main/java/mage/view/UserRequestMessage.java", UidSource.Declared, null),
        ClassSource(DeckView, "Mage.Common/src/main/java/mage/view/DeckView.java", UidSource.Computed, null),
        ClassSource(ChoiceImpl, "Mage/src/main/java/mage/choices/ChoiceImpl.java", UidSource.Computed, null),
        ClassSource(ChoiceColor, "Mage/src/main/java/mage/choices/ChoiceColor.java", UidSource.Computed, "mage.choices.ChoiceImpl"),
        ClassSource(ChoiceCardType, "Mage/src/main/java/mage/choices/ChoiceCardType.java", UidSource.Computed, "mage.choices.ChoiceImpl"),
        ClassSource(ChoiceCreatureType, "Mage/src/main/java/mage/choices/ChoiceCreatureType.java", UidSource.Computed, "mage.choices.ChoiceImpl"),
        ClassSource(ChoiceLandType, "Mage/src/main/java/mage/choices/ChoiceLandType.java", UidSource.Computed, "mage.choices.ChoiceImpl"),
        ClassSource(ChoiceBasicLandType, "Mage/src/main/java/mage/choices/ChoiceBasicLandType.java", UidSource.Computed, "mage.choices.ChoiceImpl"),
        ClassSource(ChoicePlaneswalkerType, "Mage/src/main/java/mage/choices/ChoicePlaneswalkerType.java", UidSource.Computed, "mage.choices.ChoiceImpl"),
        ClassSource(ChoiceColorOrArtifact, "Mage/src/main/java/mage/choices/ChoiceColorOrArtifact.java", UidSource.Computed, "mage.choices.ChoiceColor"),
        ClassSource(ChoiceLeftOrRight, "Mage/src/main/java/mage/choices/ChoiceLeftOrRight.java", UidSource.Computed, "mage.choices.ChoiceImpl"),
        ClassSource(PlayableObjectsList, "Mage/src/main/java/mage/players/PlayableObjectsList.java", UidSource.Computed, null),
        ClassSource(PlayableObjectStats, "Mage/src/main/java/mage/players/PlayableObjectStats.java", UidSource.Computed, null),
        ClassSource(PlayableObjectRecord, "Mage/src/main/java/mage/players/PlayableObjectStats.java", UidSource.Computed, null),
        ClassSource(MultiAmountMessage, "Mage/src/main/java/mage/util/MultiAmountMessage.java", UidSource.Computed, null),
        EnumSource(ClientCallbackMethod, "Mage.Common/src/main/java/mage/interfaces/callback/ClientCallbackMethod.java", "java.lang.Enum"),
        EnumSource(PhaseStep, "Mage/src/main/java/mage/constants/PhaseStep.java", "java.lang.Enum"),
        EnumSource(TurnPhase, "Mage/src/main/java/mage/constants/TurnPhase.java", "java.lang.Enum"),
        EnumSource(Zone, "Mage/src/main/java/mage/constants/Zone.java", "java.lang.Enum"),
        EnumSource(PlayerType, "Mage/src/main/java/mage/players/PlayerType.java", "java.lang.Enum"),
        EnumSource(CardType, "Mage/src/main/java/mage/constants/CardType.java", "java.lang.Enum"),
        EnumSource(SuperType, "Mage/src/main/java/mage/constants/SuperType.java", "java.lang.Enum"),
        EnumSource(Rarity, "Mage/src/main/java/mage/constants/Rarity.java", "java.lang.Enum"),
        EnumSource(MageObjectType, "Mage/src/main/java/mage/constants/MageObjectType.java", "java.lang.Enum"),
        EnumSource(AbilityType, "Mage/src/main/java/mage/constants/AbilityType.java", "java.lang.Enum"),
        EnumSource(ChoiceHintType, "Mage/src/main/java/mage/choices/ChoiceHintType.java", "java.lang.Enum"),
    };

    /// <summary>The classes the reader and the fixtures address by name, indexed for a lookup.</summary>
    public static IReadOnlyDictionary<string, XmageClassSource> ByName { get; } =
        Contract.ToDictionary(source => source.Class.Name, StringComparer.Ordinal);

    /// <summary>The name the server pushes a game message under, in the <c>gameView</c> field of a <c>GameClientMessage</c>.</summary>
    public const string GameViewClass = "mage.view.GameView";

    /// <summary>The envelope of every prompt and of a game's message line (<c>mage.view.GameClientMessage</c>).</summary>
    public const string GameClientMessageClass = "mage.view.GameClientMessage";

    /// <summary>XMage's seat view. Its name collides with TCGEngine's own <c>PlayerView</c>; M3b is the translation between them.</summary>
    public const string PlayerViewClass = "mage.view.PlayerView";

    /// <summary>The end-of-game summary a server pushes under <c>END_GAME_INFO</c>.</summary>
    public const string GameEndViewClass = "mage.view.GameEndView";

    /// <summary>The payload of <c>GAME_CHOOSE_ABILITY</c>, which is not wrapped in a <c>GameClientMessage</c>.</summary>
    public const string AbilityPickerClass = "mage.view.AbilityPickerView";

    /// <summary>The permission dialog's class name, checked rather than assumed.</summary>
    public const string UserRequestMessageClass = "mage.view.UserRequestMessage";

    /// <summary>The base class of a colour / card-type / similar choose dialog's payload.</summary>
    public const string ChoiceClass = "mage.choices.ChoiceImpl";

    /// <summary>A hidden hand: a <c>SimpleCardsView</c>, which carries no card text at all.</summary>
    public const string SimpleCardsViewClass = "mage.view.SimpleCardsView";

    /// <summary>A named exile pile: a <c>CardsView</c> with a name and an id of its own.</summary>
    public const string ExileViewClass = "mage.view.ExileView";

    /// <summary>A card on the battlefield: a <c>PermanentView</c>, which is a <c>CardView</c> plus tapped, damaged and attached state.</summary>
    public const string PermanentViewClass = "mage.view.PermanentView";

    /// <summary>A spell or ability on the stack: a <c>StackAbilityView</c>, or an <c>AbilityView</c> for a triggered ability.</summary>
    public static readonly IReadOnlyList<string> StackViewClasses =
        new[] { "mage.view.StackAbilityView", "mage.view.AbilityView", "mage.view.CardView" };

    /// <summary>The map class XMage sends a zone as: a <c>LinkedHashMap</c> subclass whose source is in the JDK, not this clone.</summary>
    public const string CardsViewClass = "mage.view.CardsView";

    /// <summary>Whether a pushed class name is one this catalog describes completely.</summary>
    public static bool IsKnown(string className) => ByName.ContainsKey(className);

    private static JavaClassDesc Class(string name, ulong serialVersionUid, JavaClassDesc? super,
        params JavaFieldDesc[] fields)
        => new(name, serialVersionUid, JavaClassFlag.Serializable, fields, super);

    private static JavaClassDesc EnumClass(string name)
        => JavaClassDesc.EnumClass(name, XmageClasses.JavaEnum);

    private static JavaFieldDesc Prim(string name, char typeCode) => new(typeCode, name);

    private static JavaFieldDesc Ref(string name, string typeName) => new(JavaFieldType.Object, name, typeName);

    private static JavaFieldDesc Arr(string name, string typeName) => new(JavaFieldType.Array, name, typeName);

    private static XmageClassSource ClassSource(JavaClassDesc cls, string sourcePath, UidSource uid, string? superName)
        => new(cls, sourcePath, uid, superName, EnumClass: false);

    private static XmageClassSource EnumSource(JavaClassDesc cls, string sourcePath, string? superName)
        => new(cls, sourcePath, UidSource.Declared, superName, EnumClass: true);
}

/// <summary>Whether a Java class states its own serialization UID, or leaves it to the JVM.</summary>
public enum UidSource
{
    /// <summary>The source has a <c>private static final long serialVersionUID</c>, so the number is knowable.</summary>
    Declared,

    /// <summary>The source has none, so the JVM computes the UID from the class's shape and no client can state it.</summary>
    Computed,
}

/// <summary>
/// One entry of the game-class catalog: the descriptor the bridge reads or synthesizes by, plus the
/// Java file it came from, so the contract test can be re-derived instead of trusted.
/// </summary>
/// <param name="Class">The descriptor: name, UID, flags, declared fields and C# superclass.</param>
/// <param name="SourcePath">The path of the Java source, relative to <c>scratch/xmage-bridge/mage-src</c>.</param>
/// <param name="Uid">Whether that source declares the UID.</param>
/// <param name="SuperName">The superclass as the source spells it, which may be a JDK class this catalog cannot describe.</param>
/// <param name="EnumClass">Whether Java writes this class as an enum (UID 0, flags 0x12, under <c>java.lang.Enum</c>).</param>
public sealed record XmageClassSource(
    JavaClassDesc Class,
    string SourcePath,
    UidSource Uid,
    string? SuperName,
    bool EnumClass);
