// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

namespace TCGEngine.Games.Magic;

/// <summary>
/// The Vanguard casual variant (CR 902) as a room option: the keys a room passes to the rules, the numbers
/// the variant changes, and the avatars the rules can run.
/// </summary>
/// <remarks>
/// <para>
/// A room option like <see cref="MagicPlanechase"/>, not a <see cref="MagicFormat"/>: Vanguard "uses all the
/// normal rules for a Magic game, with the following additions" (CR 902.1), so it adds an avatar to whatever
/// game is played. The one format built on it, Momir Basic (<see cref="MagicMomirBasic"/>), switches it on by
/// itself and fixes the avatar.
/// </para>
/// <para>
/// Each player plays one face-up vanguard card that stays in the command zone for the whole game (CR 902.3,
/// 313.2). Its owner starts at 20 plus its life modifier (CR 902.4), draws seven plus its hand modifier
/// (CR 902.5, also for a mulligan, 902.5a) and keeps a maximum hand size of seven plus its hand modifier
/// (CR 902.5b). Which seat plays which avatar is the host's choice: one avatar for every seat
/// (<see cref="AvatarOptionKey"/>), or one per seat (<see cref="SeatsOptionKey"/>), where a seat without a name is
/// dealt one at random from <see cref="Implemented"/> with the match seed; with neither, every seat is dealt one.
/// </para>
/// </remarks>
public static class MagicVanguard
{
    /// <summary>Room option: <see cref="EnabledValue"/> turns the variant on; anything else or absent is off.</summary>
    public const string OptionKey = "magic.vanguard";

    public const string EnabledValue = "on";

    /// <summary>Room option: the avatar every seat plays, by English name; absent or empty = dealt from the seed.</summary>
    public const string AvatarOptionKey = "magic.vanguard.avatar";

    /// <summary>
    /// Room option: the avatar of each seat in seat order, joined by <see cref="SeatSeparator"/>; an empty entry is a seat
    /// whose avatar is dealt at random from <see cref="Implemented"/>. Absent = every seat is dealt one (or
    /// <see cref="AvatarOptionKey"/>'s).
    /// </summary>
    public const string SeatsOptionKey = "magic.vanguard.seats";

    /// <summary>No vanguard card name contains a line break, unlike commas, apostrophes and hyphens.</summary>
    public const char SeatSeparator = '\n';

    /// <summary>The card type (CR 205.2a, 313.1), the whole type line of every vanguard card.</summary>
    public const string VanguardType = "Vanguard";

    /// <summary>CR 902.4 / 103.4: the life total a vanguard's life modifier is applied to.</summary>
    public const int BaseStartingLife = 20;

    /// <summary>CR 902.5 / 902.5b / 402.2: the hand size a vanguard's hand modifier is applied to.</summary>
    public const int BaseHandSize = 7;

    /// <summary>The Momir Basic avatar.</summary>
    public const string MomirVig = VanguardImplementation.MomirVig;

    public static bool IsEnabled(IReadOnlyDictionary<string, string> options) =>
        options.TryGetValue(OptionKey, out var value) && value == EnabledValue;

    /// <summary>The vanguard names the rules can run, in catalogue order.</summary>
    public static IReadOnlyList<string> Implemented => VanguardImplementation.Names;

    /// <summary>
    /// Whether this avatar can be played at a table of <paramref name="players"/> (CR 802): every avatar at two seats or when
    /// teams share their turns; at a larger table without shared turns every one but Momir Vig, whose random creature tokens
    /// the free-for-all card gate never sees (<see cref="ValidateRoom"/>).
    /// </summary>
    public static bool PlaysAt(string name, int players, bool sharedTeamTurns = false) =>
        players <= 2 || sharedTeamTurns || name != MomirVig;

    /// <summary>
    /// The implemented avatars a seat at this table is dealt from at random, in <see cref="Implemented"/> order (a two-seat
    /// table deals from all of them, exactly as before).
    /// </summary>
    public static IReadOnlyList<string> ImplementedAt(int players, bool sharedTeamTurns = false) =>
        players <= 2 || sharedTeamTurns ? Implemented : Implemented.Where(name => PlaysAt(name, players)).ToArray();

    /// <summary>The implemented avatars with their printed text and modifiers, for a lobby's picker.</summary>
    public static IReadOnlyList<VanguardCard> ImplementedCards =>
        Implemented.Select(name => VanguardCatalogue.Find(name)
            ?? throw new InvalidOperationException($"Implemented vanguard {name} is not in the Vanguard catalogue.")).ToArray();

    /// <summary>
    /// The printed sentences of an implemented avatar the rules run as static abilities (CR 604.1, 902.7); every other
    /// sentence is one of its triggered or activated abilities. Empty for an avatar that prints none.
    /// </summary>
    public static IReadOnlyList<string> StaticSentences(string name) => VanguardStatics.LinesOf(name).Select(line => line.Text).ToArray();

