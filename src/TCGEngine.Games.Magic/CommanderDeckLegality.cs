// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>Pre-game Commander checks from explicit offline identity data, never inferred from current colors.</summary>
/// <remarks>
/// Every format with a commander reads <see cref="MagicColorIdentity"/>, the Scryfall identity of every card a legality
/// list knows. The formats added from magic.wizards.com/en/formats (Commander 1v1, Brawl, ...) have their card pool
/// checked by their own legality list (<see cref="MagicFormat.LegalityIssue"/>), not here; <c>commander</c>,
/// <c>commander-teams</c> and Archenemy Commander, whose deck validation reads no list, have the Commander list asked here
/// (<see cref="MagicFormat.CommanderLegalityKey"/>). Until December 2026 those three read the verified metadata of 717
/// cards (<c>Data/VerifiedCommanderDeckCards.json</c>) instead, which refused most real decks - Yuriko, the Tiger's Shadow's
/// among them - as uncertifiable; the file is no longer read here (MagicFormat.CommanderDeck.cs).
/// </remarks>
public static class CommanderDeckLegality
{
    /// <summary>The Commander check of the format <c>commander</c>; see <see cref="Check(MagicCardPool, MagicFormat, IReadOnlyDictionary{string, int}, string?)"/>.</summary>
    public static DeckValidationIssue? Check(MagicCardPool pool, IReadOnlyDictionary<string, int> cards, string? commanderId) =>
        Check(pool, MagicFormat.Commander, cards, commanderId);

    /// <summary>
    /// The first reason this deck's commander or colours break the format's Commander rules, or null.
    /// </summary>
    /// <remarks>
    /// Checks the commander's kind (<see cref="IsCommanderKind"/>) and every card's colour identity by
    /// <see cref="MagicColorIdentity"/> - including the Brawl exception for a colourless commander (CR 903.12e). Whether each
    /// card is in the format at all is the format's legality list: for a format with its own the deck validation asks it
    /// separately, so a deck is never refused twice for one card; for <c>commander</c>, <c>commander-teams</c> and
    /// Archenemy Commander, whose deck validation asks none, it is asked here (<see cref="MagicFormat.CommanderListIssue"/>).
    /// </remarks>
    public static DeckValidationIssue? Check(MagicCardPool pool, MagicFormat format, IReadOnlyDictionary<string, int> cards, string? commanderId)
        => Check(pool, format, cards, commanderId, signatureSpellId: null);

    /// <summary>
    /// The first reason this deck's commander, Signature Spell or colours break the format's rules, or null.
    /// </summary>
    /// <remarks>
    /// The commander rules of <see cref="Check(MagicCardPool, MagicFormat, IReadOnlyDictionary{string, int}, string?)"/>,
    /// and for a format with a Signature Spell (Oathbreaker) the spell itself: designated, in the deck exactly once, an
    /// instant or sorcery card, inside the Oathbreaker's colour identity (<see cref="MagicOathbreaker"/>). A format without
    /// one refuses a deck that names one, so the designation is never carried into a game that would ignore it.
    /// </remarks>
    public static DeckValidationIssue? Check(MagicCardPool pool, MagicFormat format, IReadOnlyDictionary<string, int> cards, string? commanderId,
        string? signatureSpellId) => Check(pool, format, cards, commanderId, signatureSpellId, partnerId: null);

