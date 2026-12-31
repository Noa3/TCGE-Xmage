// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>
/// A format: the rules that decide what may be in a deck, how big it is, and what a game of it
/// looks like before a card is touched.
/// </summary>
/// <remarks>
/// <para>
/// Separate from the rules that run a match, and separate from the deck file, because the three
/// answer different questions. The format says "60 cards, at most four copies of one, 20 in the
/// opening hand". The deck file says which cards. The rules say what happens once the cards are
/// there. A format that had to be reimplemented for every game type would end up as three slightly
/// different answers to the same question.
/// </para>
/// <para>
/// A value, not a class with behaviour. Everything a format needs is a number or a list, and a format
/// that could do something would be a second rulebook with a worse interface.
/// </para>
/// </remarks>
public sealed partial record MagicFormat
{
    /// <summary>The name a deck file and a lobby both use.</summary>
    public required string Name { get; init; }

    /// <summary>What this format is called on a shelf, for a menu.</summary>
    public required string DisplayName { get; init; }

    /// <summary>
    /// How many copies of one card a deck may hold. Null where there is no limit.
    /// </summary>
    /// <remarks>
    /// Null rather than a large number, because "no limit" and "a hundred" are different answers to
    /// a deckbuilder's question and a limit of 100 is not a format rule anyone plays by.
    /// </remarks>
    public int? MaxCopiesPerCard { get; init; }

    /// <summary>
    /// How many copies of the commander itself a deck may hold. Null where the format has none.
    /// </summary>
    /// <remarks>
    /// <b>Separate from <see cref="MaxCopiesPerCard"/> because Commander needs both numbers and
    /// there is only one field.</b> CR 903.8: exactly one copy of the commander. CR 903.5b: the
    /// other 99 cards each need their own name. One field cannot hold "one of this, four of
    /// everything else", so Commander carried the first number in the field that was meant for the
    /// second — and every 99-card Commander deck was rejected for holding 99 Forests.
    /// </remarks>
    public int? CommanderMaxCopies { get; init; }

    /// <summary>
    /// Whether every non-basic-land card must have its own name — CR 903.5b, Commander only.
    /// </summary>
    /// <remarks>
    /// <b>A different rule from <see cref="MaxCopiesPerCard"/>, and not expressible through it.</b>
    /// Constructed says "at most four copies of any card". Commander says "every card has a
    /// different English name". The first counts copies of one card; the second counts cards that
    /// share a name — a difference that shows up on the tenth Forest, where the first says nothing
    /// and the second has already refused. Basic lands are exempt, which is why this cannot live in
    /// the same field.
    /// </remarks>
    public bool UniqueCardNames { get; init; }

    /// <summary>
    /// Cards allowed in a deck, by card type. Empty means every type.
    /// </summary>
    /// <remarks>
    /// Empty rather than a list of everything, for the same reason. A format that bans nothing says
    /// nothing, and a format that lists the whole type line of the game would have to be edited every
    /// time the game prints a new one.
    /// </remarks>
    public IReadOnlyList<string> BannedTypes { get; init; } = Array.Empty<string>();

    /// <summary>Named cards a deck may not hold. Empty means none.</summary>
    public IReadOnlyList<string> BannedCards { get; init; } = Array.Empty<string>();

    /// <summary>
    /// True when every card in a deck must be a basic land (CR 205.4c / 305.8: the Basic supertype) - Momir
    /// Basic's "60 basic lands" (<see cref="MagicMomirBasic"/>).
    /// </summary>
    /// <remarks>
    /// Not expressible through <see cref="BannedTypes"/>: banning every other card type still lets a nonbasic
    /// land in. Checked per card where the copy limit is, so the deck workshop and the match refuse the same
    /// card with the same sentence.
    /// </remarks>
    public bool BasicLandsOnly { get; init; }

    private static IReadOnlyList<string> VerifiedCommanderBans { get; } = Array.AsReadOnly(new[] { "Black Lotus", "Mana Crypt", "Crusade", "Fastbond" });

    /// <summary>The deck size a deck may have, or null where the format does not fix one.</summary>
    public DeckSizeRange? DeckSize { get; init; }

    /// <summary>
    /// Cards each player gets before the first turn.
    /// </summary>
    /// <remarks>
    /// A format's own number, not a match-wide one, because it is one of the things that makes
    /// Limited a different game: 40 cards in the library and 7 in hand, against 60 and 7 in a
    /// constructed deck. A draft deck is 40 cards and the library is the draft pool, which is not
    /// this number at all.
    /// </remarks>
    public int StartingHandSize { get; init; } = 7;

    /// <summary>Life a player starts with in this format.</summary>
    public int StartingLife { get; init; } = 20;

    /// <summary>
    /// True when a player who leaves does not lose, whoever is left.
    /// </summary>
    /// <remarks>
    /// <para>
    /// Limited is a Swiss tournament, and in a Swiss a player who drops out does not cost the table
    /// its game: the remaining players play on, and only a game where a single player is left is
    /// over. Commander, Draft and anything else played as an elimination do not have this.
    /// </para>
    /// <para>
    /// It is the difference between "a player lost" and "a player left", and the engine has one of
    /// those and not the other - so the format says which happened rather than the rules guessing
    /// from the number of players remaining.
    /// </para>
    /// </remarks>
    public bool LeavingDoesNotLose { get; init; }

