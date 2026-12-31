// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>
/// The deck check of the classic Commander formats - <c>commander</c>, <c>commander-teams</c> and Archenemy Commander:
/// the Scryfall tables the formats of magic.wizards.com/en/formats read (<see cref="MagicColorIdentity"/>, the Commander
/// list of <see cref="MagicFormatLegality"/>), with the commander kinds of CR 903.3 and 903.3a.
/// </summary>
/// <remarks>
/// <para>
/// Until December 2026 these three formats checked a deck against the verified metadata of 717 cards
/// (<c>Data/VerifiedCommanderDeckCards.json</c>), which held neither Yuriko, the Tiger's Shadow nor most cards of a real
/// Commander deck, so such a deck was refused as uncertifiable while Commander 1v1, Brawl and Commander Draft already read
/// the tables. All 717 cards are in the tables with the same identity and basic land colours (measured 2026-12-09); four
/// Star Trek cards the metadata held as not legal (Gorn Captain, Mugato, Sickbay Orderly, Talarian Hook Spider) are legal
/// on the Commander list and are admitted now.
/// </para>
/// <para>
/// <b>Where the list is asked.</b> In the commander check (<see cref="CommanderDeckLegality"/>: the upload, the deck
/// workshop), not by <see cref="MagicRules.ValidateDeck"/>, which runs again when a match starts: these formats keep
/// <see cref="LegalityKey"/> null, so a registered deck, a deck file or a replay of them starts exactly as before, with the
/// four named bans they always had.
/// </para>
/// </remarks>
public sealed partial record MagicFormat
{
    /// <summary>The Scryfall key of the Commander legality list (<see cref="MagicFormatLegality"/>).</summary>
    private const string CommanderListKey = "commander";

    /// <summary>
    /// The Scryfall key of the legality list the commander check (<see cref="CommanderDeckLegality"/>) asks card by card, for
    /// a format whose deck validation reads no list (<see cref="LegalityKey"/> null), or null.
    /// </summary>
    /// <remarks>
    /// <c>"commander"</c> for Commander, Commander (2 Teams) and Archenemy Commander (the official page: "using typical
    /// Commander deckbuilding rules"). A card the list bans is refused as banned; a card it does not list as legal, and a
    /// name it does not know, as not legal - the sentences of <see cref="LegalityIssue"/>.
    /// </remarks>
    public string? CommanderLegalityKey { get; init; }

    /// <summary>
    /// Whether a legendary planeswalker card whose own text says it can be your commander (CR 903.3a: "Teferi, Temporal
    /// Archmage can be your commander.") may lead a deck of this format besides the kinds of <see cref="CommanderTypes"/>.
    /// </summary>
    /// <remarks>
    /// <para>
    /// True for every format that builds a Commander deck: Commander, Commander (2 Teams) and Archenemy Commander ("using
    /// typical Commander deckbuilding rules"), Two-Headed Giant Commander ("each player's deck should be a legal Commander
    /// deck by itself") and Commander Draft (CR 903.13f: "the same rules as Commander deck construction"). Not Commander
    /// 1v1, whose page says "Choose a legendary creature", nor Brawl, which takes every legendary planeswalker anyway. The
    /// text is read from the card (<see cref="MagicCommanderText"/>), like a card's own copy limit
    /// (<see cref="MagicDeckCopyLimit"/>).
    /// </para>
    /// <para>
    /// <b>Only a planeswalker.</b> It is the one kind besides a creature that the pool registers as a commander and Brawl
    /// already plays from the command zone. The two other cards that say it - Shorikai, Genesis Engine (a Vehicle) and
    /// Ashaya's Enduring Bond (a legendary sorcery) - and Vehicles and Spacecraft (CR 903.3 b-c) are refused with the
    /// format's commander sentence. A deck still has one commander: partner and the other rules for two commanders are
    /// not read, as before.
    /// </para>
    /// </remarks>
    public bool CommanderByOwnText { get; init; }

    /// <summary>
    /// What <see cref="CommanderLegalityKey"/>'s list says against this many copies of the named card in a deck of this
    /// format, or null when it says nothing against them or the format has no such list.
    /// </summary>
    /// <remarks>
    /// Null as well for a format with its own <see cref="LegalityKey"/>: its deck validation asks that list already, and a
    /// deck is never refused twice for one card.
    /// </remarks>
    public DeckValidationIssue? CommanderListIssue(string cardName, int copies)
    {
        ArgumentNullException.ThrowIfNull(cardName);
        return LegalityKey is null && CommanderLegalityKey is { } key ? ListIssue(key, cardName, copies) : null;
    }
}
