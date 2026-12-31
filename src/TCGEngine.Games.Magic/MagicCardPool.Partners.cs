// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using System.Collections.Concurrent;

namespace TCGEngine.Games.Magic;

/// <summary>
/// A deck's second commander (CR 702.124): registered beside the commander (<see cref="RegisterDeckPartner"/>, an uploaded deck
/// <see cref="RegisterUploadedPartner"/>), cleared when the deck is registered again, copied into a match's domain.
/// </summary>
public sealed partial class MagicCardPool
{
    private readonly Dictionary<string, string> _deckPartners = new(StringComparer.Ordinal);
    private readonly ConcurrentDictionary<string, string> _uploadedPartners = new(StringComparer.Ordinal);

    /// <summary>The refusal sentence for a second commander that is not one of the deck's cards or may not partner, or null.</summary>
    public string? PartnerRegistrationIssue(IReadOnlyList<string> cards, string? commanderId, string partnerId)
    {
        if (!_definitions.TryGetValue(partnerId, out var partner) || !IsRegistrableCommander(partner))
            return "A second commander must be a legendary creature.";
        if (cards.Count(id => id == partnerId) != 1) return $"{partner.Name} must be in the deck exactly once to be its second commander.";
        if (commanderId is null || !_definitions.TryGetValue(commanderId, out var commander))
            return "A second commander needs a first one.";
        return MagicPartner.PairIssue(commander, partner);
    }

    /// <summary>Registers the second commander of a deck already registered with its commander.</summary>
    public void RegisterDeckPartner(string deckId, string? partnerDefinitionId)
    {
        if (partnerDefinitionId is null) { _deckPartners.Remove(deckId); return; }
        if (PartnerRegistrationIssue(_deckLists.GetValueOrDefault(deckId) ?? [], _deckCommanders.GetValueOrDefault(deckId), partnerDefinitionId) is { } issue)
            throw new ArgumentException(issue, nameof(partnerDefinitionId));
        _deckPartners[deckId] = partnerDefinitionId;
    }

    /// <summary>The second commander of an uploaded deck (private setup metadata, like its commander).</summary>
    public void RegisterUploadedPartner(string deckId, IReadOnlyList<string> cards, string? partnerDefinitionId)
    {
        if (partnerDefinitionId is null) { _uploadedPartners.TryRemove(deckId, out _); return; }
        if (PartnerRegistrationIssue(cards, _uploadedCommanders.GetValueOrDefault(deckId), partnerDefinitionId) is { } issue)
            throw new ArgumentException(issue, nameof(partnerDefinitionId));
        _uploadedPartners[deckId] = partnerDefinitionId;
    }

    public string? GetPartnerDefinitionId(string deckId) => _uploadedPartners.GetValueOrDefault(deckId) ?? _deckPartners.GetValueOrDefault(deckId);

    private void ForgetDeckPartner(string deckId) => _deckPartners.Remove(deckId);

    private void CopyPartnersTo(MagicCardPool domain)
    {
        foreach (var pair in _deckPartners) domain._deckPartners[pair.Key] = pair.Value;
        foreach (var pair in _uploadedPartners) domain._uploadedPartners[pair.Key] = pair.Value;
    }
}
