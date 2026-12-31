// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

// Ported from magefree/mage (MIT, Copyright (c) 2010 betasteward@gmail.com), pinned at
// master = 4ba05286cecc7c3a2bfc7c977f5c07854e172be5.
//   Mage/src/main/java/mage/filter/FilterImpl.java
//   Mage/src/main/java/mage/filter/FilterPermanent.java
//   Mage/src/main/java/mage/filter/predicate/Predicates.java
// See docs/XMAGE_PORT.md.

/// <summary>
/// What a card may be pointed at, as a composable filter rather than a fixed rule.
/// </summary>
/// <remarks>
/// <para>
/// This is the piece a text reader cannot reach. A card's printed text names its target in prose
/// — "destroy target nonartifact, nonblack creature" — and xmage's code for the same card carries
/// two separate predicates:
/// </para>
/// <code>
/// FILTER.add(Predicates.not(CardType.ARTIFACT.getPredicate()));
/// FILTER.add(Predicates.not(new ColorPredicate(ObjectColor.BLACK)));
/// </code>
/// <para>
/// The prose has one noun; the code has two conditions that compose. Reading the sentence cannot
/// tell "not a creature, not black" from "not a creature", and the difference is a card that is
/// legal where it should not be. So a filter here is a set of predicates over a candidate, and the
/// set composes the way xmage's does.
/// </para>
/// <para>
/// <b>The rule that is easy to get wrong: no predicates means everything matches.</b> That is not a
/// default, it is <c>Predicates.and</c> over an empty list returning true, and it is what makes
/// <c>FilterPermanent()</c> mean "any permanent" rather than "nothing".
/// </para>
/// </remarks>
public sealed record MagicFilter
{
    /// <summary>Predicates that must all hold. Empty means "everything of the right kind matches".</summary>
    public required IReadOnlyList<ICardPredicate> Predicates { get; init; }

    /// <summary>What a permanent has to be before the predicates are even consulted.</summary>
    public required PermanentKind Kind { get; init; }

    /// <summary>The phrase a player reads when choosing, e.g. "nonartifact, nonblack creature".</summary>
    public required string Message { get; init; }

    /// <summary>What kind of thing this filter accepts, checked before any predicate.</summary>
    public enum PermanentKind
    {
        /// <summary>Anything on the battlefield: creatures, lands, artifacts, enchantments.</summary>
        AnyPermanent,

        /// <summary>Creatures only. A predicate in its own right in xmage, not a subclass here.</summary>
        Creature,

        /// <summary>Artifacts only.</summary>
        Artifact,

        /// <summary>Enchantments only.</summary>
        Enchantment,

        /// <summary>Lands only.</summary>
        Land,

        /// <summary>Planeswalkers only.</summary>
        Planeswalker,
    }

    /// <summary>The broadest filter: any permanent.</summary>
    public static MagicFilter AnyPermanent { get; } = new()
    {
        Predicates = Array.Empty<ICardPredicate>(),
        Kind = PermanentKind.AnyPermanent,
        Message = "permanent",
    };

    /// <summary>
    /// A filter for one kind of permanent, with no further conditions.
    /// </summary>
    /// <remarks>
    /// The kind is expressed as a predicate, exactly as xmage does: <c>FilterCreaturePermanent</c>
    /// is not a different kind of filter, it is a filter whose first predicate is "is a creature".
    /// Modelling it as a special case instead would mean the kind and the predicates could disagree,
    /// and a card that adds "not a creature" to a creature filter would be impossible to write.
    /// </remarks>
    public static MagicFilter OfKind(PermanentKind kind, string message) => new()
    {
        Predicates = new ICardPredicate[] { KindPredicate(kind) },
        Kind = PermanentKind.AnyPermanent,
        Message = message,
    };

