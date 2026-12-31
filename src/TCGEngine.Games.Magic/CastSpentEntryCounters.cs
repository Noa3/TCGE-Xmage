// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using System.Globalization;
using System.Text.RegularExpressions;
using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>
/// Conditional entry-counter replacements that read the mana spent on the cast: Adamant paladins
/// ("if at least three white mana was spent to cast this spell, ~ enters with a +1/+1 counter"),
/// Henge Walker's same-colour condition, Steel Exemplar, Freestrider Commando, Marath, Glinting
/// Creeper and Prism Array. The counters are put on as the permanent enters (CR 614.1c).
/// </summary>
internal static partial class CastSpentEntryCounters
{
    [GeneratedRegex(@"\AIf at least (?<n>\w+) (?<color>white|blue|black|red|green) mana was spent to cast this spell, (?<who>.+?) enters(?: the battlefield)? with (?<counters>.+?)\.\z", RegexOptions.CultureInvariant)]
    private static partial Regex AdamantColor();

    [GeneratedRegex(@"\AIf at least (?<n>\w+) mana of the same color was spent to cast this spell, (?<who>.+?) enters(?: the battlefield)? with (?<counters>.+?)\.\z", RegexOptions.CultureInvariant)]
    private static partial Regex AdamantSameColor();

    [GeneratedRegex(@"\A(?<who>.+?) enters(?: the battlefield)? with (?<counters>.+?) unless two or more colors of mana were spent to cast it\.\z", RegexOptions.CultureInvariant)]
    private static partial Regex UnlessTwoColors();

    [GeneratedRegex(@"\A(?<who>.+?) enters(?: the battlefield)? with (?<counters>.+?) if it wasn't cast or no mana was spent to cast it\.\z", RegexOptions.CultureInvariant)]
    private static partial Regex IfNotCastOrNoMana();

    [GeneratedRegex(@"\A(?<who>.+?) enters(?: the battlefield)? with a number of \+1/\+1 counters on it equal to the amount of mana spent to cast it\.\z", RegexOptions.CultureInvariant)]
    private static partial Regex PerManaSpent();

    [GeneratedRegex(@"\A(?<who>.+?) enters(?: (?:the )?(?:battlefield|battlfield))? with (?<counters>.+?) for each color of mana spent to cast it\.\z", RegexOptions.CultureInvariant)]
    private static partial Regex PerColorSpent();

    private static int? Number(string word) => word.ToLowerInvariant() switch
    {
        "a" or "an" or "one" => 1, "two" => 2, "three" => 3, "four" => 4, "five" => 5, "six" => 6,
        "seven" => 7, "eight" => 8, "nine" => 9, "ten" => 10,
        _ => int.TryParse(word, NumberStyles.None, CultureInfo.InvariantCulture, out var n) && n is > 0 and < 100 ? n : null,
    };

    private static bool IsSelf(string who, string name) =>
        who.Equals(name, StringComparison.OrdinalIgnoreCase)
        || who is "This creature" or "This permanent" or "This artifact" or "This land" or "~"
        || name.Contains(',') && who.Equals(name[..name.IndexOf(',')], StringComparison.OrdinalIgnoreCase);

    private static (string Type, int Amount)? ReadCounters(string text, int multiplier = 1)
    {
        var trimmed = text.Trim();
        if (trimmed.EndsWith(" on it", StringComparison.Ordinal)) trimmed = trimmed[..^" on it".Length];
        if (trimmed is "a +1/+1 counter" or "one +1/+1 counter" or "an +1/+1 counter")
            return (MagicCounters.PlusOnePlusOne, multiplier);
        var match = Regex.Match(trimmed, @"\A(?<n>\w+) \+1/\+1 counters?\z", RegexOptions.CultureInvariant);
        return match.Success && Number(match.Groups["n"].Value) is { } amount ? (MagicCounters.PlusOnePlusOne, amount * multiplier) : null;
    }

    private static (string Type, int Amount)? ReadCrystal(string text)
    {
        var trimmed = text.Trim();
        if (trimmed.EndsWith(" on it", StringComparison.Ordinal)) trimmed = trimmed[..^" on it".Length];
        return trimmed is "a crystal counter" or "one crystal counter" or "an crystal counter"
            ? ("crystal", 1) : null;
    }

    internal static bool Has(CardDefinition definition) =>
        definition.OracleText.Split('$').Any(line => IsLine(definition.Name, definition.Types, line));

    internal static bool IsLine(XmageCard card, string line) =>
        IsLine(card.Name, card.Types, line);

