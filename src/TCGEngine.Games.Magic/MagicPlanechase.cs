// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

namespace TCGEngine.Games.Magic;

/// <summary>
/// The Planechase casual variant (CR 901) as a room option: the keys a room passes to the rules,
/// the planar-deck rules a host's card selection must meet, and the cards the rules can run.
/// </summary>
/// <remarks>
/// <para>
/// A room option like <see cref="MagicMulligans"/>, not a <see cref="MagicFormat"/>: Planechase adds
/// rules to whatever game is played (CR 901.1 "uses all the normal rules for a Magic game, with the
/// following additions"), so a Commander or a constructed game can both be played with planes.
/// </para>
/// <para>
/// The planar decks are dealt by the rules from the match seed. A host may name the cards; then every
/// player's planar deck holds exactly those cards (each player has their own copy, CR 901.3, shuffled
/// on its own). Without a selection each player gets <see cref="AutomaticDeckSize"/> different cards
/// drawn from <see cref="Implemented"/>, at most <see cref="MaximumPhenomena"/> of them phenomena.
/// </para>
/// </remarks>
public static class MagicPlanechase
{
    /// <summary>Room option: <see cref="EnabledValue"/> turns the variant on; anything else or absent is off.</summary>
    public const string OptionKey = "magic.planechase";

    public const string EnabledValue = "on";

    /// <summary>Room option: the host's card selection, names joined by <see cref="SelectionSeparator"/>; absent or empty = automatic.</summary>
    public const string PlanesOptionKey = "magic.planechase.planes";

    /// <summary>No printed plane name contains a line break, unlike commas and apostrophes.</summary>
    public const char SelectionSeparator = '\n';

    /// <summary>The special action of CR 116.2i / 901.9: roll the planar die.</summary>
    public const string RollPermission = "magic.planechase.roll";

    /// <summary>CR 901.3: a planar deck holds at least ten cards.</summary>
    public const int MinimumDeckSize = 10;

    /// <summary>CR 901.3: no more than two cards in a planar deck can be phenomenon cards.</summary>
    public const int MaximumPhenomena = 2;

    /// <summary>Cards per player when the host names none: the rules' minimum.</summary>
    public const int AutomaticDeckSize = MinimumDeckSize;

    public static bool IsEnabled(IReadOnlyDictionary<string, string> options) =>
        options.TryGetValue(OptionKey, out var value) && value == EnabledValue;

    /// <summary>
    /// Why Planechase cannot be added to a game of this format at a table of this size, or null when it can. The one
    /// rule the lobby, the client's switch and the match admission share.
    /// </summary>
    /// <remarks>
    /// <para>
    /// <b>Shared team turns</b> (Two-Headed Giant, the Archenemy team setup with more than one hero,
    /// <see cref="MagicTeamTurns.UsedBy"/>) are played: every player of the active team may roll the planar die with
    /// their own cost count (CR 901.12d), the planar controller is the primary player of the active team (CR 901.12b),
    /// and a plane's "you" means each member of the planar controller's team (CR 901.12c). The planes whose text cannot
    /// be applied to a team exactly are kept out by the planar deck instead (<see cref="ImplementedWithSharedTeamTurns"/>,
    /// <see cref="ValidateSelection(IReadOnlyList{string}?, bool)"/>), so the table itself is no longer refused.
    /// </para>
    /// <para>
    /// <b>Limited events.</b> Their matches are started by the event from its pools (<see cref="MagicLimitedFormats"/>),
    /// never by a host's room, and an event adds no variant to them.
    /// </para>
    /// </remarks>
    /// <param name="formatName">The format the room or match names.</param>
    /// <param name="players">The number of seats.</param>
    /// <param name="supervillainRumble">Whether an Archenemy room asked for Supervillain Rumble instead of the team setup.</param>
    /// <param name="sharedTeamTurns">Whether the match shares team turns for another reason (a rules object switched on directly).</param>
    public static string? Refusal(string? formatName, int players, bool supervillainRumble = false, bool sharedTeamTurns = false)
    {
        if (MagicLimitedFormats.IsEventFormat(formatName))
            return "Planechase cannot be played in the matches of a Limited event.";
        return null;
    }