    /// <summary>True when a card is a legal target for the player choosing.</summary>
    /// <param name="chooser">
    /// The player whose filters are being applied. Not the card's controller and not the ability's
    /// controller: "creature you control" is a question asked *by* somebody, and answering it about
    /// the wrong player makes every controller filter silently useless.
    /// </param>
    /// <param name="teams">The seating, when the match has one. A 2v2 and a free-for-all answer the same question differently.</param>
    public bool Matches(MatchState state, CardInstanceId id, PlayerId chooser, IReadOnlyList<IReadOnlyList<PlayerId>>? teams = null)
    {
        var card = state.Cards.Get(id);

        if (card.Zone.Kind != ZoneKind.Battlefield)
            return false;

        // No predicates means everything matches, which is what makes AnyPermanent mean any permanent
        // rather than nothing.
        foreach (var predicate in Predicates)
        {
            // A predicate that names a seating needs one. Without it the answer would silently be
            // "no teams", which makes every ally an opponent in a game that has teams - so the
            // seating is passed on rather than defaulted.
            if (predicate is ControlledByPredicate controlled && controlled.Teams is not null)
            {
                if (!controlled.IsMet(state, card, chooser))
                    return false;

                continue;
            }

            if (predicate is SeatedPredicate seated)
            {
                if (!seated.IsMet(state, card, chooser, teams))
                    return false;

                continue;
            }

            if (!predicate.IsMet(state, card, chooser))
                return false;
        }

        return true;
    }

    /// <summary>This filter with one more condition, and a message that says so.</summary>
    public MagicFilter Plus(ICardPredicate predicate, string message) => this with
    {
        Predicates = Predicates.Append(predicate).ToArray(),
        Message = message,
    };

    /// <summary>This filter with one more condition, keeping the message.</summary>
    public MagicFilter Plus(ICardPredicate predicate) => Plus(predicate, Message);

    /// <summary>
    /// A predicate that reads the seating, so it is handed the teams when a filter is evaluated.
    /// </summary>
    /// <remarks>
    /// A separate predicate rather than a field on every one, because the seating is only known at
    /// evaluation time and only in a match that has teams. A predicate that quietly answered "no
    /// teams" would make every ally an opponent in a 2v2 - a card that works in a duel and does the
    /// opposite in the format it was written for.
    /// </remarks>
    public bool IsSeatedAware => Predicates.OfType<SeatedPredicate>().Any();

    /// <summary>The target spec a card uses when it points at something matching this filter.</summary>
    public TargetSpec AsTarget(IReadOnlyList<IReadOnlyList<PlayerId>>? teams = null) =>
        new(Message, (state, id) => Matches(state, id, PlayerId.None, teams), Count);

    /// <summary>How many targets this filter needs. One unless a card says otherwise.</summary>
    public int Count { get; init; } = 1;

    private static ICardPredicate KindPredicate(PermanentKind kind) => new KindIsPredicate(kind);

    /// <summary>
    /// One word of a printed subject, as the condition it states - the single place where a word of
    /// English becomes a leaf.
    /// </summary>
    /// <remarks>
    /// <para>
    /// "Destroy target nonartifact, nonblack creature." is three words and three conditions, and both
    /// readings of a card - the interpreter's reader over the oracle text and the manifest registry's
    /// <c>is-a</c> key - have to turn those words into the same predicates. While each carried its own
    /// switch, they could disagree about one permanent without either being wrong locally: the
    /// interpreter knew the word "nonblack" and the library did not, and a manifested Terror answered
    /// for the printed card while a Doom Blade answered for the face-down one. That is the divergence
    /// this milestone closes, so there is now one function and both readings call it.
    /// </para>
    /// <para>
    /// <b>A word it does not know returns null, and null means the caller refuses the card.</b> Not
    /// "true", not "assume it is a subtype": a filter that matches everything is worse than a gap,
    /// because a gap falls back to the interpreter and a permissive leaf destroys what the printed
    /// text forbids. Words that are modelled as types but not as kinds ("Battle", "Kindred") are null
    /// for the same reason and stay visible as gaps in the batch telemetry.
    /// </para>
    /// <para>
    /// <b>The order is the rule's order.</b> A word can only be one thing, because CR 205.1
    /// partitions the type line into supertype, type and subtype - so the specific lists are consulted
    /// before the generic ones and "Legendary" is a supertype rather than a subtype, and "Creature"
    /// is a base type rather than a subtype. Getting that backwards does not crash anything; it makes
    /// a filter match every permanent of a kind for the wrong reason.
    /// </para>
    /// </remarks>
    /// <param name="word">One subject word as printed, in any casing the catalogue uses.</param>
    /// <param name="negated">The "other than this" direction, as a card that says "each non-token ...".</param>
    public static ICardPredicate? SubjectWord(string word, bool negated = false)
    {
        var leaf = ClassifySubjectWord(word);

        // "non-Spirit", "nongreen", "nonbasic" spell the negation on the word. The whole word is
        // tried first so a type that legitimately starts with those three letters keeps its meaning.
        leaf ??= StripNegation(word) is { } bare
            ? ClassifySubjectWord(bare) is { } inner ? new NotPredicate(inner) : null
            : null;

        if (leaf is null)
            return null;

        return negated ? new NotPredicate(leaf) : leaf;
    }

