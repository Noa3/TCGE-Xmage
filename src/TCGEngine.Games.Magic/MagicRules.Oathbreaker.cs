// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using System.Globalization;
using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>
/// Oathbreaker in a match (<see cref="MagicOathbreaker"/>): the Signature Spell beside the Oathbreaker in the command
/// zone, cast from there only while the Oathbreaker is on the battlefield under its owner's control, taxed per cast, and
/// returned to the command zone from everywhere else.
/// </summary>
/// <remarks>
/// <para>
/// <b>The Oathbreaker is the deck's commander.</b> It is designated, dealt into the command zone, cast and taxed by the
/// Commander machinery the module already has (MagicRules.CommanderCasting.cs), and every "your commander" means it
/// (rules page 906.14). Its own return rule (906.10) is in MagicRules.OathbreakerReturns.cs.
/// </para>
/// <para>
/// <b>Nothing here runs outside Oathbreaker.</b> Every hook asks <see cref="IsOathbreakerMatch"/> (a Commander match
/// whose format has a Signature Spell) or a designation only an Oathbreaker setup makes, and writes no counter in any
/// other match, so every other game is dealt, played and serialized exactly as before.
/// </para>
/// </remarks>
public sealed partial class MagicRules
{
    private const string SignatureSpellCounterPrefix = "magic.oathbreaker.signature:";
    private readonly HashSet<CardInstanceId> _signatureSpells = new();

    /// <summary>Whether this match plays Oathbreaker: the Commander rules with a format that has a Signature Spell.</summary>
    public bool IsOathbreakerMatch => Commander is not null && Format?.HasSignatureSpell == true;

    /// <summary>Whether this card is a designated Signature Spell of this match.</summary>
    public bool IsDesignatedSignatureSpell(CardInstanceId card) => IsOathbreakerMatch && _signatureSpells.Contains(card);

    /// <summary>The designated Signature Spells of this match, in card id order.</summary>
    public IReadOnlyList<CardInstanceId> SignatureSpells => _signatureSpells.OrderBy(id => id.Value).ToArray();

    /// <summary>Setup hook: the Signature Spell this seat's deck names, dealt into the command zone; null outside Oathbreaker.</summary>
    private string? SignatureSpellDefinitionFor(MatchConfig config, PlayerId player) =>
        IsOathbreakerMatch && player.Value < config.Players.Count
            ? _pool.GetSignatureSpellDefinitionId(config.Players[player.Value].DeckListId) : null;

    /// <summary>Setup hook: the instance dealt into the command zone as its owner's Signature Spell.</summary>
    private void DesignateSignatureSpell(CardInstanceId card) => _signatureSpells.Add(card);

    /// <summary>Whether this player's Oathbreaker is on the battlefield under their control (906.4a / 906.11).</summary>
    private bool OathbreakerOnBattlefield(MatchState state, PlayerId owner) =>
        Commander is { } commander && state.Battlefields.Any(card => card.Owner == owner && card.Controller == owner
            && commander.IsDesignatedCommander(card.Id));

    /// <summary>Whether this card is its owner's Signature Spell in their command zone and may be cast now (906.11).</summary>
    private bool CanCastSignatureSpellFromCommandZone(MatchState state, CardInstance card, PlayerId player) =>
        IsDesignatedSignatureSpell(card.Id) && card.Owner == player && card.Zone == ZoneId.Of(ZoneKind.CommandZone, player)
        && OathbreakerOnBattlefield(state, player);

    /// <summary>The command-zone permission of a cast: a designated commander (CR 903.8) or an Oathbreaker's Signature Spell.</summary>
    private bool CanCastFromCommandZone(MatchState state, CardInstance card, PlayerId player) =>
        CanCastCommanderFromCommandZone(card, player) || CanCastSignatureSpellFromCommandZone(state, card, player);

