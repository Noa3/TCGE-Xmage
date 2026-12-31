namespace TCGEngine.XMage;

/// <summary>
/// The writer side of a game: how a player's answer to an XMage prompt is put on the wire.
///
/// THE ANSWER IS NOT A CHOICE OBJECT. This is the one place where the Java source contradicts the
/// obvious design, so the evidence is spelled out. A prompt travels outward as one of five typed
/// calls on the <c>MageServer</c> interface
/// (<c>scratch/xmage-bridge/mage-src/Mage.Common/src/main/java/mage/interfaces/MageServer.java:111-127</c>):
/// <code>
/// void sendPlayerUUID    (UUID gameId, String sessionId, UUID data);
/// void sendPlayerString  (UUID gameId, String sessionId, String data);
/// void sendPlayerBoolean (UUID gameId, String sessionId, Boolean data);
/// void sendPlayerInteger (UUID gameId, String sessionId, Integer data);
/// void sendPlayerManaType(UUID gameId, UUID playerId, String sessionId, ManaType data);
/// void sendPlayerAction  (PlayerAction playerAction, UUID gameId, String sessionId, Object data);
/// </code>
/// and on the server each of them writes exactly one response slot of the waiting player
/// (<c>Mage.Server/src/main/java/mage/server/game/GameSessionPlayer.java:178-196</c>:
/// <c>setResponseUUID</c>, <c>setResponseString</c>, <c>setResponseBoolean</c>,
/// <c>setResponseInteger</c>, <c>setResponseManaType</c>). The reference client answers every dialog
/// through that same set (<c>scratch/xmage-bridge/xmage-rust/src/client.rs:683-795</c>).
///
/// WHY THAT MATTERS FOR A WRITER. <c>mage.choices.ChoiceImpl</c> and all of its subclasses declare no
/// <c>serialVersionUID</c> (<c>Mage/src/main/java/mage/choices/ChoiceImpl.java:20</c> and siblings), so
/// their UID is computed by the JVM from the class's shape and no client can state it from source -
/// writing one would be guessing, and a wrong UID is a refused call rather than an error message.
/// <see cref="XmageGameClasses"/> therefore lists the choice classes as read-side entries with
/// <see cref="UidSource.Computed"/>, and this file writes only values whose classes the bridge can
/// state exactly: <c>java.util.UUID</c>, <c>java.lang.Boolean</c>, <c>java.lang.Integer</c>,
/// <c>java.lang.String</c>, and the two enum classes <c>mage.constants.ManaType</c> and
/// <c>mage.constants.PlayerAction</c>, all from
/// <c>tests/fixtures/xmage/xmage-java-classes.txt</c> and checked against the capture by
/// <c>XmageClassContractTests</c> and against the Java source by
/// <c>XmageJavaSourceContractTests</c>.
///
/// WHAT EACH PROMPT IS ANSWERED WITH — the mapping the reference client implements
/// (<c>xmage-rust/src/game.rs:467-554</c>), restated here as a table a bridge can consult:
/// <list type="table">
///   <item><c>GAME_ASK</c> (and the mulligan question) → <see cref="XmageAnswer.YesNo"/>, so
///   <c>sendPlayerBoolean</c>;</item>
///   <item><c>GAME_TARGET</c> → one <c>sendPlayerUUID</c> per chosen object; a null UUID
///   (<see cref="XmageAnswer.Refresh"/>) makes XMage ask again with the list as it now is;</item>
///   <item><c>GAME_SELECT</c> → <c>sendPlayerUUID</c> per selection, and the integer 0 for "done";</item>
///   <item><c>GAME_PLAY_MANA</c> → <c>sendPlayerManaType</c> (a colour), <c>sendPlayerUUID</c> to
///   play the object itself, or a boolean false to cancel the payment
///   (<c>HumanPlayer.playManaHandling</c>); <c>GAME_PLAY_XMANA</c> adds a boolean true to confirm;</item>
///   <item><c>GAME_CHOOSE_ABILITY</c> → <c>sendPlayerUUID</c> of the ability's id;</item>
///   <item><c>GAME_CHOOSE_PILE</c> → <c>sendPlayerBoolean</c>: true is the first pile, false the second;</item>
///   <item><c>GAME_CHOOSE_CHOICE</c> → <c>sendPlayerString</c> with the row's key (or the string itself
///   for a bare choice); null cancels; a <c>#</c> prefix marks the special answer;</item>
///   <item><c>GAME_GET_AMOUNT</c> → <c>sendPlayerInteger</c>;</item>
///   <item><c>GAME_GET_MULTI_AMOUNT</c> → <c>sendPlayerString</c> with one number per row, separated by
///   spaces, which is the form XMage splits on
///   (<c>xmage-rust/src/game.rs:538-552</c>).</item>
/// </list>
/// </summary>
public static class XmageChoices
{
    /// <summary>The prefix that marks a choice dialog's special answer (<c>xmage-rust/src/game.rs:523-529</c>).</summary>
    public const string SpecialPrefix = "#";