    /// <summary>The word without its printed "non", or null when the word has none.</summary>
    private static string? StripNegation(string word) => word switch
    {
        _ when word.StartsWith("non-", StringComparison.OrdinalIgnoreCase) && word.Length > 4 => word[4..],
        _ when word.StartsWith("non", StringComparison.OrdinalIgnoreCase) && word.Length > 3 => word[3..],
        _ => null,
    };

    /// <summary>One word as the kind of type-word it is, or null when the engine has no answer.</summary>
    private static ICardPredicate? ClassifySubjectWord(string word)
    {
        var lower = word.ToLowerInvariant();

        switch (lower)
        {
            case "artifact": return new KindIsPredicate(PermanentKind.Artifact);
            case "creature": return new KindIsPredicate(PermanentKind.Creature);
            case "enchantment": return new KindIsPredicate(PermanentKind.Enchantment);
            case "land": return new KindIsPredicate(PermanentKind.Land);
            case "planeswalker": return new KindIsPredicate(PermanentKind.Planeswalker);

            // "Colorless" is not a colour (CR 105.2), so it is not a ColorPredicate: a leaf for
            // MagicColors.Colorless would answer "no" for every permanent in the game.
            case "colorless" or "colourless": return new ColorlessPredicate();
        }

        if (MagicKeywords.ProtectionColors.IsColor(lower)
            && Enum.TryParse<MagicColors>(word, ignoreCase: true, out var color))
            return new ColorPredicate(color);

        if (CreatureTypes.Canonical.TryGetValue(CreatureTypes.Normalize(word), out var subtype))
            return new SubtypeIsPredicate(subtype);

        if (MagicSupertypes.Canonical(word) is { } supertype)
            return new SupertypeIsPredicate(supertype);

        return null;
    }
}

/// <summary>One condition over a card, as a filter carries it.</summary>
public interface ICardPredicate
{
    bool IsMet(MatchState state, CardInstance card, PlayerId chooser);

    string Describe();
}

/// <summary>A condition whose answer depends on how the table is seated.</summary>
/// <remarks>
/// Separate from <see cref="ICardPredicate"/> because the seating is not known when a card is built.
/// A filter that needs it has to be told at evaluation time, and a predicate that quietly assumed
/// "no teams" would make every ally an opponent in a 2v2.
/// </remarks>
public interface SeatedPredicate : ICardPredicate
{
    bool IsMet(MatchState state, CardInstance card, PlayerId chooser, IReadOnlyList<IReadOnlyList<PlayerId>>? teams);
}

/// <summary>
/// "Is a creature", "is an artifact", and the rest — <c>CardType.CardTypePredicate</c>.
/// </summary>
/// <remarks>
/// <para>
/// <b>The question is about the permanent, not about the print (CR 708.2a).</b> A face-down
/// permanent is a creature with no other types, so a manifested Terror's "nonartifact creature"
/// admits it and a Doom Blade's "nonblack creature" admits it, whatever the card says underneath.
/// Answering from <c>definition.Types</c> here would have made the library's answer diverge from the
/// interpreter's, which is the bug this repository refuses twice over: one rule, one code path
/// (<c>docs/XMAGE_PORT.md</c>).
/// </para>
/// <para>
/// The base type is delegated to <see cref="MagicRules.CurrentTypeSymbols"/>, the same function the
/// subtype and supertype leaves read, so the three can never disagree about one permanent - and the
/// day milestone M5 lands a type-changing layer, all three move with it.
/// </para>
/// </remarks>
public sealed record KindIsPredicate(MagicFilter.PermanentKind Kind) : ICardPredicate
{
    public bool IsMet(MatchState state, CardInstance card, PlayerId chooser) => Kind switch
    {
        MagicFilter.PermanentKind.Creature => MagicRules.HasCurrentType(state, card.Id, MagicCardTypes.Creature),
        MagicFilter.PermanentKind.Artifact => MagicRules.HasCurrentType(state, card.Id, MagicCardTypes.Artifact),
        MagicFilter.PermanentKind.Enchantment => MagicRules.HasCurrentType(state, card.Id, MagicCardTypes.Enchantment),
        MagicFilter.PermanentKind.Land => MagicRules.HasCurrentType(state, card.Id, MagicCardTypes.Land),
        MagicFilter.PermanentKind.Planeswalker => MagicRules.HasCurrentType(state, card.Id, MagicCardTypes.Planeswalker),
        _ => true,
    };