    /// <summary>True when players build one deck and share it.</summary>
    public bool SharedDecks { get; init; }

    /// <summary>
    /// The Scryfall key under which <see cref="MagicFormatLegality"/> lists this format's card pool, or null
    /// for a format without a published legality list.
    /// </summary>
    /// <remarks>
    /// <para>
    /// <b>A field, not a class per format.</b> Standard, Pioneer, Modern, Legacy, Vintage, Pauper, Historic,
    /// Timeless and Alchemy differ in exactly one thing a deck can see: which cards Wizards lets in. Everything
    /// else - sixty cards, four copies, basic lands exempt (CR 100.2a) - is the same rule, so the difference is
    /// one string naming the list and not nine classes repeating the rule.
    /// </para>
    /// <para>
    /// A card the list marks banned or not legal is refused; a name the list does not know reads as not legal
    /// (the table fails closed). The older formats of this engine (<c>constructed</c>, <c>limited</c>,
    /// <c>draft</c>, <c>commander</c>, <c>commander-teams</c>) have no key, so a match of them starts as it always
    /// did; the Commander ones have the Commander list asked by their deck check instead
    /// (<see cref="CommanderLegalityKey"/>).
    /// </para>
    /// </remarks>
    public string? LegalityKey { get; init; }

    /// <summary>
    /// How many copies of a card on the format's restricted list a deck may hold, or null where the format
    /// has no restricted list.
    /// </summary>
    /// <remarks>
    /// One for Vintage and Timeless, whose pages say a restricted card is limited to a single copy in the main
    /// deck and sideboard together. A card the legality table marks restricted in a format without this number
    /// is a table that disagrees with the format, and it is refused as not legal rather than allowed four times.
    /// </remarks>
    public int? RestrictedCopies { get; init; }

    /// <summary>The fewest players a game of this format seats.</summary>
    /// <remarks>
    /// The default is Magic's own window (two to six, <see cref="MagicRules.MaxPlayers"/>), which is what every
    /// format before December 2026 allowed. The official pages fix the table for the formats added then:
    /// Standard, the other constructed formats, Commander 1v1, Brawl and Freeform are one-on-one games.
    /// </remarks>
    public int MinPlayers { get; init; } = 2;

    /// <summary>The most players a game of this format seats. See <see cref="MinPlayers"/>.</summary>
    public int MaxPlayers { get; init; } = MagicRules.MaxPlayers;

    /// <summary>Whether a game of this many players may be played in this format.</summary>
    public bool AllowsPlayers(int players) => players >= MinPlayers && players <= MaxPlayers;

    /// <summary>
    /// The starting life total of a multiplayer game of this format, where it differs from a two-player one.
    /// </summary>
    /// <remarks>CR 103.4d / 903.12f: Brawl starts at 25 with two players and at 30 with more.</remarks>
    public int? MultiplayerStartingLife { get; init; }

    /// <summary>The starting life total for a game of this many players.</summary>
    public int StartingLifeFor(int players) =>
        players > 2 && MultiplayerStartingLife is { } multiplayer ? multiplayer : StartingLife;

    /// <summary>
    /// True for a format whose rules come from magic.wizards.com/en/formats as published: its life total, its
    /// seat count and whether it has a commander are the format's, not a lobby setting.
    /// </summary>
    /// <remarks>
    /// The formats this engine had before (<c>constructed</c>, <c>limited</c>, ...) let a lobby choose its life
    /// total and switch Commander on; that behaviour is kept exactly for them. A lobby that names Brawl gets 25
    /// life whatever number it sent, and a lobby that names Standard cannot switch Commander on.
    /// </remarks>
    public bool OfficialRules { get; init; }

    /// <summary>
    /// The card types one of which a commander of this format must have besides Legendary, or empty for an older format
    /// with the Commander rules switched on, whose commander stays a legendary creature (<see cref="CommanderDeckLegality"/>).
    /// </summary>
    /// <remarks>
    /// Commander, Commander (2 Teams), Archenemy Commander and Commander 1v1: a legendary creature (CR 903.3; all but
    /// Commander 1v1, whose page says "Choose a legendary creature", also take a planeswalker that says it can be your
    /// commander, <see cref="CommanderByOwnText"/> - as do Two-Headed Giant Commander and Commander Draft). Brawl: a
    /// legendary creature or planeswalker (the official page; CR 903.12c also names Vehicles and Spacecraft, which the
    /// engine's Commander check has never admitted - see the report of December 2026).
    /// </remarks>
    public IReadOnlyList<string> CommanderTypes { get; init; } = Array.Empty<string>();

    /// <summary>
    /// Whether 21 combat damage from one commander makes a player lose (CR 903.10a / 704.6c).
    /// </summary>
    /// <remarks>False for Brawl: CR 903.12h says Brawl games do not use that state-based action.</remarks>
    public bool CommanderDamageLoses { get; init; } = true;

    /// <summary>
    /// Whether a player's first mulligan is free even in a two-player game (CR 103.5c / 903.12g, Brawl).
    /// </summary>
    /// <remarks>
    /// A multiplayer game already has a free first mulligan by CR 103.5c; this is the Brawl case, which the
    /// official page states as "Best of one, including a free mulligan".
    /// </remarks>
    public bool FreeFirstMulligan { get; init; }