    /// <summary>The parameter type names a <c>NameBasedInvocation</c> must declare for the game calls.</summary>
    public static class Signature
    {
        public const string Uuid = "java.util.UUID";
        public const string String = "java.lang.String";
        public const string Boolean = "java.lang.Boolean";
        public const string Integer = "java.lang.Integer";
        public const string Object = "java.lang.Object";
        public const string ManaType = "mage.constants.ManaType";
        public const string PlayerAction = "mage.constants.PlayerAction";
    }

    /// <summary>
    /// The call that answers a prompt, with its parameters already typed.
    /// </summary>
    /// <remarks>
    /// The signatures are the <c>MageServer</c> declaration's parameter types, not the runtime types:
    /// the interface says <c>Boolean</c> and <c>Integer</c>, so a bare primitive in the signature would
    /// be a different overload on the server's side.
    /// </remarks>
    public static XmageGameCall Answer(this XmagePrompt prompt, XmageAnswer answer, Guid gameId, string sessionId)
    {
        if (prompt.Kind == XmagePromptKind.Unmapped)
        {
            throw new XmageUnmappedPromptException(
                prompt.Method, "the answer this build would send is undefined, so nothing goes out");
        }

        if (!Answers(prompt.Kind).Contains(answer.Method))
        {
            throw new XmageProtocolException(
                $"a {prompt.Kind} prompt is answered with {string.Join(" or ", Answers(prompt.Kind))}, "
                + $"not with {answer.Method}");
        }

        if (!Accepts(prompt, answer))
        {
            throw new XmageProtocolException(
                $"{answer.describe()} is not a legal answer to this prompt: {DescribeLimits(prompt)}");
        }

        return answer.Method switch
        {
            "sendPlayerManaType" => new XmageGameCall(
                "sendPlayerManaType",
                new[]
                {
                    XmageCalls.UuidArgument(gameId),
                    XmageCalls.UuidArgument(answer.ManaHolder ?? gameId),
                    XmageCalls.StringArgument(sessionId),
                    (XmageCalls.Enumerate(XmageClasses.ManaType, answer.ManaTypeConstant!), Signature.ManaType),
                }),
            _ => new XmageGameCall(
                answer.Method,
                new[]
                {
                    XmageCalls.UuidArgument(gameId),
                    XmageCalls.StringArgument(sessionId),
                    answer.ToArgument(),
                }),
        };
    }