    public string Describe() => Kind switch
    {
        MagicFilter.PermanentKind.Creature => "creature",
        MagicFilter.PermanentKind.Artifact => "artifact",
        MagicFilter.PermanentKind.Enchantment => "enchantment",
        MagicFilter.PermanentKind.Land => "land",
        MagicFilter.PermanentKind.Planeswalker => "planeswalker",
        _ => "permanent",
    };
}

/// <summary>Not another condition — <c>Predicates.not</c>.</summary>
/// <remarks>
/// <b>The direction that decides most printed subjects.</b> "Nonartifact, nonblack creature" is two
/// negations over two positive leaves, and both of them have to be answered from what the permanent
/// <i>is</i>: a face-down permanent is neither an artifact nor black (CR 708.2a), so it is a legal
/// target although the card underneath it may be a black artifact. A negation that inverted the
/// printed reading instead of the current one would be a second rule about the same card.
/// </remarks>
public sealed record NotPredicate(ICardPredicate Inner) : ICardPredicate
{
    public bool IsMet(MatchState state, CardInstance card, PlayerId chooser) =>
        !Inner.IsMet(state, card, chooser);

    public string Describe() => "not " + Inner.Describe();
}

/// <summary>
/// One colour a permanent has right now, or does not have right now —
/// <c>new ColorPredicate(ObjectColor.X)</c>, and <c>Predicates.not(...)</c> around it for the
/// "nonblack" direction of Terror's sentence.
/// </summary>
/// <remarks>
/// <para>
/// <b>The answer is the rules module's, not a second copy of it.</b> A permanent's colour is
/// CR 105.2, and the two rules that make the current colour differ from the printed one - Devoid
/// (CR 202.2b: "a card with devoid has no color", a statement about what the card <i>is</i> rather
/// than what it costs, with the ability word in CR 702.114a) and the face-down face (CR 708.2a) -
/// are decided in <see cref="MagicRules.CurrentColorSymbols"/>. This leaf asks
/// <see cref="MagicRules.HasCurrentColor"/> and nothing else.
/// </para>
/// <para>
/// That delegation is the design, not a convenience: when milestone M5 gives the engine a
/// colour-changing layer, the layered answer appears in one function and every reading of a colour -
/// this leaf, the interpreter's "black creature" family, protection - moves with it in the same edit.
/// A leaf that read <c>definition.ManaColors</c> here would be a second rule, and the first
/// <c>Soulbraid</c>-style effect to ship would turn it into two answers about one creature. Until
/// then printed and current are the same list for everything the rules do not replace, and
/// <c>PrintedAndCurrentColorAreOneAnswerExceptWhereTheRulesAlreadySayOtherwise</c> is the test that
/// says so.
/// </para>
/// <para>
/// <b>Colourless is not a colour</b> (CR 105.2: a colourless object has no colour), so this leaf is
/// never asked about it - "has no colour" is <see cref="ColorlessPredicate"/>, and a manifest that
/// spells a colour the engine does not have is refused rather than approximated.
/// </para>
/// </remarks>
public sealed record ColorPredicate(MagicColors Color, bool MustHave = true) : ICardPredicate
{
    public bool IsMet(MatchState state, CardInstance card, PlayerId chooser) =>
        MagicRules.HasCurrentColor(state, card.Id, Color.ToString()) == MustHave;

    public string Describe() => (MustHave ? string.Empty : "non") + Color.ToString().ToLowerInvariant() + " color";
}

