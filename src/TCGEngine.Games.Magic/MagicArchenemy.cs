// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>Which of the CR 904 setups a match plays.</summary>
public enum ArchenemySetup
{
    /// <summary>CR 904.2: one archenemy against one team (the default setup).</summary>
    Team = 0,

    /// <summary>CR 904.12: a free-for-all in which every player is an archenemy with their own scheme deck.</summary>
    SupervillainRumble = 1,
}

/// <summary>
/// The Archenemy casual variant (CR 904) as formats and room options: the keys a room passes to the
/// rules, the scheme-deck rules a host's selection must meet, the automatic scheme decks and the setups
/// this engine can run.
/// </summary>
/// <remarks>
/// <para>
/// Two formats, because Archenemy changes deck construction as well as play: <see cref="FormatName"/>
/// (the official page: every player brings a normal deck of 60 or more cards, CR 904.3 scheme deck of at
/// least twenty with at most two of a name) and <see cref="CommanderFormatName"/> (CR 904.13: Commander
/// decks, a scheme deck of at least ten different names). Supervillain Rumble (CR 904.12) is a setup
/// option of either, not a format.
/// </para>
/// <para>
/// Scheme decks are dealt by the rules from the match seed. A host may name the cards; then every
/// archenemy's scheme deck holds exactly those cards (their own copy, shuffled on its own, CR 103.3a).
/// Without a selection each archenemy gets an automatic deck drawn from <see cref="ArchenemySchemes.Implemented"/>.
/// </para>
/// </remarks>
public static class MagicArchenemy
{
    /// <summary>Archenemy with constructed decks (official format page, CR 904).</summary>
    public const string FormatName = "magic-archenemy";

    /// <summary>Archenemy Commander (CR 904.13).</summary>
    public const string CommanderFormatName = "magic-archenemy-commander";

    /// <summary>Room option: <see cref="SupervillainRumbleValue"/> plays CR 904.12; absent is the CR 904.2 team setup.</summary>
    public const string SetupOptionKey = "magic.archenemy.setup";

    public const string SupervillainRumbleValue = "supervillain-rumble";

    /// <summary>Room option: the host's scheme selection, names joined by <see cref="SelectionSeparator"/>; absent or empty = automatic.</summary>
    public const string SchemesOptionKey = "magic.archenemy.schemes";

    /// <summary>No printed scheme name contains a line break, unlike commas, apostrophes and question marks.</summary>
    public const char SelectionSeparator = '\n';

    /// <summary>CR 904.3: a scheme deck holds at least twenty cards.</summary>
    public const int MinimumDeckSize = 20;

    /// <summary>CR 904.3: no more than two cards with a particular English name.</summary>
    public const int MaximumCopiesPerName = 2;

    /// <summary>CR 904.13d: an Archenemy Commander scheme deck holds at least ten cards, each with a different name.</summary>
    public const int CommanderMinimumDeckSize = 10;

    /// <summary>CR 904.5: the archenemy's starting life total.</summary>
    public const int ArchenemyStartingLife = 40;

    /// <summary>CR 904.5: every other player's starting life total.</summary>
    public const int HeroStartingLife = 20;

    /// <summary>CR 904.13b: the archenemy's starting life total in Archenemy Commander.</summary>
    public const int CommanderArchenemyStartingLife = 60;

    /// <summary>CR 904.13b: the opposing team's shared starting life total in Archenemy Commander.</summary>
    public const int CommanderTeamStartingLife = 60;

    /// <summary>The seat that is the archenemy in the team setup: the first seat, which CR 904.6 also makes the starting player.</summary>
    public const int ArchenemySeat = 0;

    /// <summary>Player resource that marks an archenemy (1). Public: who the archenemy is is announced at the table.</summary>
    public const string ArchenemyResource = "magic.archenemy";

    /// <summary>
    /// Player resource: 1 while CR 904.9 does not happen this turn (All in Good Time, "Schemes can't be set
    /// in motion that turn"), holding the turn number it applies to. Public like the scheme that made it.
    /// </summary>
    public const string NoSchemesTurnResource = "magic.archenemy.no-schemes-turn";

    /// <summary>Refusal: Supervillain Rumble below three players (CR 904.12a, 800.1).</summary>
    public const string RumbleTooFewPlayersRefusal = "Supervillain Rumble is a free-for-all game for three or more players.";

    /// <summary>
    /// Supervillain Rumble's starting life total for every player: the official Archenemy page ("Each player starts with
    /// 40 life") and the Archenemy Commander page ("Each player starts with 40 life as usual for Commander").
    /// </summary>
    public const int RumbleStartingLife = 40;

