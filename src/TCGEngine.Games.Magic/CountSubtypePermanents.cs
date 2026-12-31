// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>Counts current permanents of a creature subtype, not just creatures.</summary>
public sealed record CountSubtypePermanents(string Subtype, bool ControlledOnly = true) : IDynamicValue
{
    public int Amount(MatchState state, AbilityResolution resolution) =>
        state.Battlefields.Count(card => (!ControlledOnly || card.Controller == resolution.Controller)
            && state.Cards.GetDefinition(card.Id) is var definition
            && (card.IsFaceDown || MagicLossProtection.HasPermanentType(definition.Types))
            && MatchesSubtype(card, definition, Subtype, state));

    /// <summary>
    /// Whether this permanent currently has the subtype: a creature type printed or granted, any other subtype (Food, Desert) printed.
    /// </summary>
    /// <remarks>
    /// <para>
    /// CR 702.73a makes changeling a characteristic answer, so a creature that gains changeling
    /// until end of turn is every creature type for exactly as long as the grant lasts. The printed
    /// check below stays what it was - a standalone characteristic-defining ability, never a
    /// mention of another object. The granted check is the separate runtime half of the same rule
    /// and is read off the instance, because the definition does not carry a grant.
    /// </para>
    /// <para>
    /// A granted changeling answers every creature type and nothing else: a word that is no creature
    /// type is the printed subtype of the face-up permanent, or it is nothing.
    /// </para>
    /// </remarks>
    internal static bool MatchesSubtype(CardInstance card, CardDefinition definition, string subtype, MatchState? state = null)
    {
        // The concealed face has no printed subtype; a later keyword grant still applies.
        if (!card.IsFaceDown && HasSubtype(definition, subtype)) return true;
        if (!CreatureTypes.Canonical.ContainsKey(CreatureTypes.Normalize(subtype)))
            // Food, Treasure, Clue, Blood, Desert ... are not creature types: such a subtype is the printed one, or it is nothing.
            return !card.IsFaceDown && definition.Types.Contains(subtype, StringComparer.OrdinalIgnoreCase);
        if (card.HasGranted(MagicKeywords.Changeling)) return true;
        // Maskwood Nexus: creatures its controller controls are every creature type.
        return state is not null && MagicRules.HasCurrentType(state, card.Id, MagicCardTypes.Creature)
            && MaskwoodNexus.ActiveFor(state, card);
    }

    internal static bool HasSubtype(CardDefinition definition, string subtype)
    {
        if (!CreatureTypes.Canonical.TryGetValue(CreatureTypes.Normalize(subtype), out var canonical)) return false;
        if (CreatureTypes.Read(definition.Types).Contains(canonical)) return true;
        // CR 702.73a: recognize standalone printed CDAs, never a mention or a grant to another object.
        // This is a bounded characteristic consumer, not admission of these cards' other abilities.
        if (definition.HasKeyword("changeling")) return true;
        foreach (var field in definition.OracleText.Split('$', StringSplitOptions.TrimEntries))
        {
            if (field.Equals("Changeling", StringComparison.OrdinalIgnoreCase)
                || field.Equals("Changeling (This card is every creature type at all times.)", StringComparison.OrdinalIgnoreCase)
                || field.Equals("Changeling (This card is every creature type.)", StringComparison.OrdinalIgnoreCase)
                // One observed catalogue row has an opening italic tag in place of the closing tag.
                || field.Equals("Changeling <i>(This card is every creature type at all times.)<i>", StringComparison.OrdinalIgnoreCase)
                || field.Equals($"{definition.Name} is every creature type (even if this card isn't on the battlefield).", StringComparison.OrdinalIgnoreCase))
                return true;
        }
        return false;
    }

    public string Describe() => $"the number of {Subtype} permanents {(ControlledOnly ? "you control" : "on the battlefield")}";
}

/// <summary>
/// "Creatures you control are every creature type. The same is true for creature spells
/// you control and creature cards you own that aren't on the battlefield." (Maskwood
/// Nexus): a battlefield-wide every-type source, read live like Blood Moon. The
/// battlefield-creature part is honoured by MagicRules.CurrentSubtypeSymbols and
/// MatchesSubtype; the spells-and-cards part has no player-relative reader yet
/// (HasSubtype is definition-only), so it stays a documented deviation.
/// </summary>
internal static class MaskwoodNexus
{
    internal const string Line = "Creatures you control are every creature type.";
    internal const string SecondLine = "The same is true for creature spells you control and creature cards you own that aren't on the battlefield.";

    // The two sentences print as one field; the first sentence opens it.
    // Only the battlefield half is carried out (ActiveFor); "The same is true for creature spells ... and creature cards ... that
    // aren't on the battlefield" is not, so a line that prints it stays unread and the card is refused.
    internal static bool IsLine(string line) => line.Trim() == Line;

    internal static bool IsSource(CardDefinition definition) =>
        definition.OracleText.Split('$').Any(field => field.Trim().StartsWith(Line, StringComparison.Ordinal));

    internal static bool ActiveFor(MatchState state, CardInstance card) =>
        state.Battlefields.Any(source => source.Controller == card.Controller && !source.IsFaceDown
            && IsSource(state.Cards.GetDefinition(source.Id)));
}