/// <summary>
/// "Is colourless" - a permanent with no colour at all (CR 105.2, 202.2b, 708.2a).
/// </summary>
/// <remarks>
/// A separate leaf because "colourless" is not a colour: an <see cref="ColorPredicate"/> for
/// <see cref="MagicColors.Colorless"/> would answer "no" for every permanent and turn every
/// "colourless creature" in the catalogue into a card that finds nothing. This is the leaf that has
/// to be true for a Devoid creature (CR 702.114a), for a face-down one (CR 708.2a), and for an
/// artifact that has never been given a colour - and false for a hybrid card, which has both colours
/// and is not colourless even though it can be cast for colourless mana.
/// </remarks>
public sealed record ColorlessPredicate(bool MustHave = true) : ICardPredicate
{
    public bool IsMet(MatchState state, CardInstance card, PlayerId chooser) =>
        (MagicRules.CurrentColorSymbols(state, card.Id).Count == 0) == MustHave;

    public string Describe() => MustHave ? "colorless" : "not colorless";
}

/// <summary>
/// Several conditions that must all hold — <c>Predicates.and</c>.
/// </summary>
/// <remarks>
/// A filter carries a predicate LIST, which already means "and" for anything at the top level, so
/// this node exists for a conjunction that sits inside a negation or a disjunction ("not (a Human
/// that is tapped)"). The nesting is where the seated dispatch of <see cref="MagicFilter.Matches"/>
/// cannot follow, which is why the composer hoists a top-level conjunction into the filter's list
/// instead of wrapping it here.
/// </remarks>
public sealed record AndPredicate(IReadOnlyList<ICardPredicate> Inner) : ICardPredicate
{
    public bool IsMet(MatchState state, CardInstance card, PlayerId chooser) =>
        Inner.All(p => p.IsMet(state, card, chooser));

    public string Describe() => string.Join(" and ", Inner.Select(p => p.Describe()));
}

/// <summary>At least one of several conditions holds — <c>Predicates.or</c>.</summary>
/// <remarks>
/// "artifacts and/or black creatures" (banding's exemption, protection's target set) is one
/// disjunction, not two filters: xmage carries it as <c>Predicates.or</c> and a prose reading that
/// splits it into separate sentences changes which permanents are exempt.
/// </remarks>
public sealed record OrPredicate(IReadOnlyList<ICardPredicate> Inner) : ICardPredicate
{
    public bool IsMet(MatchState state, CardInstance card, PlayerId chooser) =>
        Inner.Any(p => p.IsMet(state, card, chooser));

    public string Describe() => string.Join(" or ", Inner.Select(p => p.Describe()));
}

/// <summary>
/// Whose controller a card has, as a filter condition. Nearly every xmage filter starts with this.
/// </summary>
/// <remarks>
/// Control, not ownership, and opponent, not "not you" - both of which are the whole content of
/// <see cref="TargetController"/> and neither of which a two-player engine gets right by accident.
/// </remarks>
public sealed record ControlledByPredicate(
    TargetController Controller,
    IReadOnlyList<IReadOnlyList<PlayerId>>? Teams = null) : SeatedPredicate
{
    public bool IsMet(MatchState state, CardInstance card, PlayerId chooser) =>
        Controller.IsMet(state, chooser, card.Controller, Teams);

    public bool IsMet(MatchState state, CardInstance card, PlayerId chooser, IReadOnlyList<IReadOnlyList<PlayerId>>? teams) =>
        Controller.IsMet(state, chooser, card.Controller, teams ?? Teams);

    public string Describe() => Controller switch
    {
        TargetController.You => "you control",
        TargetController.NotYou => "you do not control",
        TargetController.Opponent => "an opponent controls",
        TargetController.Team => "your team controls",
        TargetController.Active => "the active player controls",
        TargetController.Inactive => "the active player does not control",
        _ => "anybody controls",
    };
}

