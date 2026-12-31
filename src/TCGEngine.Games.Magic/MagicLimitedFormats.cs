// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

namespace TCGEngine.Games.Magic;

/// <summary>How the cards of a Limited event reach the players before deck building.</summary>
public enum LimitedEventKind
{
    /// <summary>Sealed Deck: six packs per player, opened (official page "Sealed Deck").</summary>
    Sealed,

    /// <summary>Team Sealed Deck: two teams of three, twelve packs per team (official page "Team Sealed Deck").</summary>
    TeamSealed,

    /// <summary>Booster Draft: three packs per player, one card per pick, left/right/left (official page "Booster Draft").</summary>
    BoosterDraft,

    /// <summary>Pick-Two Draft: three packs per player, two cards per pick (official page "Pick-Two Draft").</summary>
    PickTwoDraft,

    /// <summary>Team Booster Draft: two teams of three in alternating seats (official page "Team Booster Draft").</summary>
    TeamDraft,

    /// <summary>
    /// Two-Headed Giant Sealed Deck: teams of two share the pool of eight packs and each builds a 40-card deck from
    /// it; the matches are Two-Headed Giant games (official Two-Headed Giant page, "Limited"; Magic Tournament Rules
    /// 9.6; CR 100.4c).
    /// </summary>
    TwoHeadedGiantSealed,

    /// <summary>
    /// Two-Headed Giant Booster Draft: each team drafts as one seat from six packs, two cards a pick, left and right
    /// alternating, into one team pool (Magic Tournament Rules 9.6-9.7).
    /// </summary>
    TwoHeadedGiantDraft,

    /// <summary>
    /// Commander Draft: three 20-card packs per player, two cards a pick, a 60-card deck led by a commander from the
    /// pool, free-for-all games of three to five at 40 life (CR 903.13; official page "Commander Limited").
    /// </summary>
    CommanderDraft,
}

/// <summary>Which family of booster a Limited format opens.</summary>
public enum LimitedSetKind
{
    /// <summary>The 15-card draft booster of the core sets (<see cref="BoosterCollation.CoreSetDraftBooster"/>).</summary>
    CoreSet,

    /// <summary>The 20-card draft boosters of the sets made for Commander Draft (CR 903.13a, the Commander Limited page).</summary>
    CommanderDraft,
}

/// <summary>
/// The kind of table a Limited format's matches are played at. A card is dealt only when the admission of that
/// table runs it, so a pack is certified per table (<see cref="MagicLimitedCertification"/>).
/// </summary>
public enum LimitedTable
{
    /// <summary>One-on-one games (Sealed, the drafts, the three-player team formats' individual matches).</summary>
    Duel,

    /// <summary>Two-Headed Giant games (CR 810): the shared-team-turns card gate applies (<see cref="MagicTeamCardGate"/>).</summary>
    TwoHeadedGiant,

    /// <summary>Commander free-for-all games of three to five (CR 903.2, 903.13g).</summary>
    CommanderFreeForAll,
}

/// <summary>
/// One Limited format: the event that produces the card pools (packs, picks, teams) and the deck rules of the
/// matches played afterwards.
/// </summary>
/// <remarks>
/// <para>
/// The numbers come from the official format pages (magic.wizards.com/en/formats, archived 2026-12-08), the Magic
/// Tournament Rules (effective 2026-02-27, section 9 for Two-Headed Giant) and the comprehensive rules: a limited
/// deck is at least 40 cards built only from the player's product and basic land cards (CR 100.2b), it may contain
/// as many duplicates as the product holds (CR 100.2b), and everything in the pool that is not in the deck is the
/// sideboard (CR 100.4b; 100.4c for Two-Headed Giant; 100.4d for other teams). Commander Draft changes the deck to
/// at least 60 cards led by a commander (CR 903.13f).
/// </para>
/// <para>
/// <see cref="MatchFormat"/> is a <see cref="MagicFormat"/> like any other, so a started match validates its deck
/// size through the same path every room uses. It cannot check that a deck came from a pool - a format is a set of
/// numbers - so a plain room refuses these names (<see cref="IsEventFormat"/>) and only a Limited event, which owns
/// the pools, starts matches with them.
/// </para>
/// </remarks>
public sealed record MagicLimitedFormat
{
    public required LimitedEventKind Kind { get; init; }

    /// <summary>The deck rules of the matches; its name is the format's name.</summary>
    public required MagicFormat MatchFormat { get; init; }