    public static bool IsArchenemyFormat(MagicFormat? format) =>
        format is not null && (format.Name == FormatName || format.Name == CommanderFormatName);

    public static bool IsArchenemyFormat(string? formatName) =>
        string.Equals(formatName, FormatName, StringComparison.OrdinalIgnoreCase)
        || string.Equals(formatName, CommanderFormatName, StringComparison.OrdinalIgnoreCase);

    public static bool IsCommanderVariant(MagicFormat? format) => format?.Name == CommanderFormatName;

    /// <summary>The setup a match's options ask for; an unknown value is refused, never read as the default.</summary>
    public static ArchenemySetup SetupOf(IReadOnlyDictionary<string, string> options)
    {
        ArgumentNullException.ThrowIfNull(options);
        if (!options.TryGetValue(SetupOptionKey, out var value))
            return ArchenemySetup.Team;
        return value == SupervillainRumbleValue
            ? ArchenemySetup.SupervillainRumble
            : throw new NotSupportedException($"Unknown Archenemy setup '{value}'.");
    }

    /// <summary>
    /// Why this setup cannot be played with this many players, or null when it can. The one place that
    /// decides which CR 904 setups the engine runs; the lobby, the room and the rules all ask it.
    /// </summary>
    /// <remarks>
    /// The team setup (CR 904.2) runs with any number of heroes: with one hero both teams are single players and
    /// the duel's turn structure plays it exactly; with more, the archenemy's team and the heroes' team share their
    /// turns (CR 805, <see cref="TeamTurnsFor"/>), which also attacks several heroes in one combat (CR 805.10b).
    /// Supervillain Rumble runs with three or more players: a free-for-all of more than two players plays the attack
    /// multiple players option (CR 904.12a, 802), every opponent a defending player in each combat.
    /// </remarks>
    public static string? SetupRefusal(ArchenemySetup setup, int players) => setup switch
    {
        ArchenemySetup.SupervillainRumble when players < 3 => RumbleTooFewPlayersRefusal,
        _ => null,
    };

    /// <summary>
    /// Whether this setup at a table of this size plays the shared team turns option (CR 805): the team setup once
    /// the heroes' team has more than one player (CR 904.2). With one hero the option changes nothing and is not used.
    /// </summary>
    public static bool SharesTeamTurns(ArchenemySetup setup, int players) => setup == ArchenemySetup.Team && players > 2;

    /// <summary>The setup an options value names, without throwing: null for a value <see cref="SetupOf"/> refuses.</summary>
    internal static ArchenemySetup? TrySetupOf(IReadOnlyDictionary<string, string> options) =>
        !options.TryGetValue(SetupOptionKey, out var value) ? ArchenemySetup.Team
        : value == SupervillainRumbleValue ? ArchenemySetup.SupervillainRumble : null;

    /// <summary>
    /// The two teams of the CR 904.2 setup for a table in seat order: the archenemy - the first seat (CR 904.2a) -
    /// alone, against every other player (904.2b).
    /// </summary>
    /// <remarks>
    /// The archenemy's team takes the first turn (CR 904.6) and does not skip its first draw step (CR 103.8c, and
    /// the official format page: "They still draw a card during their first draw step"). Every life total stays
    /// individual (CR 904.5) and nobody wins or loses as a team. Archenemy Commander is the exception: the
    /// opposing team shares a life total of 60 (CR 904.13b) but not its poison counters (904.13c).
    /// </remarks>
    public static MagicTeamTurns TeamTurnsFor(IReadOnlyList<PlayerId> seats, bool commanderVariant)
    {
        ArgumentNullException.ThrowIfNull(seats);
        if (seats.Count < 2)
            throw new ArgumentException("An Archenemy game needs the archenemy and at least one other player.", nameof(seats));
        return new MagicTeamTurns
        {
            Teams =
            [
                new MagicTeam { Players = [seats[ArchenemySeat]] },
                new MagicTeam
                {
                    Players = seats.Where((_, seat) => seat != ArchenemySeat).ToArray(),
                    SharedStartingLife = commanderVariant ? CommanderTeamStartingLife : null,
                },
            ],
            StartingTeam = 0,
            StartingTeamSkipsFirstDraw = false,
        };
    }

    /// <summary>The seats that are archenemies: the first seat in the team setup (CR 904.2a), every seat in Supervillain Rumble (904.12b).</summary>
    public static IReadOnlyList<int> ArchenemySeats(ArchenemySetup setup, int players) =>
        setup == ArchenemySetup.SupervillainRumble ? Enumerable.Range(0, players).ToArray() : [ArchenemySeat];