    /// <summary>
    /// Every <c>MageServer</c> method a prompt kind accepts. Most kinds take exactly one; a mana prompt
    /// takes a colour (<c>sendPlayerManaType</c>) or the object to tap
    /// (<c>sendPlayerUUID</c>), which is what the reference client offers for
    /// <c>GAME_PLAY_MANA</c> (<c>xmage-rust/src/game.rs:484-498</c>), or a boolean, which cancels the
    /// payment (<c>HumanPlayer.playManaHandling</c>: "cancel"), and a select prompt also takes the
    /// integer 0 as "done".
    /// </summary>
    public static IReadOnlySet<string> Answers(XmagePromptKind kind) => kind switch
    {
        XmagePromptKind.PlayMana => new HashSet<string>(StringComparer.Ordinal) { "sendPlayerUUID", "sendPlayerManaType", "sendPlayerBoolean" },
        XmagePromptKind.Select => new HashSet<string>(StringComparer.Ordinal) { "sendPlayerUUID", "sendPlayerInteger", "sendPlayerString" },
        // A target dialog also takes a plain "I am done": its loop reads an answer *without* a UUID as the
        // done-or-cancel button (`Mage.Server.Plugins/Mage.Player.Human/src/mage/player/human/HumanPlayer.java:805-813`)
        // and the reference client's finish key sends exactly `Boolean(false)` for a non-required target
        // choice (`scratch/xmage-bridge/xmage-rust/src/game_ui/prompt.rs:132-141`).
        XmagePromptKind.Target => new HashSet<string>(StringComparer.Ordinal) { "sendPlayerUUID", "sendPlayerBoolean" },
        _ => new HashSet<string>(StringComparer.Ordinal) { MethodFor(kind) },
    };

    /// <summary>The <c>MageServer</c> method a prompt kind is answered with, for the kinds that take only one.</summary>
    /// <exception cref="XmageUnmappedPromptException">For <see cref="XmagePromptKind.Unmapped"/>, which has no answer defined.</exception>
    public static string MethodFor(XmagePromptKind kind) => kind switch
    {
        XmagePromptKind.Ask => "sendPlayerBoolean",
        XmagePromptKind.Target => "sendPlayerUUID",
        XmagePromptKind.Select => "sendPlayerUUID",
        XmagePromptKind.PlayMana => "sendPlayerUUID",
        XmagePromptKind.PlayXMana => "sendPlayerBoolean",
        XmagePromptKind.ChooseAbility => "sendPlayerUUID",
        XmagePromptKind.ChoosePile => "sendPlayerBoolean",
        XmagePromptKind.ChooseChoice => "sendPlayerString",
        XmagePromptKind.GetAmount => "sendPlayerInteger",
        XmagePromptKind.GetMultiAmount => "sendPlayerString",
        _ => throw new XmageUnmappedPromptException(kind.ToString(), "no answer method is defined for it"),
    };