    internal static bool IsLine(string name, IReadOnlyList<string> types, string line)
    {
        if (!MagicLossProtection.HasPermanentType(types)) return false;
        var text = AbilityWords.Strip(line.Trim());
        if (AdamantColor().Match(text) is { Success: true } a && IsSelf(a.Groups["who"].Value, name)
            && ColorLetter(a.Groups["color"].Value) is not null && ReadCounters(a.Groups["counters"].Value) is not null) return true;
        if (AdamantSameColor().Match(text) is { Success: true } s && IsSelf(s.Groups["who"].Value, name)
            && Number(s.Groups["n"].Value) is not null && ReadCounters(s.Groups["counters"].Value) is not null) return true;
        if (UnlessTwoColors().Match(text) is { Success: true } u && IsSelf(u.Groups["who"].Value, name)
            && ReadCounters(u.Groups["counters"].Value) is not null) return true;
        if (IfNotCastOrNoMana().Match(text) is { Success: true } f && IsSelf(f.Groups["who"].Value, name)
            && ReadCounters(f.Groups["counters"].Value) is not null) return true;
        if (PerManaSpent().Match(text) is { Success: true } p && IsSelf(p.Groups["who"].Value, name)) return true;
        if (PerColorSpent().Match(text) is { Success: true } c && IsSelf(c.Groups["who"].Value, name)
            && (ReadCounters(c.Groups["counters"].Value) is not null || ReadCrystal(c.Groups["counters"].Value) is not null)) return true;
        return false;
    }

    private static char? ColorLetter(string word) => word.ToLowerInvariant() switch
    {
        "white" => 'W', "blue" => 'U', "black" => 'B', "red" => 'R', "green" => 'G', _ => null,
    };

    /// <summary>Counters this card's conditional entry line puts on it, given the cast record still on the stack.</summary>
    internal static IReadOnlyList<(string Type, int Amount)> Counters(CardInstance card, CardDefinition definition, ZoneId from)
    {
        if (card.IsFaceDown) return [];
        foreach (var raw in definition.OracleText.Split('$'))
        {
            var text = AbilityWords.Strip(raw.Trim());
            if (AdamantColor().Match(text) is { Success: true } a && IsSelf(a.Groups["who"].Value, definition.Name)
                && ColorLetter(a.Groups["color"].Value) is { } color && ReadCounters(a.Groups["counters"].Value) is { } colorCounters)
            {
                var needed = AdamantCount(a.Groups["n"].Value) ?? 3;
                return from.Kind == ZoneKind.Stack && SpentManaEntry.RecordedColorCount(card, color) >= needed
                    ? [colorCounters] : [];
            }
            if (AdamantSameColor().Match(text) is { Success: true } s && IsSelf(s.Groups["who"].Value, definition.Name)
                && ReadCounters(s.Groups["counters"].Value) is { } sameCounters)
            {
                var needed = AdamantCount(s.Groups["n"].Value) ?? 3;
                return from.Kind == ZoneKind.Stack && SpentManaEntry.RecordedMaxColorCount(card) >= needed
                    ? [sameCounters] : [];
            }
            if (UnlessTwoColors().Match(text) is { Success: true } u && IsSelf(u.Groups["who"].Value, definition.Name)
                && ReadCounters(u.Groups["counters"].Value) is { } unlessCounters)
                return SpentManaEntry.RecordedColors(card).Length < 2 ? [unlessCounters] : [];
            if (IfNotCastOrNoMana().Match(text) is { Success: true } f && IsSelf(f.Groups["who"].Value, definition.Name)
                && ReadCounters(f.Groups["counters"].Value) is { } ifCounters)
                return from.Kind != ZoneKind.Stack || SpentManaEntry.SpentManaOf(card) == 0 ? [ifCounters] : [];
            if (PerManaSpent().Match(text) is { Success: true } p && IsSelf(p.Groups["who"].Value, definition.Name))
                return from.Kind == ZoneKind.Stack && SpentManaEntry.SpentManaOf(card) is > 0 and var spent
                    ? [(MagicCounters.PlusOnePlusOne, spent)] : [];
            if (PerColorSpent().Match(text) is { Success: true } c && IsSelf(c.Groups["who"].Value, definition.Name))
            {
                var colors = from.Kind == ZoneKind.Stack ? SpentManaEntry.RecordedColors(card).Length : 0;
                if (colors <= 0) return [];
                if (ReadCrystal(c.Groups["counters"].Value) is { } crystal) return [(crystal.Type, crystal.Amount * colors)];
                if (ReadCounters(c.Groups["counters"].Value) is { } perColor) return [(perColor.Type, perColor.Amount * colors)];
            }
        }
        return [];
    }

    private static int? AdamantCount(string word) => Number(word);
}