    /// <summary>The check with a second commander (CR 702.124): both legal commanders that may partner, each exactly once, and every
    /// card inside the two commanders' colour identity together (CR 903.4).</summary>
    public static DeckValidationIssue? Check(MagicCardPool pool, MagicFormat format, IReadOnlyDictionary<string, int> cards, string? commanderId,
        string? signatureSpellId, string? partnerId)
    {
        ArgumentNullException.ThrowIfNull(pool); ArgumentNullException.ThrowIfNull(format); ArgumentNullException.ThrowIfNull(cards);
        if (signatureSpellId is not null && !format.HasSignatureSpell)
            return NoSignatureSpell(format, pool.Find(signatureSpellId)?.Name ?? signatureSpellId);

        var commander = commanderId is null ? null : pool.Find(commanderId);
        // CR 903.3: a legendary creature CARD - Grist, the Hunger Tide is one outside the battlefield through its own text, which
        // this module does not apply in those zones (second review, N12): refused with a sentence that says so.
        if (commander is not null && !IsCommanderKind(format, commander) && IsCreatureCardOnlyOffTheBattlefield(commander)
            && format.CommanderTypes.Contains(MagicCardTypes.Creature))
            return new(DeckValidationCode.FormatLeader,
                $"{commander.Name} is a creature card only while it is not on the battlefield, through its own text, which this engine does not apply yet, so it cannot be your commander in {format.DisplayName}.",
                FormatName: format.DisplayName, CardName: commander.Name, CardType: string.Join("/", format.CommanderTypes));
        if (commander is null || !IsCommanderKind(format, commander)
            || cards.GetValueOrDefault(commander.Id) != 1)
            return CommanderKindIssue(format, commander);

        if (MagicColorIdentity.Of(commander.Name) is not { } identity)
            return UnknownIdentity(format, commander.Name);
        var identityText = identity.Identity;
        var commanderNames = commander.Name;
        if (partnerId is not null)
        {
            var partner = pool.Find(partnerId);
            if (format.HasSignatureSpell || partner is null || !IsCommanderKind(format, partner) || cards.GetValueOrDefault(partner.Id) != 1)
                return new(DeckValidationCode.FormatLeader,
                    $"{partner?.Name ?? partnerId} cannot be a second commander in {format.DisplayName}: it must be a legal commander, in the deck exactly once.",
                    FormatName: format.DisplayName, CardName: partner?.Name ?? partnerId);
            if (MagicPartner.PairIssue(commander, partner) is { } pairIssue)
                return new(DeckValidationCode.FormatLeader, pairIssue, FormatName: format.DisplayName, CardName: partner.Name);
            if (MagicColorIdentity.Of(partner.Name) is not { } partnerIdentity)
                return UnknownIdentity(format, partner.Name);
            identityText = string.Concat("WUBRG".Where(letter => identityText.Contains(letter) || partnerIdentity.Identity.Contains(letter)));
            commanderNames = $"{commander.Name} and {partner.Name}";
        }

        if (format.HasSignatureSpell && SignatureSpellIssue(pool, format, cards, commander, identity.Identity, signatureSpellId) is { } signatureIssue)
            return signatureIssue;

        // CR 903.12e: with a colourless commander a Brawl deck may hold basic lands of one basic land type.
        var colourlessBasics = format.ColorlessCommanderBasicLands && identityText.Length == 0;
        string? basicType = null;
        foreach (var id in cards.Keys)
        {
            if (pool.Find(id) is not { } card) return UnknownIdentity(format, id);
            if (MagicColorIdentity.Of(card.Name) is not { } entry) return UnknownIdentity(format, card.Name);
            // The card pool of commander, commander-teams and Archenemy Commander: the Commander list (MagicFormat.CommanderDeck.cs).
            if (format.CommanderListIssue(card.Name, cards[id]) is { } listIssue) return listIssue;

            if (colourlessBasics && MagicBasicLands.Is(card) && entry.Identity == entry.BasicLandColors && entry.BasicLandColors.Length == 1)
            {
                basicType ??= entry.BasicLandColors;
                if (basicType == entry.BasicLandColors)
                    continue;
                return new(DeckValidationCode.LeaderIdentity,
                    $"{card.Name} is a second basic land type: with a colorless commander, {format.DisplayName} allows basic lands of one basic land type only (CR 903.12e).",
                    FormatName: format.DisplayName, CardName: card.Name);
            }

            // The Oathbreaker page: "Every card in a player's deck, including their Signature Spell, must match the color identity
            // of their Oathbreaker" (rules page 906.6c-e) - its own rule, not Commander's CR 903.5c-d.
            if (!entry.FitsInside(identityText) && format.HasSignatureSpell)
                return new(DeckValidationCode.LeaderIdentity,
                    $"{card.Name} is outside the color identity of {commander.Name}, and every card in an Oathbreaker deck must match the color identity of its Oathbreaker.",
                    FormatName: format.DisplayName, CardName: card.Name);
            if (!entry.FitsInside(identityText))
                return new(DeckValidationCode.LeaderIdentity,
                    $"{card.Name} is outside the color identity of {commanderNames} (CR 903.5c-d).",
                    FormatName: format.DisplayName, CardName: card.Name);
        }
        return null;
    }

