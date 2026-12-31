// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using System.Globalization;
using System.Text.RegularExpressions;
using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>
/// Level up {cost} (CR 702.87) and leveler bands (CR 711): "{cost}: Put a level counter on this. Level up only as a sorcery." and
/// "LEVEL N1-N2 / P/T / abilities" meaning "As long as this creature has at least N1 and no more than N2 level counters on it, it has
/// base power and toughness P/T and has the abilities." The activation is read as its rules text; the band's base power and
/// toughness apply in MagicRules.BaseCreatureStat (layer 7b) and its keyword and static lines are conditioned StaticCreatureGrants
/// programs. Bands with other lines are not admitted.
/// </summary>
internal static partial class LevelUp
{
    internal const string Counter = "level";

    [GeneratedRegex(@"\ALevel up (?<cost>(?:\{(?:\d{1,2}|[WUBRGC])\})+)(?:\s*(?:<i>)?\([^()]*\)(?:</i>)?)?\z", RegexOptions.CultureInvariant)]
    private static partial Regex Line();

    [GeneratedRegex(@"\ALEVEL (?<min>\d{1,2})(?:-(?<max>\d{1,2})|\+)\z", RegexOptions.CultureInvariant)]
    private static partial Regex BandHead();

    [GeneratedRegex(@"\A(?<p>\d{1,2})/(?<t>\d{1,2})\z", RegexOptions.CultureInvariant)]
    private static partial Regex Stats();

    internal sealed record Band(int Min, int? Max, int Power, int Toughness, IReadOnlyList<string> Lines)
    {
        internal bool Holds(int level) => level >= Min && (Max is null || level <= Max);
    }

    internal sealed record Leveler(string Cost, IReadOnlyList<Band> Bands, IReadOnlySet<string> BandLines);

    private static readonly System.Collections.Concurrent.ConcurrentDictionary<string, Leveler?> Cache = new(StringComparer.Ordinal);

    internal static string? CostOf(string line) => Line().Match(line.Trim()) is { Success: true } match ? match.Groups["cost"].Value : null;

    /// <summary>The level up cost and the bands of a leveler's text, or null.</summary>
    internal static Leveler? Of(string oracleText) => !oracleText.Contains("LEVEL ", StringComparison.Ordinal) ? null
        : Cache.GetOrAdd(oracleText, text =>
        {
            var fields = text.Split('$').Select(field => field.Trim()).ToArray();
            var cost = fields.Select(CostOf).FirstOrDefault(found => found is not null);
            if (cost is null) return null;
            var bands = new List<Band>();
            var bandLines = new HashSet<string>(StringComparer.Ordinal);
            for (var i = 0; i < fields.Length; i++)
            {
                if (BandHead().Match(fields[i]) is not { Success: true } head) continue;
                if (i + 1 >= fields.Length || Stats().Match(fields[i + 1]) is not { Success: true } stats) return null;
                var lines = new List<string>();
                var j = i + 2;
                for (; j < fields.Length && !BandHead().IsMatch(fields[j]); j++)
                    if (fields[j].Length > 0) lines.Add(fields[j]);
                bands.Add(new Band(int.Parse(head.Groups["min"].Value, CultureInfo.InvariantCulture),
                    head.Groups["max"].Success ? int.Parse(head.Groups["max"].Value, CultureInfo.InvariantCulture) : null,
                    int.Parse(stats.Groups["p"].Value, CultureInfo.InvariantCulture), int.Parse(stats.Groups["t"].Value, CultureInfo.InvariantCulture), lines));
                bandLines.Add(fields[i]);
                bandLines.Add(fields[i + 1]);
                foreach (var line in lines) bandLines.Add(line);
                i = j - 1;
            }
            return bands.Count == 0 ? null : new Leveler(cost, bands, bandLines);
        });

    /// <summary>The band a permanent's level counters put it in, or null.</summary>
    internal static Band? Current(CardDefinition definition, CardInstance card) =>
        Of(definition.OracleText) is { } leveler ? leveler.Bands.LastOrDefault(band => band.Holds(card.CounterTotal(Counter))) : null;

    private static readonly HashSet<string> Keywords = new(StringComparer.OrdinalIgnoreCase)
    {
        "flying", "first strike", "double strike", "vigilance", "trample", "lifelink", "deathtouch", "shroud", "hexproof", "haste",
        "reach", "indestructible", "menace", "defender",
    };

    /// <summary>A band line given as a keyword list ("Flying, vigilance").</summary>
    internal static IReadOnlyList<string>? KeywordList(string line) =>
        line.Split(',', StringSplitOptions.TrimEntries) is var words && words.All(Keywords.Contains)
            ? words.Select(word => word.ToLowerInvariant()).ToArray() : null;
}

/// <summary>A leveler band's activated ability: activatable only while the source's level counters are in the band.</summary>
internal sealed class LevelBandCondition(int min, int? max) : ICondition
{
    internal int Min { get; } = min;
    internal int? Max { get; } = max;
    public bool IsMet(EffectContext context) =>
        context.State.Cards.TryGet(context.Resolution.Source) is { } source && source.CounterTotal(LevelUp.Counter) is var level
        && level >= Min && (Max is null || level <= Max);
    public string Describe() => Max is null ? $"it has {Min} or more level counters" : $"it has {Min} to {Max} level counters";
}

public sealed partial class MagicRules
{
    // CR 711.2b: a leveler's band sets its base power and toughness on the battlefield.
    private static (int Power, int Toughness)? LevelBandStats(CardInstance card, CardDefinition definition) =>
        card.Zone.Kind == ZoneKind.Battlefield && LevelUp.Current(definition, card) is { } band ? (band.Power, band.Toughness) : null;
}
