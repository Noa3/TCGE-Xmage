// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

namespace TCGEngine.Games.Magic;

using TCGEngine.Core;

/// <summary>
/// Magic's cards and deck rules, as the deck editor needs them.
/// </summary>
/// <remarks>
/// <para>
/// <b>The bridge between one game and a generic editor.</b> The editor asks for
/// <see cref="IDeckSource"/>; this wraps the pool and the format so that Magic needs no special
/// case, and so that a second game can answer the same questions without the editor learning its
/// name.
/// </para>
/// <para>
/// <b>The card lookup is the pool's own.</b> <c>MagicCardPool.Find</c> already handles printings,
/// normalisation and the "which printing can the engine actually run" tie-break. Handing it over
/// rather than reimplementing it is the point of the interface.
/// </para>
/// </remarks>
public sealed class MagicDeckSource : IDeckSource, IDeckEditPolicy
{
    // Magic's own deck rules for the shared deck editor (DeckBuilder in TCGEngine.Core).
    bool IDeckEditPolicy.FindsByPrintingId => true;
    bool IDeckEditPolicy.IsExemptFromCopyLimits(CardDefinition card) => MagicBasicLands.Is(card);
    bool IDeckEditPolicy.HasPrintedCopyLimit(CardDefinition card) => MagicDeckCopyLimit.Of(card) is not null;
    DeckValidationIssue? IDeckEditPolicy.DeckIssue(IReadOnlyDictionary<string, int> cards, string? leaderId, string? signatureSpellId) =>
        CommanderIssue(cards, leaderId, signatureSpellId);
    DeckValidationIssue? IDeckEditPolicy.LegalityIssue(string cardName, int copies) => Format.LegalityIssue(cardName, copies);
    bool IDeckEditPolicy.SupportsSignatureSpell => Format.HasSignatureSpell;
    // Two commanders (CR 702.124): Partner, Partner with, Friends forever (MagicPartner); never beside a Signature Spell's oathbreaker.
    bool IDeckEditPolicy.SupportsSecondLeader => Rules.SupportsCommander && !Format.HasSignatureSpell;
    string? IDeckEditPolicy.SecondLeaderRefusal(CardDefinition leader, CardDefinition card) => MagicPartner.PairIssue(leader, card);
    DeckValidationIssue? IDeckEditPolicy.DeckIssue(IReadOnlyDictionary<string, int> cards, string? leaderId, string? signatureSpellId,
        string? secondLeaderId) => Rules.SupportsCommander
            ? CommanderDeckLegality.Check(_pool, Format, cards, leaderId, signatureSpellId, secondLeaderId) : null;
    string? IDeckEditPolicy.SignatureSpellRefusal(CardDefinition card) => MagicOathbreaker.IsSignatureSpellKind(card)
        ? null : $"{card.Name} is neither an instant nor a sorcery, so it cannot be a Signature Spell.";
    string IDeckEditPolicy.ResolveFinish(CardDefinition card, string finish) => MagicFinishes.Resolve(card, finish);
    IReadOnlyList<string> IDeckEditPolicy.OfferedFinishes(CardDefinition card) => MagicFinishes.Offered(card);
    (IReadOnlyList<(string Finish, int Count)> Kept, IReadOnlyList<int> NotKept) IDeckEditPolicy.SplitFinishes(
        CardDefinition card, IReadOnlyList<(string Finish, int Count)> requests, int copies)
    {
        var split = MagicFinishes.Split(card, requests.Select(request => new MagicFinishes.Request(request.Finish, request.Count)).ToArray(), copies);
        return (split.Kept, split.NotKept);
    }

    private readonly MagicCardPool _pool;
    private readonly List<CardDefinition> _all;

