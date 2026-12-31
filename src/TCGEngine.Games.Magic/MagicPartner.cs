// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using System.Text.RegularExpressions;
using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>
/// Two commanders (CR 702.124, 903.3c): "Partner", "Partner with [name]" (each names the other) and "Friends forever" let two
/// legendary creatures be a deck's commanders together. "Choose a Background" and "Doctor's companion" are other two-commander
/// abilities this engine does not read; they are refused by name. A companion (CR 702.139) is never a commander.
/// </summary>
public static partial class MagicPartner
{
    [GeneratedRegex(@"\APartner with (?<name>[^(<$]+?)\s*(?:\(|<i>|\z)", RegexOptions.CultureInvariant)]
    private static partial Regex PartnerWith();

    private static IEnumerable<string> Fields(CardDefinition card) =>
        card.OracleText.Split('$').Select(field => field.Trim()).Where(field => field.Length > 0);

    private static bool IsPlainPartner(string field) =>
        field == "Partner" || field.StartsWith("Partner (", StringComparison.Ordinal) || field.StartsWith("Partner <i>(", StringComparison.Ordinal);

    internal static bool HasPlainPartner(CardDefinition card) => Fields(card).Any(IsPlainPartner);

    internal static string? PartnerWithName(CardDefinition card) =>
        Fields(card).Select(field => PartnerWith().Match(field)).FirstOrDefault(match => match.Success)?.Groups["name"].Value.Trim();

    internal static bool HasFriendsForever(CardDefinition card) =>
        Fields(card).Any(field => field == "Friends forever" || field.StartsWith("Friends forever (", StringComparison.Ordinal)
            || field.StartsWith("Friends forever <i>(", StringComparison.Ordinal));

    /// <summary>A companion card (CR 702.139a): "Companion — ...". It starts outside the game and is never a commander.</summary>
    public static bool IsCompanion(CardDefinition card) =>
        Fields(card).Any(field => field.StartsWith("Companion —", StringComparison.Ordinal) || field.StartsWith("Companion -", StringComparison.Ordinal));

    private static string? UnreadTwoCommanderAbility(CardDefinition card) =>
        Fields(card).Any(field => field.StartsWith("Choose a Background", StringComparison.Ordinal)) ? "Choose a Background"
        : Fields(card).Any(field => field.StartsWith("Doctor's companion", StringComparison.Ordinal)) ? "Doctor's companion"
        : card.HasType("Background") ? "Background" : null;

    /// <summary>Whether this card has any ability that lets it be one of two commanders (read or not).</summary>
    public static bool HasTwoCommanderAbility(CardDefinition card) =>
        HasPlainPartner(card) || PartnerWithName(card) is not null || HasFriendsForever(card) || UnreadTwoCommanderAbility(card) is not null;

    /// <summary>Null when the two cards may be a deck's two commanders; otherwise the sentence that says why not.</summary>
    public static string? PairIssue(CardDefinition first, CardDefinition second)
    {
        ArgumentNullException.ThrowIfNull(first); ArgumentNullException.ThrowIfNull(second);
        if (first.Name == second.Name)
            return $"{first.Name} cannot be both of your commanders: two commanders are two different cards (CR 702.124c).";
        foreach (var card in new[] { first, second })
            if (UnreadTwoCommanderAbility(card) is { } unread)
                return $"{card.Name}'s \"{unread}\" is not read by this engine, so it cannot be one of two commanders yet.";
        // CR 702.124h: "Partner with [name]" pairs only with the named card; each of the pair names the other.
        var firstWith = PartnerWithName(first);
        var secondWith = PartnerWithName(second);
        if (firstWith is not null || secondWith is not null)
            return firstWith == second.Name && secondWith == first.Name ? null
                : $"{first.Name} and {second.Name} cannot both be your commanders: \"Partner with\" pairs a card only with the card it names (CR 702.124h).";
        // CR 702.124i: plain "Partner" pairs with any other card with plain partner; CR 702.124k: "Friends forever" likewise among themselves.
        if (HasPlainPartner(first) && HasPlainPartner(second)) return null;
        if (HasFriendsForever(first) && HasFriendsForever(second)) return null;
        return $"{first.Name} and {second.Name} cannot both be your commanders: two commanders need Partner on both, Partner with each other, or Friends forever on both (CR 702.124).";
    }

    /// <summary>
    /// The command zone of an XMage <c>.dck</c> (its <c>SB:</c> lines): companions are set aside with a note, the first other single
    /// line stays the commander, and the next single line is the partner when both cards may be partners. A second legendary
    /// commander that may not partner refuses the deck with the sentence of <see cref="PairIssue"/>. Anything else stays sideboard.
    /// </summary>
    public static DeckFormats.Parsed AssignXMageCommandZone(DeckFormats.Parsed parsed, string text, Func<string, CardDefinition?> find)
    {
        ArgumentNullException.ThrowIfNull(parsed); ArgumentNullException.ThrowIfNull(text); ArgumentNullException.ThrowIfNull(find);
        if (parsed.Partner is not null || parsed.SignatureSpell is not null || parsed.Commander is null
            || DeckFormats.Detect(text) != DeckFormats.Format.XMageDck)
            return parsed;
        var notes = new List<string>(parsed.Notes);
        var warnings = new List<string>(parsed.Warnings);
        var aside = parsed.SideboardEntries.ToList();
        var commander = parsed.Commander;
        // A companion in the first line (Lurrus) is not the commander: the next single line is.
        if (find(commander) is { } first && IsCompanion(first))
        {
            notes.Add(CompanionNote(first.Name));
            var next = aside.FindIndex(entry => entry.Count == 1 && find(entry.Name) is { } card && !IsCompanion(card));
            commander = next < 0 ? null : aside[next].Name;
            if (next >= 0) aside.RemoveAt(next);
        }
        foreach (var companion in aside.Where(entry => entry.Count == 1 && find(entry.Name) is { } card && IsCompanion(card)).ToArray())
        {
            notes.Add(CompanionNote(companion.Name));
            aside.Remove(companion);
        }
        string? partner = null;
        if (commander is not null && find(commander) is { } commanderCard
            && aside.FindIndex(entry => entry.Count == 1 && find(entry.Name) is { } card && card.HasType("Legendary")
                && (card.HasType(MagicCardTypes.Creature) || card.HasType(MagicCardTypes.Planeswalker))) is var second and >= 0)
        {
            var secondCard = find(aside[second].Name)!;
            if (PairIssue(commanderCard, secondCard) is { } issue) warnings.Add(issue);
            else { partner = secondCard.Name; aside.RemoveAt(second); }
        }
        return parsed with
        {
            Commander = commander,
            Partner = partner,
            Sideboard = aside.SelectMany(entry => Enumerable.Repeat(entry.Name, entry.Count)).ToArray(),
            SideboardEntries = aside,
            Notes = notes,
            Warnings = warnings,
        };
    }

    public static string CompanionNote(string name) =>
        $"{name} is a companion, not a commander: the deck starts without it (this engine does not play companions yet).";
}
