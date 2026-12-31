using System.Text;

namespace TCGEngine.XMage;

/// <summary>
/// The classes the bridge writes to an XMage server, with the name, serialization UID, flags and
/// declared field list each one must be written with.
///
/// WHERE THESE NUMBERS COME FROM. Every entry is a line of
/// <c>tests/fixtures/xmage/xmage-java-classes.txt</c> - the schema the reference client
/// (<c>scratch/xmage-bridge/xmage-rust</c>, <c>jwrite.rs:protocol_schema</c>) prints for the XMage
/// release its protocol version speaks - and the UIDs are not decoration: the server refuses a class
/// whose UID or field list differs from the one it has, so a wrong digit here is a call that never
/// arrives. <c>XmageClassContractTests</c> compares this catalog with that file line by line, which
/// is what makes the copy verifiable rather than plausible.
///
/// WHY THE LIST IS KEPT HERE INSTEAD OF BESIDE EACH CALL. The field order is part of the wire format
/// (Java writes declared fields in the order its descriptor lists them, superclass first), and the
/// same class is written from several calls - <c>InvokerLocator</c> from the connect and the callback
/// registration, <c>DeckCardLists</c> from joining and from starting a match. Two copies of a field
/// list would be two chances to disagree with a server that does not explain itself.
///
/// WHAT IS NOT HERE. Enum constant names: the writer takes a constant as a string, so the choice of
/// <c>PlayerAction.PASS_PRIORITY_UNTIL_NEXT_TURN</c> belongs to whoever decides what a player meant,
/// not to a table of wire types. And the classes only the server ever sends - <c>mage.view.TableView</c>
/// and friends - are read by name from the stream and need no descriptor here; their UIDs came from
/// the capture and several of them are pinned to 1 or 2 by XMage itself.
/// </summary>
public static class XmageClasses
{
    /// <summary>
    /// The superclass every Java enum is written under. UID 0, no fields, and flags 0x12 - the enum
    /// bit is set on it as well as on its subclasses, which is how the contract file lists it and how
    /// the server writes it (<c>class java.lang.Enum 0000000000000000 18 -</c>).
    /// </summary>
    public static readonly JavaClassDesc JavaEnum = new(
        "java.lang.Enum", 0, JavaClassFlag.Serializable | JavaClassFlag.Enum, Array.Empty<JavaFieldDesc>());

    /// <summary>
    /// The descriptor of a <c>byte[]</c>. The class contract file has no entry for it, because the
    /// reference client never writes one; this UID is read straight out of the server's own bytes -
    /// <c>tests/fixtures/xmage/2026-12-11-beta/wire_server_005718_3_p17179.bin</c> writes
    /// <c>class [B acf317f8060854e0</c> for the payload of a <c>ZippedObjectImpl</c>.
    /// </summary>
    public static readonly JavaClassDesc ByteArray = Serializable("[B", 0xACF317F8060854E0);

    public static readonly JavaClassDesc InvocationRequest = Serializable(
        "org.jboss.remoting.InvocationRequest", 0xA2BE531645D79C37,
        Ref("arg", "Ljava/lang/Object;"),
        Ref("locator", "Lorg/jboss/remoting/InvokerLocator;"),
        Ref("requestPayload", "Ljava/util/Map;"),
        Ref("returnPayload", "Ljava/util/Map;"),
        Ref("sessionId", "Ljava/lang/String;"),
        Ref("subsystem", "Ljava/lang/String;"));

    public static readonly JavaClassDesc InvocationResponse = Serializable(
        "org.jboss.remoting.InvocationResponse", 0x12619533746DE295,
        Prim("isException", JavaFieldType.Boolean),
        Ref("payload", "Ljava/util/Map;"),
        Ref("result", "Ljava/lang/Object;"),
        Ref("sessionId", "Ljava/lang/String;"));

    public static readonly JavaClassDesc RemoteInvocation = Serializable(
        "org.jboss.remoting.invocation.RemoteInvocation", 0xB4C7C3284A38B7C4,
        Ref("methodName", "Ljava/lang/String;"),
        Arr("params", "[Ljava/lang/Object;"));