    /// <summary>
    /// A legendary noncreature card whose own text makes it a creature card everywhere but the battlefield - "As long as ~ isn't
    /// on the battlefield, it's a 1/1 Insect creature in addition to its other types." (Grist, the Hunger Tide, the only such
    /// card in the pinned catalogue, December 2026): a legal commander under CR 903.3 that this module cannot play exactly.
    /// </summary>
    internal static bool IsCreatureCardOnlyOffTheBattlefield(CardDefinition card)
    {
        if (!card.HasType("Legendary") || card.HasType(MagicCardTypes.Creature)) return false;
        var text = card.OracleText.Length > 0 ? card.OracleText : card.RulesText;
        var name = MagicCardNameFold.Fold(card.Name);
        foreach (var part in text.Split('$', '\n'))
        {
            var ability = part.Trim();
            const string head = "As long as ", middle = " isn't on the battlefield, it's a ";
            const string tail = " creature in addition to its other types.";
            var cut = ability.IndexOf(middle, StringComparison.Ordinal);
            if (ability.StartsWith(head, StringComparison.Ordinal) && cut > head.Length && ability.EndsWith(tail, StringComparison.Ordinal)
                && string.Equals(MagicCardNameFold.Fold(ability[head.Length..cut]), name, StringComparison.Ordinal))
                return true;
        }
        return false;
    }

    /// <summary>Whether this card may be a commander in this format, by its types and its own deck-building text.</summary>
    /// <remarks>
    /// For the server's upload check, which refuses a commander before the deck is stored. The older formats with the
    /// Commander rules switched on answer as they always did: a legendary creature. The formats that build a Commander deck -
    /// Commander, Commander (2 Teams), Archenemy Commander, Two-Headed Giant Commander, Commander Draft - also take a legendary
    /// planeswalker that says it can be your commander (CR 903.3a, <see cref="MagicFormat.CommanderByOwnText"/>): the one
    /// kind besides a creature the pool registers as a commander.
    /// </remarks>
    public static bool IsCommanderKind(MagicFormat format, CardDefinition card)
    {
        ArgumentNullException.ThrowIfNull(format); ArgumentNullException.ThrowIfNull(card);
        // Oathbreaker: "1 Oathbreaker (a Planeswalker card)" - the page asks for no supertype (every planeswalker card
        // of the catalogue is legendary anyway, measured December 2026).
        if (format.HasSignatureSpell)
            return MagicOathbreaker.IsOathbreakerKind(card);
        return card.HasType("Legendary") && ((!format.ReadsColorIdentityTable
            ? card.HasType("Creature")
            : format.CommanderTypes.Any(card.HasType))
            || (format.CommanderByOwnText && card.HasType(MagicCardTypes.Planeswalker) && MagicCommanderText.SaysItCanBeYourCommander(card)));
    }

    /// <summary>
    /// Why a deck's named commander cannot lead a deck of this format, as one whole English sentence per format
    /// family - the refusal of a commander that <see cref="IsCommanderKind"/> or the count of one copy turns down.
    /// </summary>
    /// <remarks>
    /// <list type="bullet">
    /// <item>A format with a legality list and no commander (Standard, Modern, ...): it has no commander at all.</item>
    /// <item>A format with a legality list and a commander: its own kinds - Brawl's legendary creature or planeswalker
    /// (CR 903.3 as the Brawl page changes it), Commander 1v1's legendary creature.</item>
    /// <item>Commander, Commander (2 Teams), Archenemy Commander, Two-Headed Giant Commander and Commander Draft: a
    /// legendary creature, or a planeswalker that says it can be your commander (CR 903.3, 903.3a).</item>
    /// <item>The older formats a room plays with the Commander rules switched on: the classic rule of one legendary
    /// creature (CR 903.3).</item>
    /// </list>
    /// </remarks>
    public static string CommanderRefusal(MagicFormat format)
    {
        ArgumentNullException.ThrowIfNull(format);
        if (!format.ReadsColorIdentityTable)
            return "Commander requires one explicitly designated legendary creature present exactly once.";
        return format.CommanderMaxCopies is null
            ? $"{format.DisplayName} is played without a commander, so a deck for it cannot name one."
            : CommanderKindIssue(format, null).Message;
    }

    public static string? ValidateUpload(MagicCardPool pool, MagicFormat format, IReadOnlyList<string> cards, string? commanderId) =>
        ValidateUpload(pool, format, cards, commanderId, signatureSpellId: null);

    /// <summary>The upload check with the deck's Signature Spell (Oathbreaker); see <see cref="Check(MagicCardPool, MagicFormat, IReadOnlyDictionary{string, int}, string?, string?)"/>.</summary>
    public static string? ValidateUpload(MagicCardPool pool, MagicFormat format, IReadOnlyList<string> cards, string? commanderId, string? signatureSpellId) =>
        ValidateUpload(pool, format, cards, commanderId, signatureSpellId, partnerId: null);