    /// <summary>
    /// Whether an answer is one this prompt can take, checked before it goes out.
    /// </summary>
    /// <remarks>
    /// Bounds and membership come from the prompt itself, so an out-of-range amount or a key the
    /// server never offered is refused here rather than becoming a game error one round trip later.
    /// The reference client's <c>accepts</c>
    /// (<c>xmage-rust/src/game.rs:467-554</c>) is the source of these rules.
    /// </remarks>
    public static bool Accepts(XmagePrompt prompt, XmageAnswer answer)
    {
        switch (prompt.Kind, answer.Kind)
        {
            case (XmagePromptKind.Ask, XmageAnswerKind.Boolean):
                return true;
            case (XmagePromptKind.ChoosePile, XmageAnswerKind.Boolean):
                return true;
            case (XmagePromptKind.PlayXMana, XmageAnswerKind.Boolean):
                return answer.BooleanValue == true;
            case (XmagePromptKind.GetAmount, XmageAnswerKind.Integer):
                return prompt.Amount is null || prompt.Amount.Contains(answer.IntegerValue ?? -1);
            case (XmagePromptKind.Target, XmageAnswerKind.Uuid):
                // A window over cards names its possible targets in the options, any other target dialog in its own
                // field; an object already chosen may be named again, which takes it back (HumanPlayer.chooseTarget).
                return answer.Uuid is { } id && (prompt.Targets.Contains(id) || prompt.Cards.Any(card => card.Id == id)
                    || prompt.OptionIds("possibleTargets").Contains(id) || prompt.OptionIds("chosenTargets").Contains(id));
            // The only boolean a target dialog takes is the false one that finishes it; "yes" is not an
            // answer that dialog has, and inventing one would put a byte on the wire the server would
            // swallow as a pass. Same source as the Answers row above.
            case (XmagePromptKind.Target, XmageAnswerKind.Boolean):
                return answer.BooleanValue == false;
            case (XmagePromptKind.Target, XmageAnswerKind.Refresh):
                return prompt.Cards.Any(card => card.IsAbility);
            case (XmagePromptKind.Select, XmageAnswerKind.Uuid):
                // A combat select carries no card window: the creatures it takes are its possibleAttackers /
                // possibleBlockers options (HumanPlayer.selectAttackers / selectBlockers).
                return answer.Uuid is { } selected && (prompt.Cards.Any(card => card.Id == selected)
                    || prompt.OptionIds("possibleAttackers").Contains(selected)
                    || prompt.OptionIds("possibleBlockers").Contains(selected));
            // The integer is the select's finishing answer: the OK of a combat select and a pass in the priority
            // window (HumanPlayer.priority/selectAttackers/selectBlockers read any Integer that way).
            case (XmagePromptKind.Select, XmageAnswerKind.Integer):
                return true;
            // The extra button of a select dialog, which only a dialog that has one takes (HumanPlayer.selectAttackers).
            case (XmagePromptKind.Select, XmageAnswerKind.Text):
                return answer.Text == "special" && prompt.Option("specialButton") is not null;
            case (XmagePromptKind.PlayMana, XmageAnswerKind.Mana):
                return true;
            // The cancel button of a payment. XMage reads any boolean there as "cancel", so only the false one is
            // an answer: a "yes" that takes the spell back would say the opposite of what it does.
            case (XmagePromptKind.PlayMana, XmageAnswerKind.Boolean):
                return answer.BooleanValue == false;
            case (XmagePromptKind.PlayMana, XmageAnswerKind.Uuid):
                // XMage sends this question without a card window (GameImpl.firePlayManaEvent); the sources are the
                // playable objects of its view. With a window, it names what the question takes.
                return answer.Uuid is { } playable && (prompt.Cards.Count == 0 || prompt.Cards.Any(card => card.Id == playable));
            case (XmagePromptKind.ChooseAbility, XmageAnswerKind.Uuid):
                return answer.Uuid is { } ability && prompt.Abilities.ContainsKey(ability);
            case (XmagePromptKind.ChooseChoice, XmageAnswerKind.Text):
                if (answer.Text is null) return !prompt.Choice!.Required || prompt.Choice.SpecialCanBeEmpty;
                var key = answer.Special ? answer.Text[SpecialPrefix.Length..] : answer.Text;
                return prompt.Choice!.Items.Any(item => item.Key == key);
            case (XmagePromptKind.GetMultiAmount, XmageAnswerKind.Text):
                return answer.Text is { } values
                    && ValuesMatchRows(values, prompt.Amounts, prompt.Min ?? 0, prompt.Max ?? int.MaxValue);
            default:
                return false;
        }
    }

    /// <summary>Why an answer was refused, in the words a player would need.</summary>
    public static string DescribeLimits(XmagePrompt prompt) => prompt.Kind switch
    {
        XmagePromptKind.GetAmount when prompt.Amount is { } range
            => $"it must be between {range.Min} and {range.Max}",
        XmagePromptKind.GetMultiAmount => $"it must be {prompt.Amounts.Count} numbers separated by spaces",
        XmagePromptKind.ChooseChoice when prompt.Choice is { } choice
            => $"it must be one of {string.Join(", ", choice.Items.Select(item => item.Key))}"
               + (choice.SpecialEnabled ? $", or {SpecialPrefix} plus the special text" : ""),
        XmagePromptKind.Target or XmagePromptKind.Select
            => "it must be one of the objects the prompt lists",
        XmagePromptKind.ChooseAbility
            => "it must be one of the offered abilities",
        _ => "this prompt does not take that kind of answer",
    };