    /// <summary>A remoting-internal call (<c>addListener</c>, <c>getSecondaryInvokerLocator</c>): the invocation's own fields only.</summary>
    public static readonly JavaClassDesc InternalInvocation = new(
        "org.jboss.remoting.invocation.InternalInvocation", 0x247E6A9D8A5C88E0,
        JavaClassFlag.Serializable, Array.Empty<JavaFieldDesc>(), RemoteInvocation);

    /// <summary>The shape every XMage game call travels in: a method name, its parameters, and their declared type names.</summary>
    public static readonly JavaClassDesc NameBasedInvocation = new(
        "org.jboss.remoting.invocation.NameBasedInvocation", 0xA5B1E8E135D3A1C9,
        JavaClassFlag.Serializable,
        new[] { Arr("sig", "[Ljava/lang/String;") },
        RemoteInvocation);

    public static readonly JavaClassDesc InvokerLocator = Serializable(
        "org.jboss.remoting.InvokerLocator", 0xBAEBEF030B02BBA7,
        Prim("port", JavaFieldType.Int32),
        Ref("connectHomes", "Ljava/util/ArrayList;"),
        Ref("homeInUse", "Lorg/jboss/remoting/Home;"),
        Ref("homes", "Ljava/util/ArrayList;"),
        Ref("host", "Ljava/lang/String;"),
        Ref("originalURL", "Ljava/lang/String;"),
        Ref("parameters", "Ljava/util/Map;"),
        Ref("path", "Ljava/lang/String;"),
        Ref("protocol", "Ljava/lang/String;"),
        Ref("query", "Ljava/lang/String;"),
        Ref("uri", "Ljava/lang/String;"));

    public static readonly JavaClassDesc Home = Serializable(
        "org.jboss.remoting.Home", 0x72BD33E8B854D433,
        Prim("port", JavaFieldType.Int32),
        Ref("host", "Ljava/lang/String;"));

    /// <summary>The lease the server keeps a session alive by. See the <c>$PING$</c> messages of the client capture.</summary>
    public static readonly JavaClassDesc ClientHolder = Serializable(
        "org.jboss.remoting.ClientHolder", 0x8600BF194D3D389C,
        Prim("leasePeriod", JavaFieldType.Int64),
        Ref("config", "Ljava/util/Map;"),
        Ref("sessionId", "Ljava/lang/String;"));

    /// <summary>
    /// A <c>java.util.HashMap</c>, and the reason the flag matters: with <c>writeObject</c> the map
    /// writes its own payload after these two fields, and on this wire that payload is a block chunk
    /// holding the bucket count and the entry count - eight bytes, not the twelve a reading of the
    /// JDK source might suggest. Evidence: the maps in
    /// <c>tests/fixtures/xmage/2026-12-11-beta/wire_server_005718_1_p17171.bin</c> are written as
    /// <c>loadFactor</c> 0.75f, <c>threshold</c> 12, then <c>77 08 00000010 00000001</c>, then the one
    /// entry; the reference writer emits the same eight bytes (<c>jwrite.rs:424-439</c>).
    /// </summary>
    public static readonly JavaClassDesc HashMap = WithWriteObject(
        "java.util.HashMap", 0x0507DAC1C31660D1,
        Prim("loadFactor", JavaFieldType.Float),
        Prim("threshold", JavaFieldType.Int32));

    /// <summary>A <c>java.util.ArrayList</c>: its declared <c>size</c>, then block data with that count again, then the elements.</summary>
    public static readonly JavaClassDesc ArrayList = WithWriteObject(
        "java.util.ArrayList", 0x7881D21D99C7619D,
        Prim("size", JavaFieldType.Int32));

    /// <summary>A <c>java.util.HashSet</c>: no declared fields, and its payload is capacity, load factor, size, then the elements.</summary>
    public static readonly JavaClassDesc HashSet = WithWriteObject("java.util.HashSet", 0xBA44859596B8B734);

    /// <summary>The shared empty set, which is what XMage sends for an empty <c>bannedUsers</c> and friends.</summary>
    public static readonly JavaClassDesc EmptySet = Serializable("java.util.Collections$EmptySet", 0x15F5721DB403CB28);

    public static readonly JavaClassDesc StringArray = Serializable("[Ljava.lang.String;", 0xADD256E7E91D7B47);

    public static readonly JavaClassDesc ObjectArray = Serializable("[Ljava.lang.Object;", 0x90CE589F1073296C);