    /// <summary>
    /// Whether a deck whose commander has no colours may hold basic lands of one basic land type
    /// (CR 903.12e, the Brawl exception to CR 903.5d).
    /// </summary>
    public bool ColorlessCommanderBasicLands { get; init; }

    /// <summary>
    /// Whether this format's commander checks read colour identity from <see cref="MagicColorIdentity"/> although it has
    /// no legality list: Commander Draft, whose card pool is the drafted product (CR 903.13f), not a list; and Commander,
    /// Commander (2 Teams) and Archenemy Commander, whose deck check asks the Commander list itself
    /// (<see cref="CommanderLegalityKey"/>).
    /// </summary>
    public bool CommanderIdentityTable { get; init; }

    /// <summary>
    /// Whether the commander checks of this format read <see cref="MagicColorIdentity"/>: every format with a legality list,
    /// and <see cref="CommanderIdentityTable"/> - since December 2026 every format with a commander. False for an older
    /// format without one (<c>constructed</c>, <c>limited</c>, ...), whose commander, with the Commander rules switched on,
    /// stays a legendary creature.
    /// </summary>
    public bool ReadsColorIdentityTable => LegalityKey is not null || CommanderIdentityTable;

    /// <summary>
    /// The card types one of which a deck's Signature Spell must have, or empty for a format without one.
    /// </summary>
    /// <remarks>
    /// Oathbreaker only (<see cref="MagicOathbreaker"/>): "1 Signature Spell (an instant or sorcery card)". A format
    /// with a Signature Spell starts it in the command zone beside the commander (the Oathbreaker) and returns it
    /// there from every other zone (MagicRules.Oathbreaker.cs).
    /// </remarks>
    public IReadOnlyList<string> SignatureSpellTypes { get; init; } = Array.Empty<string>();

    /// <summary>Whether a deck of this format names a Signature Spell (Oathbreaker).</summary>
    public bool HasSignatureSpell => SignatureSpellTypes.Count > 0;

    /// <summary>
    /// What this format's legality list says against this many copies of the named card, or null when it
    /// says nothing against them.
    /// </summary>
    /// <remarks>
    /// <para>
    /// Banned and not legal are refused whatever the count; restricted is refused above
    /// <see cref="RestrictedCopies"/>. The count is by English name, the way CR 100.2a counts copies - the
    /// caller groups printings before it asks.
    /// </para>
    /// <para>
    /// A structured issue rather than a sentence, so the deck workshop can show it in the player's language;
    /// the sentence in <see cref="DeckValidationIssue.Message"/> is what the server and the match send.
    /// </para>
    /// </remarks>
    public DeckValidationIssue? LegalityIssue(string cardName, int copies)
    {
        ArgumentNullException.ThrowIfNull(cardName);
        return LegalityKey is { } key ? ListIssue(key, cardName, copies) : null;
    }

    /// <summary>What the legality list under <paramref name="key"/> says against this many copies of the card, or null.</summary>
    private DeckValidationIssue? ListIssue(string key, string cardName, int copies)
    {
        switch (MagicFormatLegality.StatusOf(cardName, key))
        {
            case MagicLegality.Legal:
                return null;
            case MagicLegality.Banned:
                return new(DeckValidationCode.FormatBanned, $"{cardName} is banned in {DisplayName}.",
                    FormatName: DisplayName, CardName: cardName, Count: copies);
            case MagicLegality.Restricted when RestrictedCopies is { } allowed:
                return copies <= allowed ? null : new(DeckValidationCode.FormatRestricted,
                    $"{cardName} is restricted in {DisplayName}: a deck may hold {allowed} copy, this deck has {copies}.",
                    FormatName: DisplayName, CardName: cardName, Limit: allowed, Count: copies);
            default:
                return new(DeckValidationCode.FormatNotLegal, $"{cardName} is not legal in {DisplayName}.",
                    FormatName: DisplayName, CardName: cardName, Count: copies);
        }
    }

    /// <summary>
    /// This format's minimum deck size and optional maximum; null maximum means no size ceiling.
    /// </summary>
    /// <remarks>
    /// A range rather than two numbers because "at least 60" and "exactly 40" are the same kind of
    /// fact said two ways, and a builder asking "how big may my deck be" wants one answer.
    /// </remarks>
    public sealed record DeckSizeRange(int Minimum, int? Maximum)
    {
        public static DeckSizeRange Exact(int size) => new(size, size);
    }

    /// <summary>
    /// Whether a deck of this many cards is legal in this format, and why not when it is not.
    /// </summary>
    /// <remarks>
    /// The reason in the failure, never a bare false. A deckbuilder that is told "60 cards, 40-60
    /// allowed" and nothing else has to work out the arithmetic itself, and the answer it comes to is
    /// usually the wrong one.
    /// </remarks>
    public string? ValidateDeckSize(int count)
    {
        if (DeckSize is null)
            return null;

        if (count < DeckSize.Minimum)
            return $"{DisplayName} requires at least {DeckSize.Minimum} cards, and the deck has {count}.";

        if (DeckSize.Maximum is { } maximum && count > maximum)
            return $"{DisplayName} allows at most {maximum} cards, and the deck has {count}.";

        return null;
    }