    /// <summary>The per-seat choice as the option value (an empty name is a random seat).</summary>
    public static string FormatSeats(IEnumerable<string?> names) => string.Join(SeatSeparator, names.Select(name => name ?? string.Empty));

    /// <summary>The option value as one entry per seat; null or empty is no per-seat choice.</summary>
    public static IReadOnlyList<string> ParseSeats(string? value) =>
        string.IsNullOrEmpty(value) ? Array.Empty<string>() : value.Split(SeatSeparator);

    /// <summary>CR 902.4: 20 plus or minus the life modifier.</summary>
    public static int StartingLife(VanguardCard avatar)
    {
        ArgumentNullException.ThrowIfNull(avatar);
        return BaseStartingLife + avatar.LifeModifier;
    }

    /// <summary>
    /// CR 902.5: the starting hand size, seven as modified by the hand modifier. A table that deals another
    /// number than seven applies the modifier to that number.
    /// </summary>
    public static int StartingHandSize(VanguardCard avatar, int baseHandSize = BaseHandSize)
    {
        ArgumentNullException.ThrowIfNull(avatar);
        return Math.Max(0, baseHandSize + avatar.HandModifier);
    }

    /// <summary>CR 902.5b: the maximum hand size, seven as modified by the hand modifier.</summary>
    public static int MaximumHandSize(VanguardCard avatar)
    {
        ArgumentNullException.ThrowIfNull(avatar);
        return Math.Max(0, BaseHandSize + avatar.HandModifier);
    }

    /// <summary>
    /// Why a room or a match with these settings cannot be played as Vanguard, or null when it can - or when it
    /// does not play Vanguard at all. One answer for the lobby (<c>LobbyRegistry.CreateLobby</c>), the admission of
    /// a match (<see cref="MagicRules.PreflightMatch"/>) and a setup driven without one.
    /// </summary>
    /// <param name="enabled">The <see cref="OptionKey"/> switch; Momir Basic switches the variant on by itself.</param>
    /// <param name="avatar">The host's avatar for every seat, or null/empty for none.</param>
    /// <param name="formatName">The format the room names, if any.</param>
    /// <param name="commander">Whether the room asked for the Commander rules.</param>
    /// <param name="players">The number of seats, when known.</param>
    /// <param name="seats">The host's avatar per seat (an empty name is a random seat), or null/empty for none.</param>
    /// <param name="sharedTeamTurns">Whether the match shares team turns for another reason (a rules object switched on directly).</param>
    public static string? ValidateRoom(bool enabled, string? avatar, string? formatName, bool commander, int? players = null,
        IReadOnlyList<string>? seats = null, bool sharedTeamTurns = false)
    {
        var format = MagicFormat.ByName(formatName);
        var momirBasic = MagicMomirBasic.Is(format);
        var perSeat = seats is { Count: > 0 };
        if (!enabled && !momirBasic)
        {
            if (perSeat)
                return "Vanguard cards were chosen for the seats, but Vanguard is off.";
            return string.IsNullOrEmpty(avatar) ? null : "A vanguard card was chosen, but Vanguard is off.";
        }
        // The Oathbreaker page starts every player at 20 life; CR 902.4 starts a vanguard player at 20 plus the modifier.
        if (format?.HasSignatureSpell == true)
            return "Vanguard cannot be played together with Oathbreaker: no rule says whether a player starts at the Oathbreaker page's 20 life or at 20 plus the vanguard card's life modifier (CR 902.4).";
        if (commander || format?.CommanderMaxCopies is not null)
            return "Vanguard cannot be played together with Commander: the two variants give different starting life totals (CR 902.4, 903.7).";
        // CR 810.4 / 904.5 against CR 902.4: no rule says which starting life wins, so the pairing is refused.
        if (format is { TeamFormat: true })
            return "Vanguard cannot be played together with Two-Headed Giant: the team's shared life total and each player's vanguard starting life conflict (CR 810.4, 902.4).";
        if (MagicArchenemy.IsArchenemyFormat(format))
            return "Vanguard cannot be played together with Archenemy: the archenemy's starting life total and each player's vanguard starting life conflict (CR 904.5, 902.4).";
        if (MagicLimitedFormats.IsEventFormat(formatName))
            return "Vanguard cannot be played in the matches of a Limited event.";
        if (momirBasic && players is { } table && table != MagicMomirBasic.Players)
            return $"Momir Basic is played by exactly {MagicMomirBasic.Players} players, but the match has {table}.";
        if (!string.IsNullOrEmpty(avatar) && perSeat)
            return "Choose one vanguard card for every seat or one for each seat, not both.";
        if (momirBasic && !string.IsNullOrEmpty(avatar) && avatar != MagicMomirBasic.Avatar)
            return $"Momir Basic is played with {MagicMomirBasic.Avatar}, not with '{avatar}'.";
        // CR 802: a table of more than two players without shared turns lets creatures attack several players, and its
        // admission refuses every deck card MagicMultiplayerAttackCardGate names. Momir Vig's tokens are copies of creature
        // cards chosen at random from the whole certified catalogue, which that gate never sees (exact or absent).
        if (players is { } seated && !PlaysAt(MomirVig, seated, sharedTeamTurns || MagicTeamTurns.UsedBy(formatName, seated))
            && (avatar == MomirVig || perSeat && seats!.Contains(MomirVig, StringComparer.Ordinal)))
            return "Momir Vig, Simic Visionary Avatar cannot be played at a table of three or more players that does not share team turns: its tokens copy random creature cards, and some of those cards cannot be played when creatures may attack several players (CR 802).";
        if (perSeat)
        {
            if (players is { } count && seats!.Count != count)
                return $"Vanguard cards were chosen for {seats.Count} seats, but the match has {count}.";
            foreach (var name in seats!)
            {
                if (string.IsNullOrEmpty(name)) continue;
                if (momirBasic && name != MagicMomirBasic.Avatar)
                    return $"Momir Basic is played with {MagicMomirBasic.Avatar}, not with '{name}'.";
                if (ValidateAvatar(name) is { } seatError)
                    return seatError;
            }
            return null;
        }
        return ValidateAvatar(avatar);
    }

