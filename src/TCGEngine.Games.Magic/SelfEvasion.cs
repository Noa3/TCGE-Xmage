// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using System.Globalization;
using System.Text.RegularExpressions;
using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>
/// A creature's own blocking restriction (CR 509.1b): "~ can't be blocked by Walls.", "~ can't be blocked by creatures with
/// power 2 or less.", "~ can't be blocked except by creatures with flying or reach.", "~ can't be blocked except by black
/// creatures.", "~ can't be blocked except by two or more creatures." and the like. MagicRules.EvasionBlockRestriction applies
/// the per-blocker part; MagicRules.ValidateBlock applies "two or more".
/// </summary>
internal static partial class SelfEvasion
{
    [GeneratedRegex(@"\A(?<who>.+?) can't be blocked(?: (?<except>except )?by (?<filter>.+?))?\.\z", RegexOptions.CultureInvariant)]
    private static partial Regex Sentence();

    [GeneratedRegex(@"\Acreatures with power (?<n>\d+) or (?<cmp>greater|less)\z", RegexOptions.CultureInvariant)]
    private static partial Regex PowerFilter();

    private static readonly string[] Colors = ["white", "blue", "black", "red", "green"];

    private static readonly string[] Keywords =
        [MagicKeywords.Flying, MagicKeywords.Reach, MagicKeywords.Defender, MagicKeywords.Horsemanship, MagicKeywords.Shadow,
         MagicKeywords.Haste, MagicKeywords.FirstStrike, MagicKeywords.Trample, MagicKeywords.Vigilance];

    /// <summary>The restriction: which blockers it allows, or that it needs two or more blockers.</summary>
    internal sealed record Restriction(Func<MatchState, CardInstance, bool>? Allows, bool TwoOrMore, string Text)
    {
        /// <summary>"except by N or more creatures": how many blockers it needs (with <see cref="TwoOrMore"/>).</summary>
        public int MinBlockers { get; init; } = 2;

        /// <summary>A blocker test that compares with the attacker itself (state, attacker, blocker).</summary>
        public Func<MatchState, CardInstance, CardInstance, bool>? AllowsAgainst { get; init; }
    }

    [GeneratedRegex(@"\ACreatures with power less than (?<who>.+?)'s power can't block (?:it|him|her)\.\z", RegexOptions.CultureInvariant)]
    private static partial Regex LesserPower();

    // "Creatures with power less than Champion of Lambholt's power can't block creatures you control."
    [GeneratedRegex(@"\ACreatures with power less than (?<who>.+?)'s power can't block creatures you control\.\z", RegexOptions.CultureInvariant)]
    private static partial Regex LesserPowerTeam();

    internal static bool IsTeamLine(string name, string line) =>
        LesserPowerTeam().Match(line.Trim()) is { Success: true } team && IsSelf(team.Groups["who"].Value, name);

    /// <summary>Whether a team lesser-power restriction (Champion of Lambholt) stops this blocker from blocking this attacker.</summary>
    internal static bool TeamRestrictionApplies(MatchState state, CardInstance attacker, CardInstance blocker) =>
        state.Battlefields.Any(champion => champion.Controller == attacker.Controller && !champion.IsFaceDown
            && state.Cards.GetDefinition(champion.Id) is { } definition
            && definition.OracleText.Split('$').Any(line => IsTeamLine(definition.Name, line))
            && MagicRules.PowerOf(state, blocker) < MagicRules.PowerOf(state, champion));

    private static bool IsSelf(string who, string name) =>
        who == name || who == "This creature" || name.Contains(',') && who == name[..name.IndexOf(',')];