    /// <summary>A player action, as the typed argument of <c>sendPlayerAction</c>.</summary>
    /// <remarks>
    /// The action itself is the <c>mage.constants.PlayerAction</c> constant name - <c>CONCEDE</c>,
    /// <c>UNDO</c>, <c>ROLLBACK_TURNS</c>, <c>PASS_PRIORITY_UNTIL_NEXT_TURN</c> and the rest of
    /// <c>Mage/src/main/java/mage/constants/PlayerAction.java:10-70</c> - and <c>data</c> is whatever
    /// that action takes: an <c>Integer</c> for a rollback, a <c>UUID</c> for the view-a-deck family,
    /// null for the rest (<c>xmage-rust/src/client.rs:739-775</c>).
    /// </remarks>
    public static XmageGameCall Action(
        string playerAction, Guid gameId, string sessionId, JavaValue? data = null, string dataSignature = Signature.Object)
        => new("sendPlayerAction", new[]
        {
            (XmageCalls.Enumerate(XmageClasses.PlayerAction, playerAction), Signature.PlayerAction),
            XmageCalls.UuidArgument(gameId),
            XmageCalls.StringArgument(sessionId),
            (data ?? JavaValue.Null, dataSignature),
        });

    /// <summary>A mana colour, the fourth parameter of <c>sendPlayerManaType</c>.</summary>
    public static JavaValue ManaType(string constant)
    {
        if (!ManaTypes.Contains(constant))
        {
            throw new XmageProtocolException(
                $"{constant} is not a mana colour; XMage's mage.constants.ManaType knows {string.Join(", ", ManaTypes)}");
        }

        return XmageCalls.Enumerate(XmageClasses.ManaType, constant);
    }

    /// <summary>The constants of <c>mage.constants.ManaType</c>, in the order its source lists them.</summary>
    public static readonly IReadOnlyList<string> ManaTypes =
        new[] { "BLACK", "BLUE", "GREEN", "RED", "WHITE", "GENERIC", "COLORLESS" };

    /// <summary>Whether a <c>GameClientMessage</c> method names a prompt this build can answer.</summary>
    public static bool IsAnswerable(string method) => XmageGame.PromptMethods.ContainsKey(method);

    private static bool ValuesMatchRows(string values, IReadOnlyList<XmageAmount> rows, long low, long high)
    {
        var parts = values.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        if (parts.Length != rows.Count) return false;
        long total = 0;
        for (var index = 0; index < parts.Length; index++)
        {
            if (!int.TryParse(parts[index], out var value) || !rows[index].Contains(value)) return false;
            total += value;
        }

        // The total's limits are XMage's own (MultiAmountType.isGoodValues); a split outside them is asked again forever.
        return total >= low && total <= high;
    }
}

/// <summary>
/// One parameter list of a game call, ready for
/// <see cref="BisocketConnection.Call(XmageGameCall)"/>.
/// </summary>
/// <param name="Method">The <c>MageServer</c> method name, exactly as the interface declares it.</param>
/// <param name="Arguments">The parameters, each with the type name the interface declares for it.</param>
public sealed record XmageGameCall(string Method, IReadOnlyList<(JavaValue Value, string Signature)> Arguments)
{
    /// <summary>A call with no parameters.</summary>
    public static XmageGameCall Of(string method) => new(method, Array.Empty<(JavaValue, string)>());
}