    public string Name => MatchFormat.Name;
    public string DisplayName => MatchFormat.DisplayName;

    public required int MinPlayers { get; init; }
    public required int MaxPlayers { get; init; }

    /// <summary>Packs each player opens (sealed) or drafts (draft). Team formats open per team, see <see cref="PacksPerTeam"/>.</summary>
    public int PacksPerPlayer { get; init; }

    /// <summary>Team Sealed and Two-Headed Giant: packs a team opens (sealed) or drafts (Two-Headed Giant draft) together.</summary>
    public int PacksPerTeam { get; init; }

    /// <summary>Cards taken from a pack before passing it; zero for a sealed format.</summary>
    public int PicksPerPass { get; init; }

    /// <summary>A team format: Team Sealed and Team Booster Draft (two teams of three), and Two-Headed Giant (teams of two).</summary>
    public bool Teams { get; init; }

    public int TeamSize { get; init; }

    /// <summary>
    /// The matches are Two-Headed Giant games between two teams of two (CR 810), and the event pairs teams, not
    /// players (Magic Tournament Rules 9.1: all players of both teams play in the same game).
    /// </summary>
    public bool TwoHeadedGiant { get; init; }

    /// <summary>
    /// A team drafts as one seat: it chooses <see cref="PicksPerPass"/> cards from a pack and passes the rest to the
    /// team on its left (Magic Tournament Rules 9.7); the cards become the team's pool.
    /// </summary>
    public bool TeamPicks { get; init; }

    /// <summary>Each deck names a commander from its player's pool (CR 903.13e-f).</summary>
    public bool CommanderFromPool { get; init; }

    /// <summary>The booster family the format opens.</summary>
    public LimitedSetKind SetKind { get; init; } = LimitedSetKind.CoreSet;

    /// <summary>The table the matches are played at, which decides which cards a pack may hold.</summary>
    public LimitedTable Table => TwoHeadedGiant ? LimitedTable.TwoHeadedGiant
        : CommanderFromPool ? LimitedTable.CommanderFreeForAll
        : LimitedTable.Duel;

    /// <summary>Whether teammates build their decks from one shared pool (CR 100.4c-d).</summary>
    public bool SharedTeamPool => Kind is LimitedEventKind.TeamSealed or LimitedEventKind.TwoHeadedGiantSealed or LimitedEventKind.TwoHeadedGiantDraft;

    /// <summary>The draft rounds: one per pack a drafting seat (a player, or a team that drafts as one) opens.</summary>
    public int DraftRounds => TeamPicks ? PacksPerTeam : PacksPerPlayer;

    public bool IsDraft => PicksPerPass > 0;

    /// <summary>The official page the numbers are from.</summary>
    public required string OfficialPage { get; init; }
}

/// <summary>The Limited formats this module runs as events.</summary>
public static class MagicLimitedFormats
{
    /// <summary>CR 100.2b: a limited deck has a minimum deck size of 40 cards.</summary>
    public const int MinimumDeckSize = 40;

    /// <summary>CR 903.13f(1): a Commander Draft deck must contain at least 60 cards, and there is no maximum.</summary>
    public const int CommanderDraftMinimumDeckSize = 60;

    /// <summary>
    /// A server bound on a submitted deck, not a game rule: CR 100.2b sets no maximum, and no Limited deck comes near
    /// it, but a request may not make the server deal ten thousand basic lands.
    /// </summary>
    public const int MaximumDeckSize = 250;

    /// <summary>Draft rounds (CR 905.1a/903.13b: "typically consists of three draft rounds"; every draft page: three packs).</summary>
    public const int DraftRounds = 3;

    /// <summary>Magic Tournament Rules 9.6: "Eight boosters per team are recommended for Two-Headed Giant Sealed Deck".</summary>
    public const int TwoHeadedGiantSealedPacksPerTeam = 8;

    /// <summary>Magic Tournament Rules 9.6: "... and six boosters per team for Two-Headed Giant Booster Draft".</summary>
    public const int TwoHeadedGiantDraftPacksPerTeam = 6;

    private static MagicFormat MatchFormatNamed(string name, string displayName) => new()
    {
        Name = name,
        DisplayName = displayName,
        // CR 100.2b: as many duplicates of a card as the product holds - the event checks the pool, so no number here.
        MaxCopiesPerCard = null,
        DeckSize = new MagicFormat.DeckSizeRange(MinimumDeckSize, null),
        StartingHandSize = 7,
        StartingLife = 20,
    };