    public static readonly JavaClassDesc Uuid = Serializable(
        "java.util.UUID", 0xBC9903F7986D852F,
        Prim("leastSigBits", JavaFieldType.Int64),
        Prim("mostSigBits", JavaFieldType.Int64));

    public static readonly JavaClassDesc MageVersion = Serializable(
        "mage.utils.MageVersion", 0xAE80B8064EEE7C19,
        Prim("major", JavaFieldType.Int32),
        Prim("minor", JavaFieldType.Int32),
        Prim("release", JavaFieldType.Int32),
        Ref("buildTime", "Ljava/lang/String;"),
        Ref("releaseInfo", "Ljava/lang/String;"));

    public static readonly JavaClassDesc UserData = Serializable(
        "mage.players.net.UserData", 0x5018EBBCBF54A116,
        Prim("allowRequestShowHandCards", JavaFieldType.Boolean),
        Prim("askMoveToGraveOrder", JavaFieldType.Boolean),
        Prim("autoOrderTrigger", JavaFieldType.Boolean),
        Prim("autoTargetLevel", JavaFieldType.Int32),
        Prim("avatarId", JavaFieldType.Int32),
        Prim("confirmEmptyManaPool", JavaFieldType.Boolean),
        Prim("constructedRating", JavaFieldType.Int32),
        Prim("generalRating", JavaFieldType.Int32),
        Prim("groupId", JavaFieldType.Int32),
        Prim("limitedRating", JavaFieldType.Int32),
        Prim("manaPoolAutomatic", JavaFieldType.Boolean),
        Prim("manaPoolAutomaticRestricted", JavaFieldType.Boolean),
        Prim("matchQuitRatio", JavaFieldType.Int32),
        Prim("passPriorityActivation", JavaFieldType.Boolean),
        Prim("passPriorityCast", JavaFieldType.Boolean),
        Prim("tourneyQuitRatio", JavaFieldType.Int32),
        Prim("useFirstManaAbility", JavaFieldType.Boolean),
        Prim("useSameSettingsForReplacementEffects", JavaFieldType.Boolean),
        Ref("flagName", "Ljava/lang/String;"),
        Ref("matchHistory", "Ljava/lang/String;"),
        Ref("requestedHandPlayersList", "Ljava/util/Map;"),
        Ref("tourneyHistory", "Ljava/lang/String;"),
        Ref("userIdStr", "Ljava/lang/String;"),
        Ref("userSkipPrioritySteps", "Lmage/players/net/UserSkipPrioritySteps;"));

    public static readonly JavaClassDesc UserSkipPrioritySteps = Serializable(
        "mage.players.net.UserSkipPrioritySteps", 0xBAE510F8D968AF8D,
        Prim("stopOnAllEndPhases", JavaFieldType.Boolean),
        Prim("stopOnAllMainPhases", JavaFieldType.Boolean),
        Prim("stopOnDeclareAttackers", JavaFieldType.Boolean),
        Prim("stopOnDeclareBlockersWithAnyPermanents", JavaFieldType.Boolean),
        Prim("stopOnDeclareBlockersWithZeroPermanents", JavaFieldType.Boolean),
        Prim("stopOnStackNewObjects", JavaFieldType.Boolean),
        Ref("opponentTurn", "Lmage/players/net/SkipPrioritySteps;"),
        Ref("yourTurn", "Lmage/players/net/SkipPrioritySteps;"));

    public static readonly JavaClassDesc SkipPrioritySteps = Serializable(
        "mage.players.net.SkipPrioritySteps", 0x4C349AB0F97BFAFD,
        Prim("beforeCombat", JavaFieldType.Boolean),
        Prim("draw", JavaFieldType.Boolean),
        Prim("endOfCombat", JavaFieldType.Boolean),
        Prim("endOfTurn", JavaFieldType.Boolean),
        Prim("main1", JavaFieldType.Boolean),
        Prim("main2", JavaFieldType.Boolean),
        Prim("upkeep", JavaFieldType.Boolean));

    public static readonly JavaClassDesc PlayerAction = EnumClass("mage.constants.PlayerAction");

    public static readonly JavaClassDesc ManaType = EnumClass("mage.constants.ManaType");

    public static readonly JavaClassDesc DraftTimingOption = EnumClass("mage.game.draft.DraftOptions$TimingOption");