/// <summary>
/// "Is a Spirit", "is a Goblin" — <c>SubType.SubTypePredicate</c>. A subtype is not a base type and
/// not a supertype (CR 205.2, 205.4), which is the whole content of this leaf.
/// </summary>
/// <remarks>
/// <para>
/// <b>The subject of a subtype sentence carries no creature noun, and that is the rule.</b>
/// "Destroy target Spirit." names a subtype, and CR 205.2a says a Kindred permanent has that subtype
/// without being a creature - so the permanent to remove is the Kindred Enchantment and not a
/// creature with the subtype on it. Adding a creature noun here would silently narrow every "target
/// &lt;subtype&gt;" in the catalogue.
/// </para>
/// <para>
/// <b>A base type or a supertype is refused at the registry, not answered here.</b> A word list that
/// contains the whole type line would happily answer "Legendary" and "Creature" as subtypes, and
/// "is a Creature" answered as a subtype would be true for every creature - a leaf that fails open.
/// The registry will not bind those words to this leaf (<c>CR 205.4</c>), and the tests name the
/// difference.
/// </para>
/// <para>
/// The answer comes from <see cref="MagicRules.CurrentSubtypeSymbols"/>, so a face-down permanent has
/// no subtypes (CR 708.2a) and the concealed Spirit-printed card is not a Spirit - the same answer
/// the interpreter's "non-Spirit creature" family gives, from the same function.
/// </para>
/// </remarks>
public sealed record SubtypeIsPredicate(string Subtype) : ICardPredicate
{
    public bool IsMet(MatchState state, CardInstance card, PlayerId chooser) =>
        MagicRules.HasCurrentSubtype(state, card.Id, Subtype);

    public string Describe() => Subtype;
}

/// <summary>
/// "Is Legendary", "is a basic land" — <c>SuperType.SuperTypePredicate</c>. A supertype is not a type
/// (CR 205.4), so it is asked through its own leaf and not through the subtype one.
/// </summary>
/// <remarks>
/// The distinction is not cosmetic: "Legendary" and "legendary creature" are different questions,
/// because a Legendary Land has the first and not the second, and a filter that folded the supertype
/// into the subtype list would answer both with a word search over the same type line. xmage carries
/// the two vocabularies in two enums for the same reason.
/// </remarks>
public sealed record SupertypeIsPredicate(string Supertype) : ICardPredicate
{
    public bool IsMet(MatchState state, CardInstance card, PlayerId chooser) =>
        MagicRules.HasCurrentSupertype(state, card.Id, Supertype);

    public string Describe() => Supertype.ToLowerInvariant() + " supertype";
}

/// <summary>
/// Whether a permanent is face down - the leaf the rules need and the text rarely says out loud
/// (CR 708.2a: "the face-down creature", and every "becomes face up" sentence that refers to it).
/// </summary>
/// <remarks>
/// It exists so the concealment is <i>askable</i> rather than only modellable. The type and colour
/// leaves already answer from the concealed face; a card that names the face-down state directly
/// ("Destroy target face-down creature", "sacrifice a face-down permanent") had nothing to bind to,
/// so the manifest said "creature" and destroyed things the printed text never offered.
/// </remarks>
public sealed record IsFaceDownPredicate(bool MustHave = true) : ICardPredicate
{
    public bool IsMet(MatchState state, CardInstance card, PlayerId chooser) =>
        card.IsFaceDown == MustHave;

    public string Describe() => MustHave ? "face down" : "face up";
}

/// <summary>
/// "Is a blocked creature" - <c>Predicates.blocked</c>. CR 509.1h: an attacking creature with at
/// least one declared blocker became a blocked creature, and it stays blocked even when every blocker
/// is removed from combat before damage.
/// </summary>
/// <remarks>
/// <para>
/// <b>The role is retained, the combat is not.</b> <see cref="CardInstance.HasBeenBlocked"/> is the
/// engine's "remains blocked" flag and it is deliberately sticky, because CR 509.1h says so; reading
/// it alone would answer "blocked" in the main phase of a turn that had a combat. So the flag is
/// asked inside the combat it belongs to - the phase context must still be a combat, and the card
/// must still be one of that combat's attackers under the attacking player. That is CR 506.4
/// expressed as a conjunction: removed from combat, it stops being blocked.
/// </para>
/// <para>
/// Out of combat the question has one answer for every permanent and it is "no". The leaf does not
/// fall back to "not modelled, so true", because a "destroy target blocked creature" that could fire
/// between turns would destroy whatever the player points it at.
/// </para>
/// <para>
/// This is the same conjunction the interpreter's "blocked creature" family used before the leaf
/// existed, and that family now calls this leaf: two readings of one sentence, one answer.
/// </para>
/// </remarks>
public sealed record IsBlockedPredicate(bool MustHave = true) : ICardPredicate
{
    public bool IsMet(MatchState state, CardInstance card, PlayerId chooser) =>
        (state.PhaseContext is MagicCombatContext combat
            && card.IsAttacking
            && combat.OnAttackingSide(card.Controller)
            && combat.Attackers.Contains(card.Id)
            && card.HasBeenBlocked) == MustHave;

