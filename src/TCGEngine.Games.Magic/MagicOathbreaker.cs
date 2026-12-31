// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>
/// Oathbreaker: the format's numbers, its two card kinds and the readings of its rules, in one place.
/// </summary>
/// <remarks>
/// <para>
/// <b>Sources.</b> The Comprehensive Rules have no Oathbreaker section. The official format page
/// (magic.wizards.com/en/formats/oathbreaker, fetched 2026-12-08) is the rule this engine plays; the format's own rules
/// committee page (oathbreakermtg.org/rules, fetched 2026-12-08, written as "CR 906") says the same in more detail and
/// is cited where the page is silent. The two agree on every rule below.
/// </para>
/// <list type="bullet">
/// <item>Deck: exactly 60 cards - 1 Oathbreaker (a planeswalker card), 1 Signature Spell (an instant or sorcery card)
/// and 58 others; one of each card except basic lands; every card, the Signature Spell included, inside the
/// Oathbreaker's colour identity (rules page 906.6a-e). The card pool is Scryfall's <c>oathbreaker</c> legality list,
/// which is Vintage's cards minus the format's own banned list (906.6f).</item>
/// <item>Table: a free-for-all of three to five players ("usually played in free-for-all multiplayer games of three to
/// five players"), 20 life each, seven cards (906.8).</item>
/// <item>Both cards start face up in the command zone (906.7). Each is cast from there for its costs plus {2} for
/// every previous cast from the command zone this game (906.9, 906.11) - the commander tax of the engine's Commander
/// rules, counted per card.</item>
/// <item>The Signature Spell can be cast only while its Oathbreaker is on the battlefield under its owner's control
/// (906.4a, 906.11). It returns to the command zone when it resolves, and wherever else it would go besides the
/// command zone or the stack it goes to the command zone instead - a replacement its owner must apply, ahead of any
/// other (906.12, 906.12a).</item>
/// <item>The Oathbreaker: "If your Oathbreaker would be put into your library, hand, graveyard, or exile from
/// anywhere, you may return it to your command zone instead" (906.10). Rules that say "your commander" mean the
/// Oathbreaker (906.14), which is why the engine keeps it as the deck's designated commander.</item>
/// <item>No commander damage: neither page has the 21-damage loss of CR 903.10a.</item>
/// </list>
/// <para>
/// <b>Not supported.</b> Two Oathbreakers with Partner (906.3b), each with its own Signature Spell: a deck here names
/// one Oathbreaker and one Signature Spell, as Forge's deck model does ("Oathbreaker will only support one oathbreaker
/// and one signature spell"). A deck that tries to name two is refused by the deck rules (one commander slot).
/// </para>
/// </remarks>
public static class MagicOathbreaker
{
    /// <summary>The format's name in deck files and lobbies.</summary>
    public const string FormatName = "magic-oathbreaker";

    /// <summary>Rules page 906.6a: exactly 60 cards, the Oathbreaker and the Signature Spell included.</summary>
    public const int DeckSize = 60;

    /// <summary>Rules page 906.8 and the official page: each player starts at 20 life.</summary>
    public const int StartingLife = 20;

    /// <summary>The official page: "free-for-all multiplayer games of three to five players".</summary>
    public const int MinPlayers = 3;

    /// <inheritdoc cref="MinPlayers"/>
    public const int MaxPlayers = 5;

    /// <summary>The Scryfall legality key of the format's card pool (Vintage minus the Oathbreaker banned list).</summary>
    public const string LegalityKey = "oathbreaker";

    /// <summary>The card types one of which a Signature Spell has: "an instant or sorcery card".</summary>
    public static IReadOnlyList<string> SignatureSpellTypes { get; } = Array.AsReadOnly(new[] { MagicCardTypes.Instant, MagicCardTypes.Sorcery });

    /// <summary>The format record (<see cref="MagicFormat.Oathbreaker"/>), built here so its numbers stay beside their sources.</summary>
    internal static MagicFormat CreateFormat() => new()
    {
        Name = FormatName,
        DisplayName = "Oathbreaker",
        // Singleton (906.6b): no copy count, one card per English name except basic lands.
        MaxCopiesPerCard = null,
        CommanderMaxCopies = 1,
        UniqueCardNames = true,
        DeckSize = MagicFormat.DeckSizeRange.Exact(DeckSize),
        StartingHandSize = 7,
        StartingLife = StartingLife,
        LegalityKey = LegalityKey,
        MinPlayers = MinPlayers,
        MaxPlayers = MaxPlayers,
        OfficialRules = true,
        // "1 Oathbreaker (a Planeswalker card)" - the commander slot of the record holds the Oathbreaker.
        CommanderTypes = Array.AsReadOnly(new[] { MagicCardTypes.Planeswalker }),
        // Neither page has the 21-commander-damage loss.
        CommanderDamageLoses = false,
        SignatureSpellTypes = SignatureSpellTypes,
    };

