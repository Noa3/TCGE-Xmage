// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using System.Text.RegularExpressions;
using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>
/// Whole-sentence library searches for cards with a printed name or names:
/// "you may search your library for a card named ~, reveal it, and put it into your hand. If you do, shuffle your library.",
/// "search your library for up to three cards named ~, reveal them, put them into your hand, then shuffle your library",
/// and their battlefield / library-and-graveyard forms. Every clause has to be present; a missing destination or shuffle
/// clause refuses the sentence instead of guessing.
/// </summary>
internal static partial class NamedLibrarySearch
{
    private const RegexOptions Options = RegexOptions.CultureInvariant | RegexOptions.IgnoreCase;

    [GeneratedRegex(@"\A(?<may>you may )?search your (?<zones>library(?: and/or graveyard| and graveyard)?|graveyard and/or library) for (?<count>a card|an card|one card|up to (?:two|three) cards|any number of cards) named (?<names>.+?)(?:,\s*reveal (?:it|them|that card|those cards))?(?:,\s*(?:(?:and|then)\s+)?|\s+and\s+)put (?:it|them|that card|those cards) into your hand(?<tail>,\s*then shuffle(?: your library)?|\.\s*(?:if you do,\s*shuffle(?: your library)?|then shuffle(?: your library)?|if you search(?:ed)? your library this way,\s*shuffle(?: it| your library)?))\.?\z", Options)]
    private static partial Regex ToHand();

    [GeneratedRegex(@"\A(?<may>you may )?search your (?<zones>library(?: and/or graveyard| and graveyard)?|graveyard and/or library) for (?<count>a card|an card|one card) named (?<names>.+?)(?:,\s*reveal (?:it|that card))?(?:,\s*(?:(?:and|then)\s+)?|\s+and\s+)put (?:it|that card) onto the battlefield(?<tapped> tapped)?(?<tail>,\s*then shuffle(?: your library)?|\.\s*(?:then shuffle(?: your library)?|if you search(?:ed)? your library this way,\s*shuffle(?: it| your library)?))\.?\z", Options)]
    private static partial Regex ToBattlefield();

    [GeneratedRegex(@"\s+")]
    private static partial Regex Whitespace();

    internal static EntryLibrarySearchEffect? Read(string sentence, string cardName, bool forSpell = false, bool forActivation = false)
    {
        var text = Whitespace().Replace(sentence.Trim(), " ");
        if (ToHand().Match(text) is { Success: true } hand)
            return Build(hand, toBattlefield: false, tapped: false, reveal: true, forSpell, forActivation);
        if (ToBattlefield().Match(text) is { Success: true } field)
            return Build(field, toBattlefield: true, tapped: field.Groups["tapped"].Success, reveal: false, forSpell, forActivation);
        return null;
    }

    private static EntryLibrarySearchEffect? Build(Match match, bool toBattlefield, bool tapped, bool reveal, bool forSpell, bool forActivation)
    {
        var names = ParseNames(match.Groups["names"].Value);
        if (names is null) return null;
        var count = match.Groups["count"].Value.ToLowerInvariant();
        var maximum = count switch
        {
            "a card" or "an card" or "one card" => 1,
            "up to two cards" => 2,
            "up to three cards" => 3,
            "any number of cards" => 1,
            _ => 0,
        };
        if (maximum == 0) return null;
        var anyNumber = count == "any number of cards";
        if (toBattlefield && maximum != 1 || tapped && !toBattlefield) return null;
        var includeGraveyard = match.Groups["zones"].Value.Contains("graveyard", StringComparison.OrdinalIgnoreCase);
        var subject = (maximum > 1 || anyNumber ? "cards named " : "card named ") + string.Join(" or ", names);
        try
        {
            return new EntryLibrarySearchEffect(subject, optionalSearch: match.Groups["may"].Success,
                toBattlefield: toBattlefield, tapOnArrival: tapped, forSpell: forSpell, maximumCards: maximum,
                forActivation: forActivation, revealSelected: reveal && !toBattlefield, namedCards: names,
                includeGraveyard: includeGraveyard, anyNumber: anyNumber);
        }
        catch (ArgumentException)
        {
            return null;
        }
    }