    public string Describe() => MustHave ? "blocked" : "not blocked";
}

/// <summary>
/// "Is a blocking creature" - <c>Predicates.blocking</c>. CR 509.1g: the chosen creature became a
/// blocking creature, and it is one until it is removed from combat or the combat phase ends.
/// </summary>
/// <remarks>
/// The role is the combat's list rather than a flag on the permanent, because CR 509.1g ties it to
/// the declaration and CR 506.4 ends it: a creature that left combat is not blocking any more, and
/// the same creature next turn is not blocking yet. The controller half of the conjunction is the
/// other half of the same rule - only the defending player's creatures were allowed to be put on
/// that list.
///
/// Blocking is not the mirror image of being blocked: a creature can be both at once in a combat
/// where an attacking creature is blocked and then re-blocked by it (CR 509.3), which is precisely
/// why these are two leaves and not one with a flag.
/// </remarks>
public sealed record IsBlockingPredicate(bool MustHave = true) : ICardPredicate
{
    public bool IsMet(MatchState state, CardInstance card, PlayerId chooser) =>
        (state.PhaseContext is MagicCombatContext combat
            && combat.OnDefendingSide(card.Controller)
            && combat.BlockingCreatures?.Contains(card.Id) == true) == MustHave;

    public string Describe() => MustHave ? "blocking" : "not blocking";
}

/// <summary>How a counter test compares the counters of one named type.</summary>
/// <remarks>
/// <para>
/// The operator is part of the leaf because the printed sentences differ and the difference is the
/// card: "sacrifice a creature with a +1/+1 counter on it" (&gt; 0), "with three or more +1/+1
/// counters on it" (&gt;= 3), "with exactly one counter on it". A leaf that only knew "has at least
/// one" would be a widening for the first and a gap for the other two, and widening is the direction
/// that puts an illegal permanent on the target list.
/// </para>
/// <para>
/// Named after xmage's <c>CounterAssertPredicate</c> arguments rather than after a boolean, which is
/// what forced this enum instead of a second leaf per phrasing.
/// </para>
/// </remarks>
public enum CounterComparison
{
    AtLeast,
    MoreThan,
    Exactly,
    AtMost,
    LessThan,
}

/// <summary>
/// "With a counter on it", "with three or more +1/+1 counters on it" - a named counter type, counted
/// and compared (CR 122.2: a counter is a marker on the object; CR 122.6: counters are not
/// characteristics and are not copied or overwritten).
/// </summary>
/// <remarks>
/// <para>
/// <b>Counted from the object, not from the print.</b> This is the one characteristic-ish question
/// that CR 708.2a does not replace: turning a permanent face down hides its name, types and text, and
/// leaves the counters where they are, because a counter is a marker on the permanent rather than a
/// value in its list of characteristics. A face-down creature with two +1/+1 counters on it is a 2/2
/// (the face-down layer sets power and toughness) that still has two +1/+1 counters, and a "sacrifice
/// a creature with a +1/+1 counter on it" may name it.
/// </para>
/// <para>
/// A type nobody has put on the permanent is a total of zero, which is an answer and not a guess -
/// which is why <c>Type</c> is required: "has any counter" would be a different leaf, and the model
/// cannot tell an unprinted counter type from a mistyped one.
/// </para>
/// </remarks>
public sealed record CounterPredicate(
    string Type,
    CounterComparison Comparison,
    int Value) : ICardPredicate
{
    public bool IsMet(MatchState state, CardInstance card, PlayerId chooser)
    {
        var total = card.CounterTotal(Type);

        return Comparison switch
        {
            CounterComparison.AtLeast => total >= Value,
            CounterComparison.MoreThan => total > Value,
            CounterComparison.Exactly => total == Value,
            CounterComparison.AtMost => total <= Value,
            CounterComparison.LessThan => total < Value,
            _ => false,
        };
    }

    public string Describe() => $"with {Value} {Comparison.ToString().ToLowerInvariant()} {Type} counters";
}