    public static readonly JavaClassDesc TournamentOptions = Serializable(
        "mage.game.tournament.TournamentOptions", 0xD7D69A702F319570,
        Prim("minimumRating", JavaFieldType.Int32),
        Prim("numberRounds", JavaFieldType.Int32),
        Prim("planeChase", JavaFieldType.Boolean),
        Prim("quitRatio", JavaFieldType.Int32),
        Prim("watchingAllowed", JavaFieldType.Boolean),
        Ref("limitedOptions", "Lmage/game/tournament/LimitedOptions;"),
        Ref("matchOptions", "Lmage/game/match/MatchOptions;"),
        Ref("name", "Ljava/lang/String;"),
        Ref("password", "Ljava/lang/String;"),
        Ref("playerTypes", "Ljava/util/List;"),
        Ref("tournamentType", "Ljava/lang/String;"));

    public static readonly JavaClassDesc LimitedOptions = Serializable(
        "mage.game.tournament.LimitedOptions", 0x21D2D168AFF0FFCF,
        Prim("constructionTime", JavaFieldType.Int32),
        Prim("isJumpstart", JavaFieldType.Boolean),
        Prim("isRandom", JavaFieldType.Boolean),
        Prim("isReshuffled", JavaFieldType.Boolean),
        Prim("isRichMan", JavaFieldType.Boolean),
        Prim("numberBoosters", JavaFieldType.Int32),
        Ref("cubeFromDeck", "Lmage/cards/decks/Deck;"),
        Ref("draftCube", "Lmage/game/draft/DraftCube;"),
        Ref("draftCubeName", "Ljava/lang/String;"),
        Ref("jumpstartPacks", "Ljava/lang/String;"),
        Ref("sets", "Ljava/util/List;"));

    public static readonly JavaClassDesc DraftOptions = new(
        "mage.game.draft.DraftOptions", 0x74B606F6A63FBCEB,
        JavaClassFlag.Serializable,
        new[] { Ref("timing", "Lmage/game/draft/DraftOptions$TimingOption;") },
        LimitedOptions);

    public static readonly JavaClassDesc PlayerType = EnumClass("mage.players.PlayerType");

    public static readonly JavaClassDesc MultiplayerAttackOption = EnumClass("mage.constants.MultiplayerAttackOption");

    public static readonly JavaClassDesc RangeOfInfluence = EnumClass("mage.constants.RangeOfInfluence");

    public static readonly JavaClassDesc MatchBufferTime = EnumClass("mage.constants.MatchBufferTime");

    public static readonly JavaClassDesc MatchTimeLimit = EnumClass("mage.constants.MatchTimeLimit");

    public static readonly JavaClassDesc SkillLevel = EnumClass("mage.constants.SkillLevel");

    public static readonly JavaClassDesc MulliganType = EnumClass("mage.game.mulligan.MulliganType");

    /// <summary>A boxed <c>java.lang.Boolean</c>. The server answers most calls with one of these.</summary>
    public static readonly JavaClassDesc Boolean = Serializable(
        "java.lang.Boolean", 0xCD207280D59CFAEE,
        Prim("value", JavaFieldType.Boolean));

    /// <summary>The superclass of every boxed number.</summary>
    public static readonly JavaClassDesc Number = Serializable("java.lang.Number", 0x86AC951D0B94E08B);

    /// <summary>A boxed <c>java.lang.Integer</c>.</summary>
    public static readonly JavaClassDesc Integer = new(
        "java.lang.Integer", 0x12E2A0A4F7818738,
        JavaClassFlag.Serializable,
        new[] { Prim("value", JavaFieldType.Int32) },
        Number);