    /// <summary>
    /// Whether one card may appear in this format at all, and why not when it may not.
    /// </summary>
    /// <remarks>
    /// A banned card is refused before the copy count is asked about, because a card that cannot be
    /// played cannot be played four times either - and a builder that is told about copies first
    /// learns nothing about the ban that actually stopped it.
    /// </remarks>
    public string? ValidateCard(string cardName, int copies)
    {
        ArgumentNullException.ThrowIfNull(cardName);
        // Retain the legacy name-only contract; authoritative callers pass the full definition.
        return ValidateCopies(cardName, copies, MagicBasicLands.All.Contains(cardName, StringComparer.OrdinalIgnoreCase));
    }

    /// <summary>
    /// Validate copy limits against actual printed characteristics: the Basic supertype, and a card's own
    /// deck-building text (<see cref="MagicDeckCopyLimit"/>).
    /// </summary>
    public string? ValidateDefinition(CardDefinition definition, int copies)
    {
        ArgumentNullException.ThrowIfNull(definition);
        return ValidateCopies(definition.Name, copies, MagicBasicLands.Is(definition), MagicDeckCopyLimit.Of(definition));
    }

    /// <summary>
    /// How many cards with this card's English name a deck of this format may hold, or null for any number: a basic
    /// land is never limited (CR 100.2a, 903.5b), a card that says how many a deck can have keeps its own number
    /// (<see cref="MagicDeckCopyLimit"/>), and every other card has the format's limit - one in a singleton format
    /// (CR 903.5b), else <see cref="MaxCopiesPerCard"/>. The legality list and the bans are separate questions.
    /// </summary>
    public int? CopiesAllowed(CardDefinition definition)
    {
        ArgumentNullException.ThrowIfNull(definition);
        if (MagicBasicLands.Is(definition))
            return null;
        if (MagicDeckCopyLimit.Of(definition) is { } printed)
            return printed.Maximum;
        return UniqueCardNames ? 1 : MaxCopiesPerCard;
    }

    /// <summary>
    /// Whether CR 903.5b's "each card must have a different English name" applies to this card in this format: not to
    /// a basic land, and not to a card whose own text says how many of it a deck can have - its rulings say the text
    /// "lets you ignore the 'singleton' rule in formats like Commander".
    /// </summary>
    public bool RequiresUniqueName(CardDefinition definition)
    {
        ArgumentNullException.ThrowIfNull(definition);
        return UniqueCardNames && !MagicBasicLands.Is(definition) && MagicDeckCopyLimit.Of(definition) is null;
    }

    private string? ValidateCopies(string cardName, int copies, bool basicLand, PrintedCopyLimit? printed = null)
    {
        if (ValidateNamedBan(cardName) is { } ban)
            return ban;

        if (BasicLandsOnly && !basicLand)
            return $"{DisplayName} decks hold only basic lands, and {cardName} is not a basic land.";
        // The legality list before the copy count, for the reason the named ban stands first: a card the
        // format does not let in at all cannot be fixed by removing a copy of it.
        if (LegalityIssue(cardName, copies) is { } legality)
            return legality.Message;

        // CR 100.2a / 903.5b with the card's own deck-building text: "A deck can have any number of cards named ..."
        // replaces the format's copy rule, four-of and singleton alike, and "up to seven" is a ceiling in every
        // format, Limited included (the rulings of Seven Dwarves, Nazgul, Relentless Rats). The legality list and
        // the bans above still apply ("doesn't let you ignore format legality").
        if (printed is not null && !basicLand)
            return printed.Maximum is { } most && copies > most
                ? most == 1
                    ? $"A deck can have only one card named {cardName}, and this deck has {copies}."
                    : $"A deck can have up to {most} cards named {cardName}, and this deck has {copies}."
                : null;

        if (MaxCopiesPerCard is not { } max)
            return null;

        if (copies <= max)
            return null;

        // CR 100.2a exempts basic land cards; CR 305.8 defines them by the Basic supertype.
        if (basicLand)
            return null;

        // Eine Karte, die dreimal im Deck liegt, und eine, die einmal liegt, sind beim Ablehnen
        // derselbe Fehler - sie ist in diesem Format nicht erlaubt. Der Kopiezusatz steht nur dort,
        // wo die Karte an sich erlaubt waere und zu oft dasteht.
        if (copies == 1)
            return $"{cardName} is not legal in {DisplayName}.";
        return $"{DisplayName} allows at most {max}× {cardName}, and the deck holds {copies}.";
    }

    internal string? ValidateNamedBan(string cardName)
    {
        if (BannedCards.Contains(cardName, StringComparer.OrdinalIgnoreCase))
            return $"{cardName} is not legal in {DisplayName}.";
        return null;
    }

    /// <summary>Limited: 40 cards, at most two of one, no basic lands among the banned types.</summary>
    /// <remarks>
    /// <para>
    /// The numbers are the ones a Limited deck actually obeys and they are not the constructed ones:
    /// 40 cards because a Limited deck is a slice of a booster pack, four copies because a draft pod
    /// has three of a card, and 20 in the opening hand because the library is small enough that
    /// taking less of it is a real cost.
    /// </para>
    /// <para>
    /// Basic lands are banned because a Limited deck gets its lands from the same pool as everything
    /// else - a cardbuilder does not decide how many Forests there are. That is the one ban and it is
    /// the reason this format is not simply "constructed with 40 cards".
    /// </para>
    /// </remarks>
    public static MagicFormat Limited { get; } = new()
    {
        Name = "limited",
        DisplayName = "Limited",
        MaxCopiesPerCard = 4,
        BannedTypes = new[] { MagicCardTypes.Land },
        DeckSize = new DeckSizeRange(40, null),
        StartingHandSize = 7,
        StartingLife = 20,
        LeavingDoesNotLose = true,
    };