    internal static Restriction? Read(string name, string line)
    {
        var trimmed = line.Trim();
        // Ability words may prefix the rule text (e.g. "Multi-threat Eliminator -- Hexmark Destroyer can't be blocked...").
        var dash = trimmed.IndexOf(" -- ", StringComparison.Ordinal);
        if (dash >= 0)
        {
            var after = trimmed[(dash + 4)..].Trim();
            if (Read(name, after) is { } prefixed) return prefixed;
        }
        // "Creatures with power less than ~'s power can't block it." (CR 509.1b): compared with the attacker as blockers are declared.
        if (LesserPower().Match(trimmed) is { Success: true } lesser && IsSelf(lesser.Groups["who"].Value, name))
            return new(null, false, trimmed)
            {
                AllowsAgainst = (state, attacker, blocker) => MagicRules.PowerOf(state, blocker) >= MagicRules.PowerOf(state, attacker),
            };
        if (Sentence().Match(trimmed) is not { Success: true } match || !IsSelf(match.Groups["who"].Value, name)) return null;
        var text = line.Trim();
        // Plain "~ can't be blocked." is PrintedRestrictions.CannotBeBlocked's.
        if (!match.Groups["filter"].Success) return null;
        var filter = match.Groups["filter"].Value;
        var except = match.Groups["except"].Success;
        if (except && filter.EndsWith(" or more creatures", StringComparison.Ordinal))
        {
            var n = filter[..^" or more creatures".Length] switch
            {
                "two" => 2,
                "three" => 3,
                "four" => 4,
                "five" => 5,
                "six" => 6,
                "seven" => 7,
                "eight" => 8,
                _ => 0
            };
            if (n >= 2) return new(null, true, text) { MinBlockers = n };
        }
        if (Filter(filter) is not { } blockers) return null;
        return except ? new((state, blocker) => blockers(state, blocker), false, text)
            : new((state, blocker) => !blockers(state, blocker), false, text);
    }

    internal static IReadOnlyList<Restriction> Of(CardDefinition definition) =>
        !definition.OracleText.Contains("can't be blocked ", StringComparison.Ordinal)
            && !definition.OracleText.Contains("power can't block", StringComparison.Ordinal) ? []
            : definition.OracleText.Split('$').Select(line => Read(definition.Name, line)).OfType<Restriction>().ToArray();

    /// <summary>A blocker description: "Walls", "creatures with flying or reach", "black and/or red creatures", ...</summary>
    private static Func<MatchState, CardInstance, bool>? Filter(string text)
    {
        if (PowerFilter().Match(text) is { Success: true } power)
        {
            var n = int.Parse(power.Groups["n"].Value, CultureInfo.InvariantCulture);
            return power.Groups["cmp"].Value == "greater"
                ? (state, blocker) => MagicRules.PowerOf(state, blocker) >= n
                : (state, blocker) => MagicRules.PowerOf(state, blocker) <= n;
        }
        if (text == "creature tokens") return (_, blocker) => blocker.IsToken;
        if (text.StartsWith("creatures with ", StringComparison.Ordinal) || text.StartsWith("creature with ", StringComparison.Ordinal))
        {
            var prefix = text.StartsWith("creatures with ", StringComparison.Ordinal) ? "creatures with " : "creature with ";
            var words = text[prefix.Length..].Split(" or ");
            if (!words.All(Keywords.Contains)) return null;
            return (state, blocker) => words.Any(keyword => MagicRules.HasBlockingKeyword(state, blocker, keyword));
        }
        // "Walls and/or creatures with flying", "artifact creatures and/or red creatures", "black and/or red creatures".
        if (text.Contains(" and/or ", StringComparison.Ordinal))
        {
            var parts = text.Split(" and/or ");
            // "black and/or red creatures": the noun belongs to every part.
            if (parts.Length == 2 && Colors.Contains(parts[0]) && parts[1].EndsWith(" creatures", StringComparison.Ordinal))
                parts[0] += " creatures";
            var filters = parts.Select(Filter).ToArray();
            if (filters.Any(f => f is null)) return null;
            return (state, blocker) => filters.Any(f => f!(state, blocker));
        }
        if (text.EndsWith(" creatures", StringComparison.Ordinal))
        {
            var adjective = text[..^" creatures".Length];
            if (Colors.Contains(adjective)) return (state, blocker) => MagicRules.HasCurrentColor(state, blocker.Id, adjective);
            if (adjective == "artifact") return (state, blocker) => MagicRules.HasCurrentType(state, blocker.Id, MagicCardTypes.Artifact);
            return null;
        }
        // A plural creature type: "Walls", "Humans", "Saprolings", "Dinosaurs".
        if (text.Length > 2 && char.IsUpper(text[0]) && text.EndsWith('s') && !text.Contains(' '))
        {
            var subtype = text[..^1];
            return (state, blocker) => MagicRules.HasCurrentSubtype(state, blocker.Id, subtype);
        }
        return null;
    }
}