    public static readonly JavaClassDesc MatchOptions = Serializable(
        "mage.game.match.MatchOptions", 0xA52B0CE5E5F1CC4A,
        Prim("customStartHandSize", JavaFieldType.Int32),
        Prim("customStartHandSizeEnabled", JavaFieldType.Boolean),
        Prim("customStartLife", JavaFieldType.Int32),
        Prim("customStartLifeEnabled", JavaFieldType.Boolean),
        Prim("edhPowerLevel", JavaFieldType.Int32),
        Prim("freeMulligans", JavaFieldType.Int32),
        Prim("limited", JavaFieldType.Boolean),
        Prim("minimumRating", JavaFieldType.Int32),
        Prim("multiPlayer", JavaFieldType.Boolean),
        Prim("planeChase", JavaFieldType.Boolean),
        Prim("quitRatio", JavaFieldType.Int32),
        Prim("rated", JavaFieldType.Boolean),
        Prim("rollbackTurnsAllowed", JavaFieldType.Boolean),
        Prim("spectatorsAllowed", JavaFieldType.Boolean),
        Prim("winsNeeded", JavaFieldType.Int32),
        Ref("attackOption", "Lmage/constants/MultiplayerAttackOption;"),
        Ref("bannedUsers", "Ljava/util/Set;"),
        Ref("deckType", "Ljava/lang/String;"),
        Ref("gameType", "Ljava/lang/String;"),
        Ref("globalEmblemCards", "Ljava/util/Collection;"),
        Ref("matchBufferTime", "Lmage/constants/MatchBufferTime;"),
        Ref("matchTimeLimit", "Lmage/constants/MatchTimeLimit;"),
        Ref("mulliganType", "Lmage/game/mulligan/MulliganType;"),
        Ref("name", "Ljava/lang/String;"),
        Ref("password", "Ljava/lang/String;"),
        Ref("perPlayerEmblemCards", "Ljava/util/Collection;"),
        Ref("playerTypes", "Ljava/util/List;"),
        Ref("range", "Lmage/constants/RangeOfInfluence;"),
        Ref("skillLevel", "Lmage/constants/SkillLevel;"));

    /// <summary>The deck a player hands over when joining or starting: cards and sideboard, as lists.</summary>
    public static readonly JavaClassDesc DeckCardLists = Serializable(
        "mage.cards.decks.DeckCardLists", 0xAA8EA37A265D91BB,
        Ref("author", "Ljava/lang/String;"),
        Ref("cardLayout", "Lmage/cards/decks/DeckCardLayout;"),
        Ref("cards", "Ljava/util/List;"),
        Ref("name", "Ljava/lang/String;"),
        Ref("sideboard", "Ljava/util/List;"),
        Ref("sideboardLayout", "Lmage/cards/decks/DeckCardLayout;"));

    public static readonly JavaClassDesc DeckCardInfo = Serializable(
        "mage.cards.decks.DeckCardInfo", 0xEFDB51FA76AAA5AC,
        Prim("amount", JavaFieldType.Int32),
        Ref("cardName", "Ljava/lang/String;"),
        Ref("cardNumber", "Ljava/lang/String;"),
        Ref("setCode", "Ljava/lang/String;"));

    /// <summary>
    /// A cube deck. Marked partial in the contract file: the client writes only the fields it needs
    /// and Java on the receiving side gives the rest their defaults.
    /// </summary>
    public static readonly JavaClassDesc Deck = Partial("mage.cards.decks.Deck", 0x6985463C8C0AB94F,
        Ref("cards", "Ljava/util/Set;"),
        Ref("name", "Ljava/lang/String;"),
        Ref("sideboard", "Ljava/util/Set;"));

    public static readonly JavaClassDesc MageObject = Partial("mage.MageObjectImpl", 0xCDD0DB8936C086CD,
        Ref("cardNumber", "Ljava/lang/String;"),
        Ref("expansionSetCode", "Ljava/lang/String;"),
        Ref("name", "Ljava/lang/String;"),
        Ref("objectId", "Ljava/util/UUID;"));

    public static readonly JavaClassDesc CardImpl = new(
        "mage.cards.CardImpl", 0x0000000000000001,
        JavaClassFlag.Serializable, Array.Empty<JavaFieldDesc>(), MageObject)
    { IsPartial = true };

    public static readonly JavaClassDesc MockCard = new(
        "mage.cards.mock.MockCard", 0xE44AA23762C631FE,
        JavaClassFlag.Serializable, Array.Empty<JavaFieldDesc>(), CardImpl)
    { IsPartial = true };