    /// <summary>Draft: 40 cards from a pod, 15 boosters, no bans.</summary>
    /// <remarks>
    /// Four copies rather than none: a pod of fifteen players holds fifteen copies of a common, and
    /// a limit of four is what makes a card worth drafting several times. Draft and Limited share
    /// their deck size and nothing else, and the differences are in what builds the deck rather than
    /// in what the deck may contain.
    /// </remarks>
    public static MagicFormat Draft { get; } = new()
    {
        Name = "draft",
        DisplayName = "Draft",
        MaxCopiesPerCard = 4,
        DeckSize = new DeckSizeRange(40, null),
        StartingHandSize = 7,
        StartingLife = 20,
        LeavingDoesNotLose = true,
    };

    /// <summary>
    /// Whether this format is played in teams rather than free-for-all.
    /// </summary>
    /// <remarks>
    /// <para>
    /// Not the same as "this format has seating". Every four-player table can be split into two
    /// teams; what this says is that the format's <i>rules</i> expect them - that players on the
    /// same team are allies rather than two people who happen to sit together.
    /// </para>
    /// <para>
    /// <b>Why it lives here and not in the lobby.</b> The lobby says how many seats there are and
    /// who is in which seat. It does not get to decide whether a game's rules know what a team is
    /// - and getting that wrong is what made a Commander table silently free-for-all.
    /// </para>
    /// </remarks>
    public bool TeamFormat { get; init; }

    /// <summary>Commander: 100 cards, one commander, and a different name on every other card.</summary>
    /// <remarks>
    /// CR 903.5a: exactly 100 cards, including the commander. CR 903.5b: every other card needs a
    /// different English name, except basic lands — which is why this format has no four-copy rule
    /// at all, and why 99 Forests is a legal deck.
    /// </remarks>
    public static MagicFormat Commander { get; } = new()
    {
        Name = "commander",
        DisplayName = "Commander",

        // Commander hat KEINE Vierfachgrenze. CR 903.5b: "Other than basic lands, each card in a
        // Commander deck must have a different English name." Vier Kopien Forest sind nicht
        // deshalb verboten, weil es vier sind, sondern weil vier Karten mit demselben Namen im Deck
        // sind. Derzaehligkeit wird in CommanderCardNames() geprueft, nicht hier.
        //
        // MaxCopiesPerCard bleibt null, weil null hier "kein Limit" bedeutet und Commander damit
        // genau das sagt. Vorher stand hier 1, dann 4 - beides erfunden, beides hat jedes
        // 99-Karten-Commander-Deck abgewiesen, und beide standen in einem Feld, das fuer eine
        // andere Regel gedacht war.
        MaxCopiesPerCard = null,
        CommanderMaxCopies = 1,
        UniqueCardNames = true,
        BannedCards = VerifiedCommanderBans,
        DeckSize = new DeckSizeRange(100, 100),
        StartingHandSize = 7,
        StartingLife = CommanderRules.CommanderStartingLife,
        // The deck check (MagicFormat.CommanderDeck.cs): a legendary creature, or a planeswalker that says it can be your
        // commander (CR 903.3, 903.3a); colour identity from MagicColorIdentity and the card pool from the Commander list.
        CommanderTypes = Array.AsReadOnly(new[] { MagicCardTypes.Creature }),
        CommanderByOwnText = true,
        CommanderIdentityTable = true,
        CommanderLegalityKey = CommanderListKey,
    };

    /// <summary>Constructed: at least 60 cards, at most four of one, no bans.</summary>
    public static MagicFormat Constructed { get; } = new()
    {
        Name = "constructed",
        DisplayName = "Constructed",
        MaxCopiesPerCard = 4,
        DeckSize = new DeckSizeRange(60, null),
    };

    /// <summary>
    /// Commander in teams: the official two-team Commander variant (Archenemy, Alliance).
    /// </summary>
    /// <remarks>
    /// <para>
    /// <b>The reason this is a separate format and not a seating option.</b> Commander is
    /// free-for-all - CR 907.1 - and <c>EnableCommander</c> clears the teams to make it so, which
    /// is right for that format and wrong for every one that is not. A host who asked for
    /// "Commander, two teams" got a free-for-all, and the four-player table had one opponent
    /// each instead of two. Teams are a property of the format, not of the table, so that is
    /// where they belong.
    /// </para>
    /// <para>
    /// <b>It is not a hack around CR 907.1.</b> Commander with teams is an official variant with
    /// its own rules, and the two teams are allies: they share a life total the way an Alliance
    /// pair does, they win together, and each keeps its own commander. This format says "teams
    /// exist" and leaves the shared-life-total question to <see cref="MagicRules"/>, which is
    /// where a team life total belongs - not in a format flag.
    /// </para>
    /// </remarks>
    public static MagicFormat CommanderTeams { get; } = new()
    {
        Name = "commander-teams",
        DisplayName = "Commander (2 Teams)",

        // Wie Commander: 100 Karten, ein Commander, und jede andere Karte mit anderem Namen -
        // CR 903.5a und 903.5b gelten fuer jede Commander-Variante, nicht nur fuer die
        // Free-for-all. Und dieselben vier Felder wie dort, weil dieselbe Regel sie liest.
        MaxCopiesPerCard = null,
        CommanderMaxCopies = 1,
        UniqueCardNames = true,
        BannedCards = VerifiedCommanderBans,
        DeckSize = new DeckSizeRange(100, 100),
        StartingHandSize = 7,
        StartingLife = CommanderRules.CommanderStartingLife,

        // The same deck check as Commander (MagicFormat.CommanderDeck.cs).
        CommanderTypes = Array.AsReadOnly(new[] { MagicCardTypes.Creature }),
        CommanderByOwnText = true,
        CommanderIdentityTable = true,
        CommanderLegalityKey = CommanderListKey,

        // Und der einzige Unterschied, der zaehlt: dieses Format hat Teams.
        TeamFormat = true,
    };