    /// <summary>The upload check with a second commander (CR 702.124).</summary>
    public static string? ValidateUpload(MagicCardPool pool, MagicFormat format, IReadOnlyList<string> cards, string? commanderId, string? signatureSpellId,
        string? partnerId) =>
        MagicRules.ValidateDeck(pool, format, cards)
        ?? (format.CommanderMaxCopies is null
            ? signatureSpellId is null ? null : NoSignatureSpell(format, pool.Find(signatureSpellId)?.Name ?? signatureSpellId).Message
            : Check(pool, format, cards.GroupBy(id => id, StringComparer.Ordinal).ToDictionary(g => g.Key, g => g.Count()), commanderId, signatureSpellId, partnerId)?.Message);

    private static DeckValidationIssue CommanderKindIssue(MagicFormat format, CardDefinition? commander)
    {
        var name = commander?.Name ?? string.Empty;
        var types = string.Join("/", format.CommanderTypes);
        if (format.HasSignatureSpell)
            return new(DeckValidationCode.FormatLeader,
                "An Oathbreaker deck needs one designated planeswalker card as its Oathbreaker, in the deck exactly once.",
                FormatName: format.DisplayName, CardName: name, CardType: types);
        if (format.CommanderTypes.Contains(MagicCardTypes.Planeswalker) && format.CommanderTypes.Contains(MagicCardTypes.Creature))
            return new(DeckValidationCode.FormatLeader,
                $"{format.DisplayName} needs one designated legendary creature or planeswalker as commander, in the deck exactly once.",
                FormatName: format.DisplayName, CardName: name, CardType: types);
        // CR 903.3a. The code is the one the deck workshop has always shown for each: CommanderRequired (its own text) for
        // Commander, Commander (2 Teams) and Archenemy Commander, FormatCommander (this sentence) for Two-Headed Giant
        // Commander and Commander Draft.
        if (format.CommanderByOwnText)
            return new(format.CommanderLegalityKey is null ? DeckValidationCode.FormatLeader : DeckValidationCode.LeaderRequired,
                $"{format.DisplayName} requires one explicitly designated legendary creature, or a planeswalker that says it can be your commander, present exactly once.",
                FormatName: format.DisplayName, CardName: name, CardType: types);
        return new(DeckValidationCode.FormatLeader,
            $"{format.DisplayName} needs one designated legendary creature as commander, in the deck exactly once.",
            FormatName: format.DisplayName, CardName: name, CardType: types);
    }

    private static DeckValidationIssue UnknownIdentity(MagicFormat format, string name) => new(DeckValidationCode.LeaderMetadata,
        $"No color identity is known for {name}, so this deck cannot be checked for {format.DisplayName}.",
        FormatName: format.DisplayName, CardName: name);

    /// <summary>
    /// The Signature Spell of a deck whose format has one (Oathbreaker): designated, held exactly once, an instant or
    /// sorcery card, and - like every card of the deck - inside the Oathbreaker's colour identity (rules page 906.4,
    /// 906.6c-e). Null when it is all of that.
    /// </summary>
    private static DeckValidationIssue? SignatureSpellIssue(MagicCardPool pool, MagicFormat format, IReadOnlyDictionary<string, int> cards,
        CardDefinition oathbreaker, string identity, string? signatureSpellId)
    {
        var types = string.Join("/", format.SignatureSpellTypes);
        var spell = signatureSpellId is null ? null : pool.Find(signatureSpellId);
        if (spell is null || cards.GetValueOrDefault(spell.Id) != 1)
            return new(DeckValidationCode.SignatureSpell,
                "An Oathbreaker deck needs one designated instant or sorcery card as its Signature Spell, in the deck exactly once.",
                FormatName: format.DisplayName, CardName: spell?.Name ?? string.Empty, CardType: types);
        if (!format.SignatureSpellTypes.Any(spell.HasType))
            return new(DeckValidationCode.SignatureSpell,
                $"{spell.Name} is neither an instant nor a sorcery, so it cannot be a Signature Spell.",
                FormatName: format.DisplayName, CardName: spell.Name, CardType: types);
        if (MagicColorIdentity.Of(spell.Name) is not { } entry)
            return UnknownIdentity(format, spell.Name);
        if (!entry.FitsInside(identity))
            return new(DeckValidationCode.LeaderIdentity,
                $"{spell.Name} is outside the color identity of {oathbreaker.Name}, so it cannot be its Signature Spell.",
                FormatName: format.DisplayName, CardName: spell.Name);
        return null;
    }

    /// <summary>A deck that names a Signature Spell for a format without one.</summary>
    private static DeckValidationIssue NoSignatureSpell(MagicFormat format, string spellName) => new(DeckValidationCode.SignatureSpell,
        $"{format.DisplayName} is played without a Signature Spell, so a deck for it cannot name {spellName} as one.",
        FormatName: format.DisplayName, CardName: spellName);
}