    /// <summary>The plane and phenomenon names the rules can run, in catalogue order.</summary>
    public static IReadOnlyList<string> Implemented => PlanechaseImplementation.Names;

    /// <summary>
    /// The implemented cards that can also be played when teams share their turns (CR 901.12c), in the order of
    /// <see cref="Implemented"/>: the automatic planar deck of a team game draws from these, and a host's selection
    /// for such a table may name only these.
    /// </summary>
    public static IReadOnlyList<string> ImplementedWithSharedTeamTurns =>
        Implemented.Where(PlanechaseRules.PlaysWithTeams).ToArray();

    /// <summary>Whether a table of this format and size shares team turns (the selection rule of <see cref="ValidateSelection(IReadOnlyList{string}?, bool)"/>).</summary>
    public static bool SharesTeamTurns(string? formatName, int players, bool supervillainRumble = false) =>
        MagicTeamTurns.UsedBy(formatName, players, supervillainRumble);

    /// <summary>The implemented cards with their printed text, for a lobby's picker.</summary>
    public static IReadOnlyList<PlanechaseCard> ImplementedCards =>
        Implemented.Select(name => PlanechaseCatalogue.Find(name)
            ?? throw new InvalidOperationException($"Implemented plane {name} is not in the Planechase catalogue.")).ToArray();

    /// <summary>The selection as the option value; order is kept, the rules shuffle anyway.</summary>
    public static string FormatSelection(IEnumerable<string> names) => string.Join(SelectionSeparator, names);

    /// <summary>The option value as names; null or empty is the automatic deck.</summary>
    public static IReadOnlyList<string> ParseSelection(string? value) =>
        string.IsNullOrEmpty(value) ? Array.Empty<string>() : value.Split(SelectionSeparator);

    /// <summary>
    /// Why a host's selection cannot be a planar deck (CR 901.3), or null when it can. An empty
    /// selection is valid: it means the automatic deck.
    /// </summary>
    public static string? ValidateSelection(IReadOnlyList<string>? names) => ValidateSelection(names, sharedTeamTurns: false);

    /// <summary>
    /// <see cref="ValidateSelection(IReadOnlyList{string}?)"/> for a table that may share team turns: there every card
    /// must also be one of <see cref="ImplementedWithSharedTeamTurns"/> (CR 901.12c).
    /// </summary>
    public static string? ValidateSelection(IReadOnlyList<string>? names, bool sharedTeamTurns)
    {
        if (names is null || names.Count == 0)
            return null;

        foreach (var name in names)
        {
            if (PlanechaseCatalogue.Find(name) is null)
                return $"'{name}' is not a plane or phenomenon card.";
            if (!Implemented.Contains(name, StringComparer.Ordinal))
                return $"The plane '{name}' is not supported yet.";
            if (sharedTeamTurns && !PlanechaseRules.PlaysWithTeams(name))
                return $"'{name}' cannot be played when teams share their turns, because its text cannot be applied to the whole team exactly (CR 901.12c).";
        }

        var duplicate = names.GroupBy(name => name, StringComparer.Ordinal).FirstOrDefault(group => group.Count() > 1);
        if (duplicate is not null)
            return $"A planar deck may hold '{duplicate.Key}' only once.";

        if (names.Count < MinimumDeckSize)
            return $"A planar deck needs at least {MinimumDeckSize} cards; {names.Count} are selected.";

        var phenomena = names.Count(name => PlanechaseCatalogue.Find(name)!.IsPhenomenon);
        if (phenomena > MaximumPhenomena)
            return $"A planar deck may hold at most {MaximumPhenomena} phenomena; {phenomena} are selected.";

        return null;
    }
}