    /// <summary>
    /// Momir Basic: 60 or more basic lands, two players, and the Vanguard variant (CR 902) with Momir Vig, Simic
    /// Visionary Avatar for every player - see <see cref="MagicMomirBasic"/> for the page and its readings.
    /// </summary>
    /// <remarks>
    /// Declared here, before <see cref="All"/>, because static initializers run in textual order within one
    /// file and in no promised order across files: defined in another class, the list could capture it unset.
    /// </remarks>
    public static MagicFormat MomirBasic { get; } = new()
    {
        Name = MagicMomirBasic.Name,
        DisplayName = "Momir Basic",
        // Basic lands only, and basic lands have no copy limit (CR 100.2a).
        MaxCopiesPerCard = null,
        BasicLandsOnly = true,
        DeckSize = new DeckSizeRange(60, null),
        StartingHandSize = 7,
        // The official page: "Number of Players 2" (MagicMomirBasic.Players). Left at the default
        // (Magic's 2..6) this format accepted 3-6-seat and Commander-switch rooms that could only ever
        // be refused later, at TryStart (N2).
        MinPlayers = MagicMomirBasic.Players,
        MaxPlayers = MagicMomirBasic.Players,
        // CR 902.4: 20 + Momir Vig's life modifier (+4). The match derives it again from the vanguard catalogue
        // at setup; MomirBasicFormatTests pins this copy to that derivation.
        StartingLife = 24,
    };

    /// <summary>
    /// Archenemy (CR 904; official format page): every player brings a normal deck of at least 60 cards.
    /// </summary>
    /// <remarks>
    /// The scheme deck is not part of the deck file: the rules deal it (MagicArchenemy). The life totals
    /// here are the heroes' (CR 904.5); the archenemy's 40 is set per seat by the Archenemy rules.
    /// </remarks>
    public static MagicFormat Archenemy { get; } = new()
    {
        Name = MagicArchenemy.FormatName,
        DisplayName = "Archenemy",
        MaxCopiesPerCard = 4,
        DeckSize = new DeckSizeRange(60, null),
        StartingHandSize = 7,
        StartingLife = MagicArchenemy.HeroStartingLife,
    };

    /// <summary>
    /// Archenemy Commander (CR 904.13): Commander decks (CR 903.5), the archenemy at 60 life and the
    /// opposing team sharing 60.
    /// </summary>
    public static MagicFormat ArchenemyCommander { get; } = new()
    {
        Name = MagicArchenemy.CommanderFormatName,
        DisplayName = "Archenemy Commander",
        MaxCopiesPerCard = null,
        CommanderMaxCopies = 1,
        UniqueCardNames = true,
        BannedCards = VerifiedCommanderBans,
        DeckSize = new DeckSizeRange(100, 100),
        StartingHandSize = 7,
        StartingLife = MagicArchenemy.CommanderTeamStartingLife,
        // "Using typical Commander deckbuilding rules" (the official page): the deck check of Commander.
        CommanderTypes = Array.AsReadOnly(new[] { MagicCardTypes.Creature }),
        CommanderByOwnText = true,
        CommanderIdentityTable = true,
        CommanderLegalityKey = CommanderListKey,
    };

    // ------------------------------------------------------------------------------------------------
    // The formats of magic.wizards.com/en/formats (pages fetched 2026-12-08), named with the game in front
    // because a lobby finds its game by the format name alone and another game already publishes "standard".
    // Each constructed one is the same rule - at least 60 cards, at most four copies of a name except basic
    // lands (CR 100.2a), 20 life, 7 cards, one-on-one - over its own legality list.
    // ------------------------------------------------------------------------------------------------

    private static MagicFormat ConstructedList(string name, string displayName, string legalityKey, int? restrictedCopies = null) => new()
    {
        Name = name,
        DisplayName = displayName,
        MaxCopiesPerCard = 4,
        DeckSize = new DeckSizeRange(60, null),
        StartingHandSize = 7,
        StartingLife = 20,
        LegalityKey = legalityKey,
        RestrictedCopies = restrictedCopies,
        MinPlayers = 2,
        MaxPlayers = 2,
        OfficialRules = true,
    };

    /// <summary>Standard: the most recent sets, rotating once a year.</summary>
    public static MagicFormat Standard { get; } = ConstructedList("magic-standard", "Standard", "standard");

