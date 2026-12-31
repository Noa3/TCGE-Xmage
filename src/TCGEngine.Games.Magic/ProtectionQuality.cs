// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>
/// Protection from a quality other than one colour (CR 702.16a): "protection from artifacts", "protection from Demons and from
/// Dragons", "protection from non-Spirit creatures", "protection from everything", "protection from all colors",
/// "protection from monocolored". The keyword is "protection:&lt;quality&gt;" as printed; "all colors" is the five colour
/// keywords. A source has the quality when the shared subject reader admits it (its current characteristics, in any zone),
/// so damage, targeting, blocking and enchanting/equipping by it are what MagicRules.ProtectedFromSource refuses (DEBT).
/// </summary>
internal static class ProtectionQuality
{
    private const string Prefix = MagicKeywords.Protection + ":";
    private const string Everything = "everything";
    private const string Monocolored = "monocolored";

    private static readonly Dictionary<string, string> PluralTypes = new(StringComparer.Ordinal)
    {
        ["artifacts"] = "artifact", ["enchantments"] = "enchantment", ["creatures"] = "creature", ["lands"] = "land",
        ["planeswalkers"] = "planeswalker",
    };

    /// <summary>
    /// Every keyword of a keyword line that prints protection from at least one quality that is not a single colour
    /// ("Flying, protection from enchantments"), or null when any piece is not a keyword or not a readable protection.
    /// </summary>
    internal static IReadOnlyList<string>? KeywordsOfLine(string line)
    {
        var keywords = new List<string>();
        var quality = false;
        var inProtection = false;
        foreach (var raw in line.Trim().TrimEnd('.').Split([", ", "; ", " and "], StringSplitOptions.RemoveEmptyEntries))
        {
            var piece = raw.Trim();
            if (piece.StartsWith("and ", StringComparison.Ordinal)) piece = piece[4..];
            if (OracleInterpreter.ReadKeywords.KeywordFor(piece) is { } keyword)
            {
                keywords.Add(keyword);
                inProtection = false;
                continue;
            }
            string what;
            if (piece.StartsWith("protection from ", StringComparison.OrdinalIgnoreCase)) what = piece["protection from ".Length..];
            else if (inProtection && piece.StartsWith("from ", StringComparison.Ordinal)) what = piece["from ".Length..];
            else return null;
            inProtection = true;
            if (Keywords(what) is not { } read) return null;
            keywords.AddRange(read);
            quality |= read.Any(keyword => MagicKeywords.ProtectionColors.ColorOf(keyword) is null) || what is "all colors" or "each color";
        }
        return quality ? keywords : null;
    }

    /// <summary>"black", "black and from red": protection from fixed colours only (the colour keywords), or null.</summary>
    internal static IReadOnlyList<string>? ColorKeywords(string what)
    {
        var colors = what.Split([" and from ", ", and from ", ", from "], StringSplitOptions.None).Select(color => color.Trim().ToLowerInvariant()).ToArray();
        return colors.All(MagicKeywords.ProtectionColors.All.Contains) ? [.. colors.Select(MagicKeywords.ProtectionColors.From)] : null;
    }

    private static IReadOnlyList<string>? Keywords(string what)
    {
        what = what.Trim();
        if (MagicKeywords.ProtectionColors.All.Contains(what.ToLowerInvariant()))
            return [MagicKeywords.ProtectionColors.From(what.ToLowerInvariant())];
        if (what is "all colors" or "each color") return [.. MagicKeywords.ProtectionColors.All.Select(MagicKeywords.ProtectionColors.From)];
        if (what == "multicolored") return [MagicKeywords.ProtectionFromMulticolored];
        if (what is Everything or Monocolored || Subject(what) is not null) return [Prefix + what];
        return null;
    }

    // "artifacts" -> "artifact", "legendary creatures" -> "legendary creature"; creature types read in the plural ("Demons").
    private static PermanentSubject.Test? Subject(string quality)
    {
        var words = quality.Split(' ');
        if (PluralTypes.TryGetValue(words[^1], out var single)) words[^1] = single;
        else if (PermanentSubject.CreatureTypeNoun(words[^1]) is null) return null;
        return PermanentSubject.ReadLookBack(string.Join(' ', words));
    }

    /// <summary>A protection keyword this reader produces and MagicRules.ProtectedFromSource honours (or "protection:multicolored").</summary>
    internal static bool IsKeyword(string keyword) =>
        keyword == MagicKeywords.ProtectionFromMulticolored
        || keyword.StartsWith(Prefix, StringComparison.Ordinal) && MagicKeywords.ProtectionColors.ColorOf(keyword) is null
            && keyword[Prefix.Length..] is var quality && (quality is Everything or Monocolored || Subject(quality) is not null);

    /// <summary>Whether <paramref name="keyword"/> is protection from a quality <paramref name="source"/> has.</summary>
    internal static bool Protects(MatchState state, string keyword, CardInstance source, IReadOnlyList<string> sourceColors)
    {
        if (!keyword.StartsWith(Prefix, StringComparison.Ordinal) || keyword == MagicKeywords.ProtectionFromMulticolored
            || MagicKeywords.ProtectionColors.ColorOf(keyword) is not null) return false;
        var quality = keyword[Prefix.Length..];
        return quality switch
        {
            Everything => true,
            Monocolored => sourceColors.Count == 1,
            _ => Subject(quality) is { } test && test(state, source, source.Controller),
        };
    }
}