/// <summary>
/// The shape of a player's answer. Each kind travels on exactly one <c>MageServer</c> method, stated
/// by <see cref="XmageAnswer.Method"/>, so a caller cannot pair an answer with the wrong prompt.
/// </summary>
public enum XmageAnswerKind
{
    /// <summary>An object id, on <c>sendPlayerUUID</c>.</summary>
    Uuid,

    /// <summary>A null object id on <c>sendPlayerUUID</c>, which makes XMage ask again
    /// (<c>xmage-rust/src/game.rs:144-153</c>: <c>Answer::Refresh</c>).</summary>
    Refresh,

    /// <summary>Yes or no, on <c>sendPlayerBoolean</c>.</summary>
    Boolean,

    /// <summary>A number, on <c>sendPlayerInteger</c>.</summary>
    Integer,

    /// <summary>Text or a choice key, on <c>sendPlayerString</c>. A null text cancels.</summary>
    Text,

    /// <summary>A mana colour, on <c>sendPlayerManaType</c>.</summary>
    Mana,
}

/// <summary>
/// A player's answer to a prompt, before it becomes bytes.
/// </summary>
/// <remarks>
/// Every field's Java class is one this bridge can state exactly - see
/// <see cref="XmageChoices"/> for why a <c>mage.choices.Choice</c> object is not among them.
/// </remarks>
public sealed record XmageAnswer
{
    private XmageAnswer(XmageAnswerKind kind, Guid? uuid, bool? boolean, int? integer, string? text, string? mana, Guid? holder, bool special)
    {
        Kind = kind;
        Uuid = uuid;
        BooleanValue = boolean;
        IntegerValue = integer;
        Text = text;
        ManaTypeConstant = mana;
        ManaHolder = holder;
        Special = special;
    }

    /// <summary>The answer's shape, which fixes the call it goes out on.</summary>
    public XmageAnswerKind Kind { get; }

    /// <summary>The object for a <c>UUID</c> answer.</summary>
    public Guid? Uuid { get; }

    /// <summary>The value of a boolean answer.</summary>
    public bool? BooleanValue { get; }

    /// <summary>The value of an integer answer.</summary>
    public int? IntegerValue { get; }

    /// <summary>The text of a string answer; <c>null</c> is XMage's cancel.</summary>
    public string? Text { get; }

    /// <summary>The <c>mage.constants.ManaType</c> constant of a colour answer.</summary>
    public string? ManaTypeConstant { get; }

    /// <summary>Whose colour this is, for the second parameter of <c>sendPlayerManaType</c>.</summary>
    public Guid? ManaHolder { get; }

    /// <summary>Whether a text answer carries the special-answer prefix.</summary>
    public bool Special { get; }

    /// <summary>Choose one of the offered objects.</summary>
    public static XmageAnswer Choose(Guid id) => new(XmageAnswerKind.Uuid, id, null, null, null, null, null, false);

    /// <summary>No object, so XMage re-asks with the current list.</summary>
    public static XmageAnswer Refresh() => new(XmageAnswerKind.Refresh, null, null, null, null, null, null, false);

    /// <summary>The answer to a yes/no question, a pile choice, or an X-mana confirmation.</summary>
    public static XmageAnswer YesNo(bool value) => new(XmageAnswerKind.Boolean, null, value, null, null, null, null, false);

    /// <summary>The first pile of a <c>GAME_CHOOSE_PILE</c>, which XMage reads as true.</summary>
    public static XmageAnswer FirstPile() => YesNo(true);

    /// <summary>The second pile of a <c>GAME_CHOOSE_PILE</c>.</summary>
    public static XmageAnswer SecondPile() => YesNo(false);

    /// <summary>A number, for an amount prompt.</summary>
    public static XmageAnswer Amount(int value) => new(XmageAnswerKind.Integer, null, null, value, null, null, null, false);

    /// <summary>Done with a select prompt: XMage takes the integer 0 as "no more selections".</summary>
    public static XmageAnswer Done => new(XmageAnswerKind.Integer, null, null, 0, null, null, null, false);