    /// <summary>Pioneer: Return to Ravnica forward, non-rotating.</summary>
    public static MagicFormat Pioneer { get; } = ConstructedList("magic-pioneer", "Pioneer", "pioneer");

    /// <summary>Modern: the sets of the last two decades, non-rotating.</summary>
    public static MagicFormat Modern { get; } = ConstructedList("magic-modern", "Modern", "modern");

    /// <summary>Legacy: every set, with a banned list.</summary>
    public static MagicFormat Legacy { get; } = ConstructedList("magic-legacy", "Legacy", "legacy");

    /// <summary>Vintage: every set, a banned list and a restricted list of single copies.</summary>
    public static MagicFormat Vintage { get; } = ConstructedList("magic-vintage", "Vintage", "vintage", restrictedCopies: 1);

    /// <summary>Pauper: cards released at common rarity.</summary>
    public static MagicFormat Pauper { get; } = ConstructedList("magic-pauper", "Pauper", "pauper");

    /// <summary>Historic: MTG Arena's non-rotating format, digital cards included.</summary>
    public static MagicFormat Historic { get; } = ConstructedList("magic-historic", "Historic", "historic");

    /// <summary>Timeless: MTG Arena's every-card format with a restricted list.</summary>
    public static MagicFormat Timeless { get; } = ConstructedList("magic-timeless", "Timeless", "timeless", restrictedCopies: 1);

    /// <summary>Alchemy: MTG Arena's Standard with digital and rebalanced cards.</summary>
    public static MagicFormat Alchemy { get; } = ConstructedList("magic-alchemy", "Alchemy", "alchemy");

    /// <summary>
    /// Commander 1v1: the Commander rules (CR 903) at a table of two.
    /// </summary>
    /// <remarks>
    /// The official page says 100 cards (99 + 1 commander), one of each card except basic lands, a legendary
    /// creature as commander and two players. It names no life total, so CR 903.7's 40 stands. The card pool
    /// is the Commander legality list; colour identity comes from <see cref="MagicColorIdentity"/>.
    /// </remarks>
    public static MagicFormat CommanderOneVersusOne { get; } = new()
    {
        Name = "magic-commander-1v1",
        DisplayName = "Commander 1v1",
        MaxCopiesPerCard = null,
        CommanderMaxCopies = 1,
        UniqueCardNames = true,
        DeckSize = new DeckSizeRange(100, 100),
        StartingHandSize = 7,
        StartingLife = CommanderRules.CommanderStartingLife,
        LegalityKey = "commander",
        MinPlayers = 2,
        MaxPlayers = 2,
        OfficialRules = true,
        CommanderTypes = Array.AsReadOnly(new[] { MagicCardTypes.Creature }),
    };

    /// <summary>
    /// Brawl as MTG Arena plays it: 100 cards, a legendary creature or planeswalker as commander, one-on-one.
    /// </summary>
    /// <remarks>
    /// <para>
    /// From the official page: 1 commander plus 99 Brawl-legal cards of the commander's colours, one copy of
    /// each except basic lands, no sideboard, 25 life, a free mulligan, two players. From CR 903.12, which the
    /// page does not contradict: life 30 in a multiplayer game (903.12f), the first mulligan free (903.12g), no
    /// loss to 21 commander damage (903.12h) and basic lands of one type for a colourless commander (903.12e).
    /// </para>
    /// <para>
    /// <b>CR 903.12d says 60 cards and the page says 100.</b> The rule describes Brawl as it began (decks from
    /// Standard, CR 903.12b), which Arena now calls Standard Brawl; the page describes Arena's Brawl, whose
    /// card pool is the <c>brawl</c> legality list. This format follows the page, and the sixty-card one is not
    /// built.
    /// </para>
    /// </remarks>
    public static MagicFormat Brawl { get; } = new()
    {
        Name = "magic-brawl",
        DisplayName = "Brawl",
        MaxCopiesPerCard = null,
        CommanderMaxCopies = 1,
        UniqueCardNames = true,
        DeckSize = new DeckSizeRange(100, 100),
        StartingHandSize = 7,
        StartingLife = 25,
        MultiplayerStartingLife = 30,
        LegalityKey = "brawl",
        MinPlayers = 2,
        MaxPlayers = 2,
        OfficialRules = true,
        CommanderTypes = Array.AsReadOnly(new[] { MagicCardTypes.Creature, MagicCardTypes.Planeswalker }),
        CommanderDamageLoses = false,
        FreeFirstMulligan = true,
        ColorlessCommanderBasicLands = true,
    };

    /// <summary>
    /// Freeform: every card, any number of copies, at least 40 cards, one-on-one.
    /// </summary>
    /// <remarks>
    /// The page's header says "60+" while its rules say "40 card minimum for the main deck"; the rule text is
    /// the more specific of the two and is what this format plays. No legality list: "this format allows all
    /// sets and cards", and no copy limit, basic or not.
    /// </remarks>
    public static MagicFormat Freeform { get; } = new()
    {
        Name = "magic-freeform",
        DisplayName = "Freeform",
        MaxCopiesPerCard = null,
        DeckSize = new DeckSizeRange(40, null),
        StartingHandSize = 7,
        StartingLife = 20,
        MinPlayers = 2,
        MaxPlayers = 2,
        OfficialRules = true,
    };