    /// <summary>Whether this format is Oathbreaker (or any format with a Signature Spell).</summary>
    public static bool IsOathbreaker(MagicFormat? format) => format?.HasSignatureSpell == true;

    /// <summary>Whether this card can be an Oathbreaker: a planeswalker card (906.3; a double-faced card by its front, 906.3a).</summary>
    public static bool IsOathbreakerKind(CardDefinition card)
    {
        ArgumentNullException.ThrowIfNull(card);
        return card.HasType(MagicCardTypes.Planeswalker);
    }

    /// <summary>Whether this card can be a Signature Spell: an instant or sorcery card (906.4).</summary>
    public static bool IsSignatureSpellKind(CardDefinition card)
    {
        ArgumentNullException.ThrowIfNull(card);
        return card.HasType(MagicCardTypes.Instant) || card.HasType(MagicCardTypes.Sorcery);
    }

    /// <summary>
    /// The deck's command-zone cards read from the lines another tool keeps them in: XMage's <c>.dck</c> keeps the
    /// Oathbreaker and the Signature Spell as its <c>SB:</c> lines and tells them apart by type
    /// (Mage.Deck.Constructed/Oathbreaker.java: "main + sideboard with oathbreaker(s) + signature(s)"), Forge keeps
    /// both in its <c>[Commander]</c> section (forge-core Deck.getOathbreaker / getCommanders: "signature spell comes
    /// after oathbreaker").
    /// </summary>
    /// <remarks>
    /// Exactly two names, one of each kind, are read as the pair; anything else (one card, three cards, two
    /// planeswalkers, a card the pool does not know) is left as it was, so the deck rules refuse it with their own
    /// sentence rather than this method guessing.
    /// </remarks>
    /// <returns>The pair, or null when the names are not one planeswalker and one instant or sorcery.</returns>
    public static (string Oathbreaker, string SignatureSpell)? PairByType(IReadOnlyList<string> names, Func<string, CardDefinition?> find)
    {
        ArgumentNullException.ThrowIfNull(names);
        ArgumentNullException.ThrowIfNull(find);
        if (names.Count != 2 || find(names[0]) is not { } first || find(names[1]) is not { } second)
            return null;
        if (IsOathbreakerKind(first) && !IsSignatureSpellKind(first) && IsSignatureSpellKind(second) && !IsOathbreakerKind(second))
            return (names[0], names[1]);
        if (IsOathbreakerKind(second) && !IsSignatureSpellKind(second) && IsSignatureSpellKind(first) && !IsOathbreakerKind(first))
            return (names[1], names[0]);
        return null;
    }

    /// <summary>
    /// An XMage <c>.dck</c> read by <see cref="DeckFormats.Read"/> for an Oathbreaker deck: its two <c>SB:</c> lines
    /// (the reader's commander and its one-line sideboard) become the Oathbreaker and the Signature Spell, by type.
    /// </summary>
    /// <remarks>
    /// The <c>.dck</c> does not say which format it is for, so the caller that knows (a room's format, the deck
    /// workshop's format) asks for this. Any other shape is returned unchanged.
    /// </remarks>
    public static DeckFormats.Parsed AssignXMageCommandZone(DeckFormats.Parsed parsed, string text, Func<string, CardDefinition?> find)
    {
        ArgumentNullException.ThrowIfNull(parsed);
        ArgumentNullException.ThrowIfNull(text);
        ArgumentNullException.ThrowIfNull(find);
        if (parsed.SignatureSpell is not null || parsed.Commander is null || parsed.Sideboard.Count != 1
            || DeckFormats.Detect(text) != DeckFormats.Format.XMageDck || parsed.SideboardEntries.Count != 1)
            return parsed;
        var aside = parsed.SideboardEntries[0];
        if (aside.Count != 1 || PairByType(new[] { parsed.Commander, aside.Name }, find) is not { } pair)
            return parsed;
        return parsed with
        {
            Commander = pair.Oathbreaker,
            Sideboard = Array.Empty<string>(),
            SideboardEntries = Array.Empty<DeckFormats.Entry>(),
            SignatureSpell = pair.SignatureSpell,
        };
    }
}
