// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

namespace TCGEngine.Games.Magic;

/// <summary>What one card says about the Commander Bracket a deck can be in.</summary>
/// <remarks>
/// Cards have no bracket of their own; a deck does. What a card has is a <b>lowest bracket a deck holding
/// it can be in</b> by the official deck-building guidelines (magic.wizards.com/en/formats/commander):
/// Game Changers are excluded from Brackets 1 and 2; mass land denial is not expected in Brackets 1–3;
/// extra-turn cards are excluded from Bracket 1. Everything else fits Bracket 1.
/// </remarks>
public sealed record CardBracketInfo(string Name, bool GameChanger, bool MassLandDenial, bool ExtraTurn)
{
    public int MinimumBracket => MassLandDenial ? 4 : GameChanger ? 3 : ExtraTurn ? 2 : 1;
}

/// <summary>The lowest bracket a deck's list allows, with the cards that decide it.</summary>
/// <remarks>
/// An estimate from the list only. Wizards stresses that intent decides a deck's bracket, and two
/// things are not measured here at all: two-card infinite combos (no official list exists) and how often
/// extra turns are chained. The estimate never says 5: cEDH is a metagame, not a card count.
/// </remarks>
public sealed record DeckBracketEstimate(
    int MinimumBracket,
    IReadOnlyList<string> GameChangers,
    IReadOnlyList<string> MassLandDenial,
    IReadOnlyList<string> ExtraTurns);

/// <summary>Commander Brackets (beta) as far as a card list can show them.</summary>
public static class MagicBrackets
{
    public const int Minimum = 1, Maximum = 5;

    /// <summary>Bracket 3 allows up to three Game Changers; 1 and 2 none; 4 and 5 any number.</summary>
    public const int GameChangersInUpgraded = 3;

    public static CardBracketInfo ForCard(string cardName) => new(cardName,
        MagicFormatLegality.IsGameChanger(cardName),
        MagicFormatLegality.IsMassLandDenial(cardName),
        MagicFormatLegality.IsExtraTurn(cardName));

    /// <summary>The lowest bracket the list allows. Copies count once: the guidelines count cards, not copies.</summary>
    public static DeckBracketEstimate Estimate(IEnumerable<string> cardNames)
    {
        var cards = cardNames.Distinct(StringComparer.Ordinal).Select(ForCard).ToArray();
        string[] Names(Func<CardBracketInfo, bool> which) =>
            cards.Where(which).Select(card => card.Name).OrderBy(name => name, StringComparer.Ordinal).ToArray();

        var gameChangers = Names(card => card.GameChanger);
        var massLandDenial = Names(card => card.MassLandDenial);
        var extraTurns = Names(card => card.ExtraTurn);

        var minimum = 1;
        if (extraTurns.Length > 0) minimum = 2;
        if (gameChangers.Length > 0) minimum = 3;
        if (gameChangers.Length > GameChangersInUpgraded || massLandDenial.Length > 0) minimum = 4;
        return new DeckBracketEstimate(minimum, gameChangers, massLandDenial, extraTurns);
    }
}