    /// <summary>
    /// The match format of the Two-Headed Giant Limited events: a Two-Headed Giant game (CR 810: two teams of two,
    /// shared team turns, a shared life total of 30) whose decks are 40-card Limited decks (official page: "Limited:
    /// Players share a card pool ... 40 card deck").
    /// </summary>
    private static MagicFormat TwoHeadedGiantMatchFormat(string name, string displayName) => MatchFormatNamed(name, displayName) with
    {
        StartingLife = MagicTwoHeadedGiant.StartingLife,
        TeamFormat = true,
        MinPlayers = MagicTwoHeadedGiant.Teams * MagicTwoHeadedGiant.PlayersPerTeam,
        MaxPlayers = MagicTwoHeadedGiant.Teams * MagicTwoHeadedGiant.PlayersPerTeam,
    };

    public static MagicLimitedFormat Sealed { get; } = new()
    {
        Kind = LimitedEventKind.Sealed,
        MatchFormat = MatchFormatNamed("magic-sealed", "Sealed Deck"),
        MinPlayers = 2,
        MaxPlayers = 8,
        PacksPerPlayer = 6,
        OfficialPage = "https://magic.wizards.com/en/formats/sealed-deck",
    };

    public static MagicLimitedFormat TeamSealed { get; } = new()
    {
        Kind = LimitedEventKind.TeamSealed,
        MatchFormat = MatchFormatNamed("magic-team-sealed", "Team Sealed Deck"),
        MinPlayers = 6,
        MaxPlayers = 6,
        PacksPerTeam = 12,
        Teams = true,
        TeamSize = 3,
        OfficialPage = "https://magic.wizards.com/en/formats/team-sealed-deck",
    };

    public static MagicLimitedFormat BoosterDraft { get; } = new()
    {
        Kind = LimitedEventKind.BoosterDraft,
        MatchFormat = MatchFormatNamed("magic-booster-draft", "Booster Draft"),
        MinPlayers = 2,
        MaxPlayers = 8,
        PacksPerPlayer = DraftRounds,
        PicksPerPass = 1,
        OfficialPage = "https://magic.wizards.com/en/formats/booster-draft",
    };

    public static MagicLimitedFormat PickTwoDraft { get; } = new()
    {
        Kind = LimitedEventKind.PickTwoDraft,
        MatchFormat = MatchFormatNamed("magic-pick-two-draft", "Pick-Two Draft"),
        MinPlayers = 4,
        MaxPlayers = 7,
        PacksPerPlayer = DraftRounds,
        PicksPerPass = 2,
        OfficialPage = "https://magic.wizards.com/en/formats/pick-two-draft",
    };

    public static MagicLimitedFormat TeamDraft { get; } = new()
    {
        Kind = LimitedEventKind.TeamDraft,
        MatchFormat = MatchFormatNamed("magic-team-draft", "Team Booster Draft"),
        MinPlayers = 6,
        MaxPlayers = 6,
        PacksPerPlayer = DraftRounds,
        PicksPerPass = 1,
        Teams = true,
        TeamSize = 3,
        OfficialPage = "https://magic.wizards.com/en/formats/team-booster-draft",
    };

    /// <summary>
    /// Two-Headed Giant Sealed Deck: two to four teams of two; each team opens eight packs into one pool (Magic
    /// Tournament Rules 9.6), both players build a deck of at least 40 cards from it, a pool card in at most one of
    /// the two decks, the rest the team's sideboard (CR 100.4c, MTR 9.6: "a shared sideboard").
    /// </summary>
    public static MagicLimitedFormat TwoHeadedGiantSealed { get; } = new()
    {
        Kind = LimitedEventKind.TwoHeadedGiantSealed,
        MatchFormat = TwoHeadedGiantMatchFormat(MagicTwoHeadedGiant.SealedFormatName, "Two-Headed Giant Sealed Deck"),
        MinPlayers = 4,
        MaxPlayers = 8,
        PacksPerTeam = TwoHeadedGiantSealedPacksPerTeam,
        Teams = true,
        TeamSize = MagicTwoHeadedGiant.PlayersPerTeam,
        TwoHeadedGiant = true,
        OfficialPage = "https://magic.wizards.com/en/formats/two-headed-giant",
    };