    /// <summary>Starting life per CR 904.5 / 904.13b; Supervillain Rumble makes every player an archenemy (904.12c) with <see cref="RumbleStartingLife"/>.</summary>
    public static int StartingLife(bool commanderVariant, bool archenemy) =>
        commanderVariant
            ? archenemy ? CommanderArchenemyStartingLife : CommanderTeamStartingLife
            : archenemy ? ArchenemyStartingLife : HeroStartingLife;

    /// <summary>The scheme names the rules can run, in catalogue order.</summary>
    public static IReadOnlyList<string> Implemented => ArchenemySchemes.Implemented;

    /// <summary>The implemented schemes with their printed text, for a lobby's picker.</summary>
    public static IReadOnlyList<SchemeCard> ImplementedCards =>
        Implemented.Select(name => SchemeCatalogue.Find(name)
            ?? throw new InvalidOperationException($"Implemented scheme {name} is not in the scheme catalogue.")).ToArray();

    /// <summary>The selection as the option value; order is kept, the rules shuffle anyway.</summary>
    public static string FormatSelection(IEnumerable<string> names) => string.Join(SelectionSeparator, names);

    /// <summary>The option value as names; null or empty is the automatic deck.</summary>
    public static IReadOnlyList<string> ParseSelection(string? value) =>
        string.IsNullOrEmpty(value) ? Array.Empty<string>() : value.Split(SelectionSeparator);

    /// <summary>Cards in an automatic scheme deck: the rules' minimum for the variant.</summary>
    public static int AutomaticDeckSize(bool commanderVariant) => commanderVariant ? CommanderMinimumDeckSize : MinimumDeckSize;

    /// <summary>
    /// Why a host's selection cannot be a scheme deck (CR 904.3, or 904.13d in Archenemy Commander), or
    /// null when it can. An empty selection is valid: it means the automatic deck.
    /// </summary>
    public static string? ValidateSelection(IReadOnlyList<string>? names, bool commanderVariant)
    {
        if (names is null || names.Count == 0)
            return null;

        foreach (var name in names)
        {
            if (SchemeCatalogue.Find(name) is null)
                return $"'{name}' is not a scheme card.";
            if (!Implemented.Contains(name, StringComparer.Ordinal))
                return $"The scheme '{name}' is not supported yet.";
        }

        var groups = names.GroupBy(name => name, StringComparer.Ordinal).ToArray();
        if (commanderVariant)
        {
            if (groups.FirstOrDefault(group => group.Count() > 1) is { } twice)
                return $"An Archenemy Commander scheme deck may hold '{twice.Key}' only once.";
            if (names.Count < CommanderMinimumDeckSize)
                return $"An Archenemy Commander scheme deck needs at least {CommanderMinimumDeckSize} cards; {names.Count} are selected.";
            return null;
        }

        if (groups.FirstOrDefault(group => group.Count() > MaximumCopiesPerName) is { } many)
            return $"A scheme deck may hold at most {MaximumCopiesPerName} copies of '{many.Key}'; {many.Count()} are selected.";
        if (names.Count < MinimumDeckSize)
            return $"A scheme deck needs at least {MinimumDeckSize} cards; {names.Count} are selected.";
        return null;
    }

    /// <summary>
    /// An automatic scheme deck drawn from the implemented schemes with the match's random source:
    /// <see cref="AutomaticDeckSize"/> cards, as many different names as there are, and only then second
    /// copies (CR 904.3's limit of two); Archenemy Commander never repeats a name (904.13d).
    /// </summary>
    public static IReadOnlyList<string> AutomaticDeck(IRandomSource rng, bool commanderVariant)
    {
        ArgumentNullException.ThrowIfNull(rng);
        var size = AutomaticDeckSize(commanderVariant);
        var copies = commanderVariant ? 1 : MaximumCopiesPerName;
        var names = Implemented.ToArray();
        if (names.Length * copies < size)
            throw new InvalidOperationException(
                $"{names.Length} implemented schemes cannot fill an automatic scheme deck of {size}.");

        var deck = new List<string>(size);
        for (var round = 0; round < copies && deck.Count < size; round++)
        {
            var order = Shuffled(names, rng);
            deck.AddRange(order.Take(size - deck.Count));
        }
        return deck;
    }

    private static string[] Shuffled(string[] names, IRandomSource rng)
    {
        var order = names.ToArray();
        for (var index = order.Length - 1; index > 0; index--)
        {
            var other = rng.NextUnbiasedInt(index + 1);
            (order[index], order[other]) = (order[other], order[index]);
        }
        return order;
    }
}
