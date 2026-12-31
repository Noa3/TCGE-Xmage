// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using System.Text.RegularExpressions;
using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>
/// "~ enters the battlefield with N +1/+1 counters on it." / "This creature enters with ..." (CR 614.1c, 122.6): a
/// replacement effect, so the counters are on the permanent as it enters (MagicRules.PrintedEntryCounters), not added by a
/// trigger. Only the unconditional sentence with a fixed number of +1/+1 or -1/-1 counters.
/// </summary>
internal static partial class PrintedEntryCounterSentence
{
    [GeneratedRegex(@"\A(?<who>.+?) enters(?: the battlefield)? with (?<n>a|an|one|two|three|four|five|six|seven|eight|nine|ten|\d+) (?<kind>[+-]\d+/[+-]\d+|[a-z]+) counters? on (?:it|him|her)\.\z",
        RegexOptions.CultureInvariant)]
    private static partial Regex Sentence();

    [GeneratedRegex(@"\A(?<who>.+?) enters(?: the battlefield)? with (?<n>a|an|one|two|three|four|five|six|seven|eight|nine|ten|\d+) (?<kind>\+1/\+1|-1/-1) counters? on (?:it|him|her) for each creature that died this turn\.\z",
        RegexOptions.CultureInvariant)]
    private static partial Regex DeathCountSentence();

    private static int? Number(string word) => word switch
    {
        "a" or "an" or "one" => 1, "two" => 2, "three" => 3, "four" => 4, "five" => 5, "six" => 6, "seven" => 7, "eight" => 8,
        "nine" => 9, "ten" => 10,
        _ => int.TryParse(word, out var n) && n is > 0 and < 100 ? n : null,
    };

    internal static (string Type, int Amount)? Read(string name, string line)
    {
        if (Sentence().Match(line.Trim()) is not { Success: true } match || Number(match.Groups["n"].Value) is not { } amount) return null;
        var who = match.Groups["who"].Value;
        if (who != name && who is not ("This creature" or "This permanent" or "This artifact")
            && !(name.Contains(',') && who == name[..name.IndexOf(',')])) return null;
        // "three charge counters": any named counter enters with the permanent (CR 122.6).
        return (match.Groups["kind"].Value switch
        {
            "+1/+1" => MagicCounters.PlusOnePlusOne,
            "-1/-1" => MagicCounters.MinusOneMinusOne,
            var named => named,
        }, amount);
    }

    // "~ enters the battlefield with a +1/+1 counter on it for each creature that died this turn." (Bloodcrazed Paladin)
    internal static (string Type, int Amount)? DeathCountEntry(string name, string line)
    {
        if (DeathCountSentence().Match(line.Trim()) is not { Success: true } match || Number(match.Groups["n"].Value) is not { } per) return null;
        var who = match.Groups["who"].Value;
        if (who != name && who is not ("This creature" or "This permanent" or "This artifact")
            && !(name.Contains(',') && who == name[..name.IndexOf(',')])) return null;
        return (match.Groups["kind"].Value == "+1/+1" ? MagicCounters.PlusOnePlusOne : MagicCounters.MinusOneMinusOne, per);
    }

    internal static (string Type, int Per)? DeathCountEntryOf(CardDefinition definition) =>
        definition.OracleText.Split('$').Select(line => DeathCountEntry(definition.Name, line)).FirstOrDefault(entry => entry is not null);

    // "(Legendary )creatures you control enter the battlefield with an additional +1/+1 counter on them.":
    // a replacement on other permanents' entry (Bard Class), applied by MagicRules.PrintedEntryCounters.
    [GeneratedRegex(@"\A(?<legendary>Legendary )?creatures you control enter the battlefield with an additional (?<kind>\+1/\+1|-1/-1) counter on them\.\z",
        RegexOptions.CultureInvariant)]
    private static partial Regex GroupSentence();

    [GeneratedRegex(@"\AEach (?<other>other )?(?<subtype>[A-Z][A-Za-z]+) creature you control enters(?: the battlefield)? with an additional (?:(?<n>a|an|one|two|three|four|five|six|seven|eight|nine|ten|\d+) )?(?<kind>\+1/\+1|-1/-1) counters? on it\.\z",
        RegexOptions.CultureInvariant)]
    private static partial Regex SubtypeCreatureGroupSentence();

    [GeneratedRegex(@"\AEach (?<other>other )?non-Human creature you control enters(?: the battlefield)? with an additional (?:(?<n>a|an|one|two|three|four|five|six|seven|eight|nine|ten|\d+) )?(?<kind>\+1/\+1|-1/-1) counters? on it\.\z",
        RegexOptions.CultureInvariant)]
    private static partial Regex NonHumanGroupSentence();

    [GeneratedRegex(@"\AEach (?<other>other )?creature you control that's an? (?<types>[A-Z][A-Za-z]+(?: or [A-Z][A-Za-z]+)?) enters(?: the battlefield)? with an additional (?:(?<n>a|an|one|two|three|four|five|six|seven|eight|nine|ten|\d+) )?(?<kind>\+1/\+1|-1/-1) counters? on it\.\z",
        RegexOptions.CultureInvariant)]
    private static partial Regex TypeUnionGroupSentence();

    [GeneratedRegex(@"\AEach (?<other>other )?creature you control enters(?: the battlefield)? with an additional (?:(?<n>a|an|one|two|three|four|five|six|seven|eight|nine|ten|\d+) )?(?<kind>\+1/\+1|-1/-1) counters? on it\.\z",
        RegexOptions.CultureInvariant)]
    private static partial Regex PlainCreatureGroupSentence();