    /// <summary>
    /// Every class of this catalog, in the order the contract file lists them, which is the order
    /// <see cref="ProtocolSchema"/> prints and the order the tests compare.
    /// </summary>
    public static IReadOnlyList<JavaClassDesc> Written { get; } = new[]
    {
        InvocationRequest, InvocationResponse, RemoteInvocation, InternalInvocation, NameBasedInvocation,
        InvokerLocator, Home, ClientHolder, HashMap, ArrayList, StringArray, ObjectArray, Uuid,
        MageVersion, UserData, UserSkipPrioritySteps, SkipPrioritySteps, JavaEnum, PlayerAction, ManaType,
        DraftTimingOption, TournamentOptions, LimitedOptions, DraftOptions, PlayerType,
        MultiplayerAttackOption, RangeOfInfluence, MatchBufferTime, MatchTimeLimit, SkillLevel,
        MulliganType, Boolean, Number, Integer, EmptySet, MatchOptions, DeckCardLists, DeckCardInfo,
        Deck, MageObject, CardImpl, MockCard, HashSet,
    };

    // 1.4.64 gave these three an explicit serialVersionUID = 1L and changed nothing else about them.
    private static readonly Dictionary<string, JavaClassDesc> PinnedSettings =
        new[] { UserData, UserSkipPrioritySteps, SkipPrioritySteps }
            .ToDictionary(cls => cls.Name, cls => cls.WithUid(1), StringComparer.Ordinal);

    /// <summary>
    /// <paramref name="cls"/> as a server of <paramref name="version"/> declares it. The catalog above is
    /// <see cref="XmageWireVersion.Oldest"/>; a later release differs in the classes named here and in no other.
    /// </summary>
    public static JavaClassDesc In(XmageWireVersion version, JavaClassDesc cls)
        => version.PinsSettings && PinnedSettings.TryGetValue(cls.Name, out var pinned) ? pinned : cls;

    /// <summary>The whole catalog as a server of <paramref name="version"/> declares it.</summary>
    public static IReadOnlyList<JavaClassDesc> WrittenFor(XmageWireVersion version)
        => Written.Select(cls => In(version, cls)).ToArray();

    /// <summary>
    /// The catalog as text, in the format of <c>tests/fixtures/xmage/xmage-java-classes.txt</c>:
    /// one <c>class</c> line per class, an optional <c>partial</c> line, then one <c>field</c> line
    /// per declared field. The <c>sends</c> lines of that file are not produced here, because this
    /// catalog deliberately does not know the enum constants a player's choice maps to (see the type
    /// summary), and the test compares everything except them.
    /// </summary>
    public static string ProtocolSchema()
    {
        var text = new StringBuilder();
        foreach (var cls in Written)
        {
            text.Append("class ").Append(cls.Name).Append(' ')
                .Append(cls.SerialVersionUid.ToString("x16")).Append(' ')
                .Append(cls.Flags).Append(' ')
                .Append(cls.SuperClass?.Name ?? "-").Append('\n');
            if (cls.IsPartial) text.Append("partial\n");
            foreach (var field in cls.Fields)
            {
                text.Append("field ").Append(field.Name).Append(' ').Append(FieldSignature(field)).Append('\n');
            }
        }

        return text.ToString();
    }

    /// <summary>The field's type as the contract file writes it: <c>Z</c>, <c>I</c>, <c>Ljava/lang/String;</c>, <c>[Ljava/lang/Object;</c>.</summary>
    public static string FieldSignature(JavaFieldDesc field) => field.TypeCode switch
    {
        JavaFieldType.Object or JavaFieldType.Array => field.TypeName
            ?? throw new JavaStreamException($"field '{field.Name}' has no type name"),
        _ => field.TypeCode.ToString(),
    };

    private static JavaClassDesc Serializable(string name, ulong uid, params JavaFieldDesc[] fields)
        => JavaClassDesc.Serializable(name, uid, fields);

    private static JavaClassDesc WithWriteObject(string name, ulong uid, params JavaFieldDesc[] fields)
        => JavaClassDesc.WithWriteObject(name, uid, fields);

    private static JavaClassDesc EnumClass(string name) => JavaClassDesc.EnumClass(name, JavaEnum);

    /// <summary>A class the client writes with only some of its fields, as the contract file marks them.</summary>
    private static JavaClassDesc Partial(string name, ulong uid, params JavaFieldDesc[] fields)
        => new(name, uid, JavaClassFlag.Serializable, fields) { IsPartial = true };

    private static JavaFieldDesc Prim(string name, char typeCode) => new(typeCode, name);

    private static JavaFieldDesc Ref(string name, string typeName) => new(JavaFieldType.Object, name, typeName);

    private static JavaFieldDesc Arr(string name, string typeName) => new(JavaFieldType.Array, name, typeName);
}