    private static readonly HashSet<string> SmallWords = new(StringComparer.Ordinal)
        { "a", "an", "and", "at", "by", "de", "for", "from", "in", "into", "of", "on", "the", "to", "upon", "with" };

    // A card name capitalises every word but short joining words: "Nicol Bolas, the Deceiver", "Halvar, God of Battle". An
    // instruction such as "reveal it" behind the name is not part of it, so it cannot be swallowed as one.
    private static bool IsPrintedName(string name) =>
        name.Split([' ', ','], StringSplitOptions.RemoveEmptyEntries).All(word => !char.IsLower(word[0]) || SmallWords.Contains(word));

    private static string[]? ParseNames(string raw)
    {
        var text = raw.Trim();
        if (text.Length == 0 || text.Contains(" card named ", StringComparison.OrdinalIgnoreCase)
            || text.Contains(" and ", StringComparison.OrdinalIgnoreCase)
            || text.Contains(" and/or ", StringComparison.OrdinalIgnoreCase)
            || text.Any(ch => ch is ';' or ':' or '{' or '}' or '.')) return null;
        var names = text.Split(" or ", StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
        return names.Length > 0 && names.All(name => name.Length > 0
            && !name.Contains(" card", StringComparison.OrdinalIgnoreCase)
            && !name.Contains(" or a ", StringComparison.OrdinalIgnoreCase)
            && !name.Contains(" or an ", StringComparison.OrdinalIgnoreCase)
            && IsPrintedName(name)) ? names : null;
    }

    internal static bool IsNamedEffect(ICardAbility? ability) =>
        ability?.Effects is [EntryLibrarySearchEffect { NamedCards.Count: > 0 }];

    internal static bool SupportsTrigger(CardDefinition definition, TriggeredAbility ability)
    {
        if (ability is not { Costs.Count: 0, Targets.Count: 0 }
            || ability.Effects is not [EntryLibrarySearchEffect { NamedCards.Count: > 0 } search]
            || !definition.OracleText.Split('$').Any(line => line.Trim() == ability.Text.Trim())) return false;
        var text = ability.Text;
        var at = text.IndexOf("search your ", StringComparison.OrdinalIgnoreCase);
        if (at < 0) return false;
        if (at >= "you may ".Length && text[(at - "you may ".Length)..at].Equals("you may ", StringComparison.OrdinalIgnoreCase))
            at -= "you may ".Length;
        return Read(text[at..], definition.Name) is { } again && again.Id == search.Id;
    }

    internal static bool SupportsActivation(CardDefinition definition, ICardAbility ability)
    {
        if (ability is not ActivatedAbility { Targets.Count: 0, IsManaAbility: false, Effects: [EntryLibrarySearchEffect { ForActivation: true, NamedCards.Count: > 0 } search] } activation
            || !definition.OracleText.Contains(activation.Text, StringComparison.Ordinal)) return false;
        var text = ExactActivationBody.WithoutReminder(activation.Text);
        var at = text.IndexOf(": ", StringComparison.Ordinal);
        if (at <= 0) return false;
        var body = text[(at + 2)..];
        return Read(body, definition.Name, forActivation: true) is { } again && again.Id == search.Id;
    }

    internal static bool SupportsSpell(CardDefinition definition, ICardAbility ability)
    {
        if (ability is not ActivatedAbility { Targets.Count: 0, Effects: [EntryLibrarySearchEffect { ForSpell: true, NamedCards.Count: > 0 } search] }
            || !(definition.HasType(MagicCardTypes.Instant) || definition.HasType(MagicCardTypes.Sorcery))) return false;
        var text = definition.OracleText.Trim();
        if (!text.EndsWith('.')) return false;
        var lower = char.ToLowerInvariant(text[0]) + text[1..];
        return Read(lower, definition.Name, forSpell: true) is { } again && again.Id == search.Id;
    }

    internal static bool Supports(CardDefinition definition, ICardAbility ability) => ability switch
    {
        TriggeredAbility trigger => SupportsTrigger(definition, trigger),
        ActivatedAbility { Effects: [EntryLibrarySearchEffect { ForSpell: true }] } => SupportsSpell(definition, ability),
        ActivatedAbility => SupportsActivation(definition, ability),
        _ => false,
    };
}
