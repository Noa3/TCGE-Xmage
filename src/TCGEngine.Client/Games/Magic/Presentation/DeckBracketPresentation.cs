// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Games.Magic;

namespace TCGEngine.Client.Presentation;

/// <summary>Why a card carries a Commander Brackets marker; the order is the order the reasons are told in.</summary>
public enum DeckBracketReason { MassLandDenial, GameChanger, ExtraTurn }

/// <summary>The marker a card carries in the workshop: the lowest bracket a deck holding it can be in, and why.</summary>
public sealed record DeckBracketMark(int MinimumBracket, IReadOnlyList<DeckBracketReason> Reasons)
{
    /// <summary>The reason that sets the lowest bracket, which also decides the marker's colour.</summary>
    public DeckBracketReason Deciding => Reasons[0];
}

/// <summary>
/// What the deck workshop shows about Commander Brackets (beta): a marker per card and an estimate for the list.
/// </summary>
/// <remarks>
/// <para>
/// <b>The module decides, this class only words it.</b> Which card is a Game Changer, mass land denial or an extra
/// turn, and the lowest bracket a list allows, are <see cref="MagicBrackets.ForCard"/> and
/// <see cref="MagicBrackets.Estimate"/>. Nothing here lists a card. The words are catalogue keys, so the class stays
/// free of Godot and is tested beside the catalogues.
/// </para>
/// <para>
/// <b>Which formats.</b> The brackets are published for Commander (magic.wizards.com/en/formats/commander), so the
/// display is offered for the Commander family: <c>commander</c>, <c>commander-teams</c> and <c>magic-commander-1v1</c>.
/// Brawl is left out on purpose: it has its own ban list, its own deck size and no bracket guidance, and a Game
/// Changer marker there would read as a Brawl rule. Oathbreaker likewise.
/// </para>
/// </remarks>
public static class DeckBracketPresentation
{
    /// <summary>The Magic formats the display is offered for. A name that does not exist yet costs nothing.</summary>
    public static IReadOnlyList<string> CommanderFamily { get; } = Array.AsReadOnly(new[] { "commander", "commander-teams", "magic-commander-1v1" });

    public static bool AppliesTo(string? gameId, string? formatName) =>
        (string.IsNullOrEmpty(gameId) || string.Equals(gameId, "magic", StringComparison.OrdinalIgnoreCase))
        && formatName is not null && CommanderFamily.Contains(formatName, StringComparer.OrdinalIgnoreCase);

    /// <summary>The marker of a card by its name, or <c>null</c> for a card that says nothing about brackets.</summary>
    public static DeckBracketMark? MarkFor(string cardName) => MarkFor(MagicBrackets.ForCard(cardName));

    public static DeckBracketMark? MarkFor(CardBracketInfo info)
    {
        ArgumentNullException.ThrowIfNull(info);
        var reasons = new List<DeckBracketReason>(3);
        if (info.MassLandDenial) reasons.Add(DeckBracketReason.MassLandDenial);
        if (info.GameChanger) reasons.Add(DeckBracketReason.GameChanger);
        if (info.ExtraTurn) reasons.Add(DeckBracketReason.ExtraTurn);
        return reasons.Count == 0 ? null : new DeckBracketMark(info.MinimumBracket, reasons);
    }

    /// <summary>The sentence that says why a card carries its marker.</summary>
    public static string ReasonKey(DeckBracketReason reason) => reason switch
    {
        DeckBracketReason.MassLandDenial => "deck_brackets.reason.mass_land_denial",
        DeckBracketReason.GameChanger => "deck_brackets.reason.game_changer",
        _ => "deck_brackets.reason.extra_turn",
    };

    /// <summary>The bracket's name as Wizards gives it (1 Exhibition … 5 cEDH).</summary>
    public static string NameKey(int bracket) => "commander_bracket.name." + Math.Clamp(bracket, MagicBrackets.Minimum, MagicBrackets.Maximum);

    /// <summary>The estimate of a list, by card name, as the module gives it. Copies and printings count once.</summary>
    public static DeckBracketEstimate Estimate(IEnumerable<string> cardNames) => MagicBrackets.Estimate(cardNames);

    /// <summary>
    /// The summary of an estimate, one sentence per line: the lowest bracket with its name, the deciding cards by
    /// kind, and what the estimate does not see.
    /// </summary>
    /// <param name="text">The catalogue in the player's language: a key and its values to the sentence.</param>
    public static IReadOnlyList<string> Summary(DeckBracketEstimate estimate, Func<string, object[], string> text)
    {
        ArgumentNullException.ThrowIfNull(estimate);
        ArgumentNullException.ThrowIfNull(text);
        // Card names are joined the way the language lists things (", " or "、").
        string Join(IEnumerable<string> names) => string.Join(text("deck_brackets.separator", Array.Empty<object>()), names);
        var lines = new List<string>
        {
            text("deck_brackets.summary", new object[] { estimate.MinimumBracket, text(NameKey(estimate.MinimumBracket), Array.Empty<object>()) }),
        };
        if (estimate.GameChangers.Count > 0)
            lines.Add(text("deck_brackets.game_changers", new object[] { estimate.GameChangers.Count, MagicBrackets.GameChangersInUpgraded, Join(estimate.GameChangers) }));
        if (estimate.MassLandDenial.Count > 0)
            lines.Add(text("deck_brackets.mass_land_denial", new object[] { Join(estimate.MassLandDenial) }));
        if (estimate.ExtraTurns.Count > 0)
            lines.Add(text("deck_brackets.extra_turns", new object[] { Join(estimate.ExtraTurns) }));
        if (estimate.GameChangers.Count + estimate.MassLandDenial.Count + estimate.ExtraTurns.Count == 0)
            lines.Add(text("deck_brackets.nothing", Array.Empty<object>()));
        return lines;
    }

    /// <summary>What the estimate cannot see, said wherever the estimate is shown.</summary>
    public const string CaveatKey = "deck_brackets.caveat";

    /// <summary>Every sentence of a card's marker, in the order of its reasons.</summary>
    public static string MarkText(DeckBracketMark mark, Func<string, object[], string> text)
    {
        ArgumentNullException.ThrowIfNull(mark);
        ArgumentNullException.ThrowIfNull(text);
        return string.Join("\n", mark.Reasons.Select(reason => text(ReasonKey(reason), Array.Empty<object>())));
    }
}
