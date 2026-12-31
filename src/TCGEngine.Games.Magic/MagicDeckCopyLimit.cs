// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using System.Globalization;
using System.Text.RegularExpressions;
using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>
/// How many copies of one card its own deck-building text allows: <see cref="Maximum"/> is the number, or null for
/// "any number".
/// </summary>
public sealed record PrintedCopyLimit(int? Maximum);

/// <summary>
/// A card's own rule about how many of it a deck may hold, read from its printed text: "A deck can have any number of
/// cards named Relentless Rats.", "A deck can have up to seven cards named Seven Dwarves." (CR 100.2a, 903.5b).
/// </summary>
/// <remarks>
/// <para>
/// <b>What the text does, from the cards' rulings.</b> It "lets you ignore the 'four-of' rule" and "also lets you
/// ignore the 'singleton' rule in formats like Commander" (Nazgûl, Slime Against Humanity, Templar Knight, Cid,
/// Timeless Artificer); it "doesn't let you ignore format legality"; and a number in it is a ceiling in every deck,
/// Limited included: "If you're fortunate enough to open or draft eight or more Seven Dwarves during a Limited event,
/// you can include only seven of them in your deck." Unglued's Once More with Feeling prints the third shape, "A deck
/// can have only one card named Once More with Feeling.", a ceiling of one.
/// </para>
/// <para>
/// <b>Read from the text, not from a list of names.</b> Every printing in the catalogue that carries the sentence is
/// honoured, a reprint or a new card included, and a card without it keeps the format's rule. The sentence must name
/// the card itself (compared with <see cref="MagicCardNameFold"/>, so "Nazgul" in the catalogue is "Nazgûl").
/// </para>
/// </remarks>
public static class MagicDeckCopyLimit
{
    // One ability of the printed text: abilities are separated by '$' in the catalogue and by line breaks elsewhere.
    // "DCI ruling - A deck can have only one ..." shares its paragraph with the rest of the card, so the sentence may
    // also start after a space.
    private static readonly Regex Sentence = new(
        @"(?<![^\s$])A deck can have (?:(?<any>any number of cards)|up to (?<count>[a-z]+|\d+) cards|only (?<one>one) card) named (?<name>[^$\n]+?)\.(?=\s*(?:$|\$|\n))",
        RegexOptions.CultureInvariant);

    private static readonly string[] Numbers =
        ["zero", "one", "two", "three", "four", "five", "six", "seven", "eight", "nine", "ten", "eleven", "twelve"];

    /// <summary>The deck-building limit the card's own text sets, or null when it prints none.</summary>
    public static PrintedCopyLimit? Of(CardDefinition card)
    {
        ArgumentNullException.ThrowIfNull(card);
        return Of(card.Name, card.OracleText.Length > 0 ? card.OracleText : card.RulesText);
    }

    /// <summary>The limit a card of this name and printed text sets for itself, or null when the text sets none.</summary>
    public static PrintedCopyLimit? Of(string name, string? printedText)
    {
        ArgumentNullException.ThrowIfNull(name);
        if (string.IsNullOrEmpty(printedText) || !printedText.Contains("A deck can have ", StringComparison.Ordinal))
            return null;

        foreach (Match match in Sentence.Matches(printedText))
        {
            if (!string.Equals(MagicCardNameFold.Fold(match.Groups["name"].Value.Trim()), MagicCardNameFold.Fold(name), StringComparison.Ordinal))
                continue;
            if (match.Groups["any"].Success)
                return new PrintedCopyLimit(null);
            if (match.Groups["one"].Success)
                return new PrintedCopyLimit(1);
            if (Count(match.Groups["count"].Value) is { } count)
                return new PrintedCopyLimit(count);
        }

        return null;
    }

    private static int? Count(string word)
    {
        if (int.TryParse(word, NumberStyles.None, CultureInfo.InvariantCulture, out var digits))
            return digits;
        var index = Array.IndexOf(Numbers, word);
        return index > 0 ? index : null;
    }
}