    [GeneratedRegex(@"\AEach (?<other>other )?(?<subtype>[A-Z][A-Za-z]+) you control enters(?: the battlefield)? with an additional (?:(?<n>a|an|one|two|three|four|five|six|seven|eight|nine|ten|\d+) )?(?<kind>\+1/\+1|-1/-1) counters? on it\.\z",
        RegexOptions.CultureInvariant)]
    private static partial Regex SubtypeYouControlGroupSentence();

    internal sealed record GroupEntry(bool Legendary, bool Other, IReadOnlyList<string> Subtypes, bool NonHuman, string CardType, int Amount)
    {
        internal string Kind { get; init; } = MagicCounters.PlusOnePlusOne;
    }

    internal static GroupEntry? ReadGroupEntry(string line)
    {
        var text = line.Trim();
        if (GroupSentence().Match(text) is { Success: true } legacy)
            return new(legacy.Groups["legendary"].Success, false, [], false, MagicCardTypes.Creature, 1)
            {
                Kind = legacy.Groups["kind"].Value == "-1/-1" ? MagicCounters.MinusOneMinusOne : MagicCounters.PlusOnePlusOne,
            };
        Match match;
        IReadOnlyList<string> subtypes = [];
        bool other = false, nonHuman = false, legendary = false;
        GroupEntry? parse(Match m, IReadOnlyList<string> names, bool nh = false)
        {
            var amount = m.Groups["n"].Success ? Number(m.Groups["n"].Value) : 1;
            if (amount is null) return null;
            if (amount <= 0) return null;
            var kind = m.Groups["kind"].Value == "+1/+1" ? MagicCounters.PlusOnePlusOne
                : m.Groups["kind"].Value == "-1/-1" ? MagicCounters.MinusOneMinusOne : m.Groups["kind"].Value;
            return new(legendary, m.Groups["other"].Success, names, nh, MagicCardTypes.Creature, amount.Value) { Kind = kind };
        }
        if ((match = SubtypeCreatureGroupSentence().Match(text)).Success)
            return parse(match, [match.Groups["subtype"].Value]);
        if ((match = NonHumanGroupSentence().Match(text)).Success)
            return parse(match, [], true);
        if ((match = TypeUnionGroupSentence().Match(text)).Success)
            return parse(match, match.Groups["types"].Value.Split(" or ", StringSplitOptions.TrimEntries));
        if ((match = PlainCreatureGroupSentence().Match(text)).Success)
            return parse(match, []);
        if ((match = SubtypeYouControlGroupSentence().Match(text)).Success)
            return parse(match, [match.Groups["subtype"].Value]);
        return null;
    }

    // Existing signature preserved for callers that read legacy group entries; new callers use ReadGroupEntry.
    internal static (bool Legendary, string Type, int Amount)? ReadLegacyGroupEntry(string line) =>
        ReadGroupEntry(line) is { } entry ? (entry.Legendary, entry.Kind, entry.Amount) : null;

    // "As long as ~ is in your graveyard, each <Subtype> creature you control enters the
    // battlefield with an additional +1/+1 counter on it." (Dearly Departed): the source
    // sits in its owner's graveyard, applied by MagicRules.GroupEntryCounters.
    [GeneratedRegex(@"\AAs long as (?<who>.+?) is in your graveyard, each (?<subtype>[A-Z][A-Za-z]+) creature you control enters the battlefield with an additional (?<kind>\+1/\+1|-1/-1) counter on it\.\z",
        RegexOptions.CultureInvariant)]
    private static partial Regex GraveyardGroupSentence();

    internal static (string Subtype, string Type, int Amount)? ReadGraveyardGroupEntry(string line, string name) =>
        GraveyardGroupSentence().Match(line.Trim()) is { Success: true } match
        && match.Groups["who"].Value == name
        && CreatureTypes.Canonical.ContainsKey(CreatureTypes.Normalize(match.Groups["subtype"].Value))
            ? (match.Groups["subtype"].Value,
                match.Groups["kind"].Value == "+1/+1" ? MagicCounters.PlusOnePlusOne : MagicCounters.MinusOneMinusOne, 1)
            : null;

    internal static bool IsGroupEntryLine(string line) =>
        ReadGroupEntry(line) is not null || GraveyardGroupSentence().IsMatch(line.Trim());

    internal static IReadOnlyList<(string Type, int Amount)> Of(CardDefinition definition) =>
        !definition.OracleText.Contains(" counter", StringComparison.Ordinal) && !definition.OracleText.Contains("Fading ", StringComparison.Ordinal)
            && !definition.OracleText.Contains("Vanishing ", StringComparison.Ordinal) && !definition.OracleText.Contains("Graft ", StringComparison.Ordinal)
            && !definition.OracleText.Contains("Modular ", StringComparison.Ordinal) ? []
            : definition.OracleText.Split('$').Select(line => Read(definition.Name, line)
                    ?? (FadingVanishing.Read(line) is { } keyword ? ((string Type, int Amount)?)(keyword.Kind, keyword.Amount) : null)
                    ?? (Graft.Amount(line) is { } graft ? ((string Type, int Amount)?)(MagicCounters.PlusOnePlusOne, graft) : null)
                    ?? (Modular.Amount(line) is { } modular ? ((string Type, int Amount)?)(MagicCounters.PlusOnePlusOne, modular) : null))
                .Where(entry => entry is not null).Select(entry => entry!.Value).ToArray();
}