    /// <summary>
    /// The refusal of a Signature Spell cast from the command zone while its Oathbreaker is not on the battlefield under
    /// its owner's control; null for every other cast.
    /// </summary>
    private ActionResult? SignatureSpellCastRefusal(MatchState state, CardInstance card, PlayerId player)
    {
        if (!IsDesignatedSignatureSpell(card.Id) || card.Zone.Kind != ZoneKind.CommandZone || card.Owner != player
            || CanCastSignatureSpellFromCommandZone(state, card, player))
            return null;
        return ActionResult.Rejected("Your Signature Spell can be cast only while your Oathbreaker is on the battlefield under your control.");
    }

    /// <summary>
    /// Rules page 906.12 / 906.12a: a Signature Spell that would go anywhere but the command zone or the stack goes to its
    /// owner's command zone instead - on resolution, when countered, exiled, returned to a hand or put into a library -
    /// ahead of every other replacement (buyback, flashback's exile, rebound).
    /// </summary>
    /// <remarks>Applied last in <see cref="ReplaceDestination"/>, after the other replacements' own bookkeeping ran.</remarks>
    private ZoneId ReplaceSignatureSpellDestination(MatchState state, CardInstanceId card, ZoneId to)
    {
        if (to.Kind is ZoneKind.CommandZone or ZoneKind.Stack || !IsDesignatedSignatureSpell(card)
            || state.Cards.TryGet(card) is not { } spell)
            return to;
        // A replacement this one overrode leaves no mark of its own behind.
        spell.Tags.Remove(ShuffleInsteadOfGraveyard.Tag);
        spell.Tags.Remove(Madness.Tag);
        return ZoneId.Of(ZoneKind.CommandZone, spell.Owner);
    }

    /// <summary>Zone-change hook: a Signature Spell back in the command zone is its owner's again, face up.</summary>
    private void OnSignatureSpellZoneChanged(MatchState state, CardInstanceId card, ZoneId to)
    {
        if (to.Kind != ZoneKind.CommandZone || !IsDesignatedSignatureSpell(card) || state.Cards.TryGet(card) is not { } spell)
            return;
        spell.Controller = spell.Owner;
        spell.IsFaceDown = false;
        spell.IsTapped = false;
    }

    /// <summary>Whether a completed cast from the command zone counts towards this card's tax: a commander or a Signature Spell.</summary>
    private bool CountsCommandZoneCast(CardInstanceId card) =>
        Commander?.IsDesignatedCommander(card) == true || IsDesignatedSignatureSpell(card);

    private static string SignatureSpellCounterKey(CardInstanceId card) =>
        FormattableString.Invariant($"{SignatureSpellCounterPrefix}{card.Value}");

    /// <summary>Snapshot hook: the Signature Spell designations, written only in a match that has them.</summary>
    private void CaptureSignatureSpellCounters(IDictionary<string, long> counters)
    {
        foreach (var card in _signatureSpells.OrderBy(id => id.Value))
            counters[SignatureSpellCounterKey(card)] = 1;
    }

    private bool TryReadSignatureSpellCounters(IReadOnlyDictionary<string, long> counters, out List<CardInstanceId> designations, out string? error)
    {
        designations = new();
        error = null;
        foreach (var (key, value) in counters)
        {
            if (!key.StartsWith(SignatureSpellCounterPrefix, StringComparison.Ordinal))
                continue;
            if (Commander is null || value != 1
                || !long.TryParse(key[SignatureSpellCounterPrefix.Length..], NumberStyles.None, CultureInfo.InvariantCulture, out var id)
                || id <= 0 || key != SignatureSpellCounterKey(new CardInstanceId(id)))
            {
                error = "The snapshot contains an invalid Signature Spell designation counter.";
                return false;
            }
            designations.Add(new CardInstanceId(id));
        }
        return true;
    }

    /// <summary>Snapshot hook: replaces the designations with the snapshot's (none in a match without Oathbreaker).</summary>
    private void RestoreSignatureSpellCounters(IReadOnlyDictionary<string, long> counters)
    {
        if (!TryReadSignatureSpellCounters(counters, out var designations, out var error))
            throw new ArgumentException(error, nameof(counters));
        _signatureSpells.Clear();
        _signatureSpells.UnionWith(designations);
    }
}
