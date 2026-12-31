// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>The Signature Spell a registered or uploaded Oathbreaker deck names (<see cref="MagicOathbreaker"/>).</summary>
/// <remarks>
/// Kept like the commander: by deck id, in its own table, never inferred from the cards. A registered deck keeps it in
/// <see cref="_deckSignatureSpells"/> (cleared when the deck is registered again without one), an uploaded deck in
/// <see cref="_uploadedSignatureSpells"/>; <see cref="CreateOwnedDomain"/> copies both into a match's domain.
/// </remarks>
public sealed partial class MagicCardPool
{
    private readonly Dictionary<string, string> _deckSignatureSpells = new(StringComparer.Ordinal);
    private readonly System.Collections.Concurrent.ConcurrentDictionary<string, string> _uploadedSignatureSpells = new(StringComparer.Ordinal);

    /// <summary>The sentence a registration refuses a Signature Spell with that is not one instant or sorcery card of the deck.</summary>
    public const string SignatureSpellRegistrationRefusal =
        "A Signature Spell must be one instant or sorcery card that the deck holds exactly once.";

    /// <summary>
    /// Registers a deck with its commander and its Signature Spell (an Oathbreaker deck: the commander is the
    /// Oathbreaker). Whether the pair is legal in a format is the format's question (<see cref="CommanderDeckLegality"/>).
    /// </summary>
    public void RegisterDeck(string deckId, IReadOnlyList<string> cardIds, string? commanderDefinitionId, string? signatureSpellDefinitionId)
    {
        if (signatureSpellDefinitionId is not null && !IsRegistrableSignatureSpell(cardIds, signatureSpellDefinitionId))
            throw new ArgumentException(SignatureSpellRegistrationRefusal, nameof(signatureSpellDefinitionId));
        RegisterDeck(deckId, cardIds, commanderDefinitionId);
        if (signatureSpellDefinitionId is not null) _deckSignatureSpells[deckId] = signatureSpellDefinitionId;
    }

    /// <summary>Keeps an uploaded deck's Signature Spell, as <see cref="RegisterUploadedCommander"/> keeps its commander; null clears it.</summary>
    public void RegisterUploadedSignatureSpell(string deckId, IReadOnlyList<string> cards, string? signatureSpellDefinitionId)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(deckId);
        ArgumentNullException.ThrowIfNull(cards);
        if (signatureSpellDefinitionId is null) { _uploadedSignatureSpells.TryRemove(deckId, out _); return; }
        if (!IsRegistrableSignatureSpell(cards, signatureSpellDefinitionId))
            throw new ArgumentException(SignatureSpellRegistrationRefusal, nameof(signatureSpellDefinitionId));
        _uploadedSignatureSpells[deckId] = signatureSpellDefinitionId;
    }

    /// <summary>The Signature Spell's definition id of this deck, or null when it names none.</summary>
    public string? GetSignatureSpellDefinitionId(string deckId) =>
        _uploadedSignatureSpells.GetValueOrDefault(deckId) ?? _deckSignatureSpells.GetValueOrDefault(deckId);

    private bool IsRegistrableSignatureSpell(IReadOnlyList<string> cards, string id) =>
        _definitions.TryGetValue(id, out var definition) && MagicOathbreaker.IsSignatureSpellKind(definition)
        && cards.Count(card => card == id) == 1;

    /// <summary>Hook of <see cref="RegisterDeck(string, IReadOnlyList{string})"/>: a deck registered again forgets its old Signature Spell.</summary>
    private void ForgetDeckSignatureSpell(string deckId) => _deckSignatureSpells.Remove(deckId);

    /// <summary>Hook of <see cref="CreateOwnedDomain"/>: the match's domain keeps the decks' Signature Spells.</summary>
    private void CopySignatureSpellsTo(MagicCardPool domain)
    {
        foreach (var pair in _deckSignatureSpells)
            domain._deckSignatureSpells[pair.Key] = pair.Value;
        foreach (var pair in _uploadedSignatureSpells)
            domain._uploadedSignatureSpells[pair.Key] = pair.Value;
    }
}