    public MagicDeckSource(MagicCardPool pool, MagicFormat format)
    {
        ArgumentNullException.ThrowIfNull(pool);
        ArgumentNullException.ThrowIfNull(format);

        _pool = pool;
        Format = format;

        // Materialised once. GetAllDefinitions() builds a fresh list over the whole pool on every
        // call - 65 000 definitions - and the editor searches it on every keystroke.
        _all = pool.GetAllDefinitions().Where(definition => !PrepareSpells.IsInset(definition)).ToList();

        DisplayName = format.DisplayName;

        var size = format.DeckSize;

        Rules = new DeckBuildRules
        {
            MaxCopiesPerCard = format.MaxCopiesPerCard,
            CommanderMaxCopies = format.CommanderMaxCopies,

            // Present exactly when the format caps the commander. The builder used to ask whether
            // this format IS MagicFormat.Commander by reference, which answered "no commander" for
            // Commander (2 Teams) - a format that sets CommanderMaxCopies = 1 and whose own comment
            // says the same rule reads the same four fields. Reading the field answers for both.
            SupportsCommander = format.CommanderMaxCopies is not null,

            UniqueCardNames = format.UniqueCardNames,
            MinimumSize = size?.Minimum ?? 0,
            MaximumSize = size?.Maximum,
            BannedTypes = format.BannedTypes,
            ValidateCard = (name, copies) => _pool.Find(name) is { } definition
                ? format.ValidateDefinition(definition, copies) : format.ValidateCard(name, copies),
        };
    }

    /// <summary>
    /// The format behind these rules.
    /// </summary>
    /// <remarks>
    /// Kept because <c>DeckBuilder.Format</c> is public and callers read it - the editor shows the
    /// format's name, and a deck file records it. A source that is not Magic's has no format to
    /// hand back, which is why the builder's property is nullable.
    /// </remarks>
    public MagicFormat Format { get; }

    public string DisplayName { get; }

    public string FormatName => Format.Name;

    public DeckBuildRules Rules { get; }

    public IReadOnlyCollection<CardDefinition> All => _all;

    public CardDefinition? Find(string name) => _pool.Find(name);

    /// <summary>The catalogue names a set in full; other tools write its code (<see cref="MagicSetCodes"/>).</summary>
    public IReadOnlyCollection<string> SetNamesFor(string setCode) => MagicSetCodes.NamesFor(setCode);

    /// <summary>A card is its name (CR 201.2, 108.1): a printing the catalogue does not list plays as another one of the same card.</summary>
    public CardDefinition? StandInFor(string name, CardDefinition? sameSet) => StandIn(_pool, name, sameSet);

    /// <summary>The same set's printing where it is playable, otherwise the one the name stands for (a playable one, where there is any).</summary>
    internal static CardDefinition? StandIn(MagicCardPool pool, string name, CardDefinition? sameSet) =>
        sameSet is not null && DeckAuditor.Classify(pool, sameSet) is CardSupport.Supported or CardSupport.Vanilla ? sameSet : pool.Find(name);

    public DeckValidationIssue? CommanderIssue(IReadOnlyDictionary<string, int> cards, string? commanderId) =>
        Rules.SupportsCommander ? CommanderDeckLegality.Check(_pool, Format, cards, commanderId) : null;

    public string? ValidateUpload(IReadOnlyList<string> cards, string? commanderId) =>
        CommanderDeckLegality.ValidateUpload(_pool, Format, cards, commanderId);

    /// <summary>The commander check with the deck's Signature Spell (Oathbreaker, <see cref="MagicOathbreaker"/>).</summary>
    public DeckValidationIssue? CommanderIssue(IReadOnlyDictionary<string, int> cards, string? commanderId, string? signatureSpellId) =>
        Rules.SupportsCommander || signatureSpellId is not null
            ? CommanderDeckLegality.Check(_pool, Format, cards, commanderId, signatureSpellId) : null;

    /// <summary>The upload check with the deck's Signature Spell (Oathbreaker).</summary>
    public string? ValidateUpload(IReadOnlyList<string> cards, string? commanderId, string? signatureSpellId) =>
        CommanderDeckLegality.ValidateUpload(_pool, Format, cards, commanderId, signatureSpellId);

    /// <summary>The upload check with a second commander (CR 702.124).</summary>
    public string? ValidateUpload(IReadOnlyList<string> cards, string? commanderId, string? signatureSpellId, string? partnerId) =>
        CommanderDeckLegality.ValidateUpload(_pool, Format, cards, commanderId, signatureSpellId, partnerId);

    /// <summary>Whether a deck of this source names a Signature Spell (Oathbreaker).</summary>
    public bool SupportsSignatureSpell => Format.HasSignatureSpell;
}