    /// <summary>
    /// Two-Headed Giant Booster Draft: two to four teams of two sitting together; each team opens one of its six
    /// packs per round, chooses two cards and passes the rest to the team on its left, the direction reversing every
    /// pack ("left-right-left-right-left-right"); the picks are the team's pool (Magic Tournament Rules 9.7).
    /// </summary>
    public static MagicLimitedFormat TwoHeadedGiantDraft { get; } = new()
    {
        Kind = LimitedEventKind.TwoHeadedGiantDraft,
        MatchFormat = TwoHeadedGiantMatchFormat(MagicTwoHeadedGiant.DraftFormatName, "Two-Headed Giant Booster Draft"),
        MinPlayers = 4,
        MaxPlayers = 8,
        PacksPerTeam = TwoHeadedGiantDraftPacksPerTeam,
        PicksPerPass = 2,
        Teams = true,
        TeamSize = MagicTwoHeadedGiant.PlayersPerTeam,
        TwoHeadedGiant = true,
        TeamPicks = true,
        OfficialPage = "https://magic.wizards.com/en/formats/two-headed-giant",
    };

    /// <summary>
    /// Commander Draft (CR 903.13; the official Commander Limited page): four to eight players draft three 20-card
    /// packs two cards at a time, build a deck of at least 60 cards led by a commander from their pool with any
    /// number of a card the pool holds, and play free-for-all Commander games in groups of three to five at 40 life.
    /// </summary>
    public static MagicLimitedFormat CommanderDraft { get; } = new()
    {
        Kind = LimitedEventKind.CommanderDraft,
        MatchFormat = new MagicFormat
        {
            Name = "magic-commander-draft",
            DisplayName = "Commander Draft",
            // CR 903.13f(2): any number of cards with the same name from the pool - the event checks the pool.
            MaxCopiesPerCard = null,
            UniqueCardNames = false,
            // CR 903.8 / 903.13f: one commander, in the deck exactly once.
            CommanderMaxCopies = 1,
            DeckSize = new MagicFormat.DeckSizeRange(CommanderDraftMinimumDeckSize, null),
            StartingHandSize = 7,
            // CR 903.7 / the page: "Each player starts at 40 life".
            StartingLife = CommanderRules.CommanderStartingLife,
            // The page: "Number of Players 3 - 5", "play in groups of four".
            MinPlayers = 3,
            MaxPlayers = 5,
            OfficialRules = true,
            // CR 903.3; the engine's commander is a legendary creature (see MagicFormat.CommanderTypes).
            CommanderTypes = Array.AsReadOnly(new[] { MagicCardTypes.Creature }),
            CommanderByOwnText = true, // CR 903.3a, through CR 903.13f: a planeswalker that says it can be your commander
            // No legality list - the card pool is the drafted product - but colour identity still applies (CR 903.5c-d).
            CommanderIdentityTable = true,
        },
        MinPlayers = 4,
        MaxPlayers = 8,
        PacksPerPlayer = DraftRounds,
        PicksPerPass = 2,
        CommanderFromPool = true,
        SetKind = LimitedSetKind.CommanderDraft,
        OfficialPage = "https://magic.wizards.com/en/formats/commander-limited",
    };

    /// <summary>Every Limited event format, in menu order.</summary>
    public static IReadOnlyList<MagicLimitedFormat> All { get; } = new[]
    {
        Sealed, BoosterDraft, PickTwoDraft, TeamSealed, TeamDraft, TwoHeadedGiantSealed, TwoHeadedGiantDraft, CommanderDraft,
    };

    /// <summary>The match formats, for <see cref="MagicFormat.All"/>.</summary>
    public static IReadOnlyList<MagicFormat> MatchFormats { get; } = All.Select(format => format.MatchFormat).ToArray();

    /// <summary>The Limited format with this name (any case), or null.</summary>
    public static MagicLimitedFormat? ByName(string? name) =>
        string.IsNullOrWhiteSpace(name)
            ? null
            : All.FirstOrDefault(format => string.Equals(format.Name, name.Trim(), StringComparison.OrdinalIgnoreCase));

    /// <summary>Whether a format is played only through a Limited event, never in a plain room.</summary>
    public static bool IsEventFormat(string? name) => ByName(name) is not null;

    /// <summary>
    /// The name a Conspiracy Draft event (CR 905) would have. The format is absent - its draft-matters cards (905.2),
    /// conspiracies in the command zone (905.4) and hidden agenda (702.106) are not implemented, and only 91 of
    /// Conspiracy's 210 and 108 of Conspiracy: Take the Crown's 221 catalogue rows are certified - so an event request
    /// for it is refused with that reason rather than as an unknown name.
    /// </summary>
    public const string ConspiracyDraftName = "magic-conspiracy-draft";
}