    /// <summary>
    /// Why a host's avatar cannot be played, or null when it can. Null or empty is valid: it means the avatars
    /// are dealt from the seed.
    /// </summary>
    public static string? ValidateAvatar(string? name)
    {
        if (string.IsNullOrEmpty(name))
            return null;
        if (VanguardCatalogue.Find(name) is null)
            return $"'{name}' is not a vanguard card.";
        if (!Implemented.Contains(name, StringComparer.Ordinal))
            return $"The vanguard card '{name}' is not supported yet.";
        return null;
    }
}

/// <summary>
/// The vanguard cards whose abilities the rules run exactly, next to their implementation
/// (<see cref="VanguardAvatars"/>, <see cref="VanguardStatics"/>, <see cref="MomirVigAbility"/>). A name stays here only
/// with every ability of the card running as its Oracle text says; <see cref="VanguardAvatars"/> refuses to build one
/// whose printed sentence is not read, and each name has its own test.
/// </summary>
internal static class VanguardImplementation
{
    internal const string AshlingThePilgrim = "Ashling the Pilgrim Avatar";
    internal const string Barrin = "Barrin";
    internal const string ErhnamDjinn = "Erhnam Djinn Avatar";
    internal const string Ertai = "Ertai";
    internal const string Gix = "Gix";
    internal const string GoblinWarchief = "Goblin Warchief Avatar";
    internal const string HellsCaretaker = "Hell's Caretaker Avatar";
    internal const string LoxodonHierarch = "Loxodon Hierarch Avatar";
    internal const string Lyna = "Lyna";
    internal const string Maraxus = "Maraxus";
    internal const string MomirVig = "Momir Vig, Simic Visionary Avatar";
    internal const string Morinfen = "Morinfen Avatar";
    internal const string Multani = "Multani";
    internal const string OniOfWildPlaces = "Oni of Wild Places Avatar";
    internal const string Orim = "Orim";
    internal const string RakshaGoldenCub = "Raksha Golden Cub Avatar";
    internal const string ReaperKing = "Reaper King Avatar";
    internal const string Rith = "Rith, the Awakener Avatar";
    internal const string RoyalAssassin = "Royal Assassin Avatar";
    internal const string RumblingSlum = "Rumbling Slum Avatar";
    internal const string Selenia = "Selenia";
    internal const string Serra = "Serra";
    internal const string SerraAngel = "Serra Angel Avatar";
    internal const string SidarKondo = "Sidar Kondo";
    internal const string SliverQueenBroodMother = "Sliver Queen, Brood Mother";
    internal const string StalkingTiger = "Stalking Tiger Avatar";
    internal const string Tahngarth = "Tahngarth";
    internal const string Takara = "Takara";
    internal const string TwoHeadedGiant = "Two-Headed Giant of Foriys Avatar";
    internal const string Urza = "Urza";
    internal const string Xantcha = "Xantcha";

    /// <summary>The implemented avatars in catalogue order (the catalogue is sorted by name, ordinal).</summary>
    internal static readonly string[] Names =
    [
        AshlingThePilgrim, Barrin, ErhnamDjinn, Ertai, Gix, GoblinWarchief, HellsCaretaker, LoxodonHierarch, Lyna, Maraxus,
        MomirVig, Morinfen, Multani, OniOfWildPlaces, Orim, RakshaGoldenCub, ReaperKing, Rith, RoyalAssassin, RumblingSlum,
        Selenia, Serra, SerraAngel, SidarKondo, SliverQueenBroodMother, StalkingTiger, Tahngarth, Takara, TwoHeadedGiant,
        Urza, Xantcha,
    ];
}