    /// <summary>One row of a choice dialog, by its key.</summary>
    public static XmageAnswer Item(string key, bool special = false)
        => new(XmageAnswerKind.Text, null, null, null, special ? XmageChoices.SpecialPrefix + key : key, null, null, special);

    /// <summary>The rows of a multi-amount dialog, as XMage splits them: numbers separated by spaces.</summary>
    public static XmageAnswer Items(IReadOnlyList<int> values)
        => new(XmageAnswerKind.Text, null, null, null, string.Join(' ', values), null, null, false);

    /// <summary>No answer: XMage's cancel of a choice dialog.</summary>
    public static XmageAnswer Cancel() => new(XmageAnswerKind.Text, null, null, null, null, null, null, false);

    /// <summary>A mana colour for a <c>GAME_PLAY_MANA</c> prompt.</summary>
    public static XmageAnswer Mana(string manaTypeConstant, Guid? holder = null)
    {
        if (!XmageChoices.ManaTypes.Contains(manaTypeConstant))
        {
            throw new XmageProtocolException($"unknown mana type '{manaTypeConstant}'");
        }

        return new(XmageAnswerKind.Mana, null, null, null, null, manaTypeConstant, holder, false);
    }

    /// <summary>The <c>MageServer</c> method this answer goes out on.</summary>
    public string Method => Kind switch
    {
        XmageAnswerKind.Uuid or XmageAnswerKind.Refresh => "sendPlayerUUID",
        XmageAnswerKind.Boolean => "sendPlayerBoolean",
        XmageAnswerKind.Integer => "sendPlayerInteger",
        XmageAnswerKind.Text => "sendPlayerString",
        XmageAnswerKind.Mana => "sendPlayerManaType",
        _ => throw new XmageProtocolException($"no call answers {Kind}"),
    };

    /// <summary>
    /// The answer as the typed third parameter of its call.
    /// </summary>
    /// <remarks>
    /// The declared type is the interface's, so a boolean goes out as a boxed
    /// <c>java.lang.Boolean</c> object and not as a primitive byte: the server's method signature says
    /// <c>Boolean</c> (<c>MageServer.java:117</c>), and a primitive would not match it.
    /// </remarks>
    public (JavaValue Value, string Signature) ToArgument() => Kind switch
    {
        XmageAnswerKind.Uuid => (XmageCalls.Uuid(Uuid!.Value), XmageChoices.Signature.Uuid),
        // XMage reads a null UUID as "ask me again", so the parameter is genuinely null, not Guid.Empty.
        XmageAnswerKind.Refresh => (JavaValue.Null, XmageChoices.Signature.Uuid),
        XmageAnswerKind.Boolean => (XmageCalls.Boxed(BooleanValue!.Value), XmageChoices.Signature.Boolean),
        XmageAnswerKind.Integer => (XmageCalls.Boxed(IntegerValue!.Value), XmageChoices.Signature.Integer),
        XmageAnswerKind.Text => (Text is null ? JavaValue.Null : JavaValue.Text(Text), XmageChoices.Signature.String),
        XmageAnswerKind.Mana => (XmageChoices.ManaType(ManaTypeConstant!), XmageChoices.Signature.ManaType),
        _ => throw new XmageProtocolException($"no argument form for {Kind}"),
    };

    /// <summary>What a log or an error message calls this answer.</summary>
    internal string describe() => Kind switch
    {
        XmageAnswerKind.Uuid => $"the object {Uuid}",
        XmageAnswerKind.Refresh => "no object",
        XmageAnswerKind.Boolean => (bool)BooleanValue! ? "yes" : "no",
        XmageAnswerKind.Integer => $"the number {IntegerValue}",
        XmageAnswerKind.Text => Text is null ? "no answer" : $"the text \"{Text}\"",
        XmageAnswerKind.Mana => $"the colour {ManaTypeConstant}",
        _ => Kind.ToString(),
    };
}