    /// <summary>
    /// Two-Headed Giant (CR 810), constructed as its official format page has it: two teams of two,
    /// 60-card decks, a shared life total of 30.
    /// </summary>
    /// <remarks>
    /// The name turns the variant on in <see cref="MagicRules"/>: shared team turns, shared life and
    /// poison, the starting team's draw skip (<see cref="MagicTwoHeadedGiant"/>). The page's team-wide
    /// copy limit is checked when the match is admitted, because it is about two decks at once.
    /// </remarks>
    public static MagicFormat TwoHeadedGiant { get; } = new()
    {
        Name = MagicTwoHeadedGiant.FormatName,
        DisplayName = "Two-Headed Giant",
        MaxCopiesPerCard = 4,
        DeckSize = new DeckSizeRange(60, null),
        StartingHandSize = 7,
        StartingLife = MagicTwoHeadedGiant.StartingLife,
        TeamFormat = true,
        // Two teams of two (official page); the lobby refuses another table before a room exists.
        MinPlayers = 4,
        MaxPlayers = 4,
    };

    /// <summary>
    /// Two-Headed Giant Commander, as the official Two-Headed Giant page has it: two teams of two with shared team
    /// turns (CR 810), each deck a legal Commander deck by itself ("99 card deck + a Commander card ... no unified
    /// construction"), each team at 60 shared life, and a team loses when it takes 21 or more damage from a single
    /// commander or has fifteen or more poison counters.
    /// </summary>
    /// <remarks>
    /// The deck is a Commander deck (CR 903.5, the Commander legality list, colour identity from
    /// <see cref="MagicColorIdentity"/>) led by a legendary creature, or by a planeswalker that says it can be your commander
    /// (CR 903.3a, <see cref="CommanderByOwnText"/>). The team's commander damage is the sum over both of its
    /// players, per commander (<c>MagicRules.TwoHeadedGiantCommander.cs</c>); a player's own 21 (CR 903.10a) is part
    /// of that sum and so loses for the team too (CR 810.8a).
    /// </remarks>
    public static MagicFormat TwoHeadedGiantCommander { get; } = new()
    {
        Name = MagicTwoHeadedGiant.CommanderFormatName,
        DisplayName = "Two-Headed Giant Commander",
        MaxCopiesPerCard = null,
        CommanderMaxCopies = 1,
        UniqueCardNames = true,
        DeckSize = new DeckSizeRange(100, 100),
        StartingHandSize = 7,
        StartingLife = MagicTwoHeadedGiant.CommanderStartingLife,
        LegalityKey = "commander",
        TeamFormat = true,
        MinPlayers = 4,
        MaxPlayers = 4,
        OfficialRules = true,
        CommanderTypes = Array.AsReadOnly(new[] { MagicCardTypes.Creature }),
        CommanderByOwnText = true,
    };

    /// <summary>
    /// Oathbreaker (magic.wizards.com/en/formats/oathbreaker): 60 cards exactly - a planeswalker as the Oathbreaker,
    /// an instant or sorcery as its Signature Spell and 58 more - one of each card except basic lands, inside the
    /// Oathbreaker's colour identity, 20 life, a free-for-all of three to five players.
    /// </summary>
    /// <remarks>
    /// Declared here, before <see cref="All"/>, for the reason <see cref="MomirBasic"/> is. The numbers and readings are
    /// <see cref="MagicOathbreaker"/>'s; the commander slot of this record is the Oathbreaker.
    /// </remarks>
    public static MagicFormat Oathbreaker { get; } = MagicOathbreaker.CreateFormat();

    /// <summary>Every format this engine knows, by name.</summary>
    /// <remarks>The Limited event formats are appended from their own file (<see cref="MagicLimitedFormats"/>).</remarks>
    public static IReadOnlyList<MagicFormat> All { get; } = new[]
    {
        Constructed,
        Limited,
        Draft,
        Commander,
        CommanderTeams,
        // Vanguard workstream: Momir Basic (magic.wizards.com/en/formats/momir-basic).
        MomirBasic,
        Archenemy,
        ArchenemyCommander,
        Standard,
        Pioneer,
        Modern,
        Legacy,
        Vintage,
        Pauper,
        Historic,
        Timeless,
        Alchemy,
        CommanderOneVersusOne,
        Brawl,
        Freeform,
        TwoHeadedGiant,
        TwoHeadedGiantCommander,
        // Oathbreaker workstream (magic.wizards.com/en/formats/oathbreaker).
        Oathbreaker,
    }.Concat(MagicLimitedFormats.MatchFormats).ToArray();

    /// <summary>
    /// The format with this name, or null when there is none.
    /// </summary>
    /// <remarks>
    /// <para>
    /// Null rather than a default, because a lobby that asked for "limted" and got Constructed
    /// would start a game nobody asked for, with decks that are illegal in the format they think
    /// they are playing. A format that is not known has to stop the match, not replace itself.
    /// </para>
    /// <para>
    /// Null and empty for no name, not an exception. "No format" is a thing a caller says on purpose
    /// - it is what a match that was not given one looks like - and throwing for it would make the
    /// difference between "unbekannt" and "keines" zu einer_exception statt zu einer unterscheidung.
    /// </para>
    /// </remarks>
    public static MagicFormat? ByName(string? name) =>
        string.IsNullOrWhiteSpace(name)
            ? null
            : All.FirstOrDefault(f => string.Equals(f.Name, name, StringComparison.OrdinalIgnoreCase));
}
