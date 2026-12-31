// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using System.Collections.Concurrent;
using System.Globalization;
using System.Text.RegularExpressions;
using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>
/// Attack restrictions that depend on the whole declared attack set: "~ can't attack unless a creature
/// with greater power also attacks", "at least two other creatures attack", "a black or green creature
/// also attacks". Checked after all attackers are collected in ValidateAttack.
/// </summary>
internal static partial class AttackSetConditionStatics
{
    internal sealed record Gate(Func<MatchState, CardInstance, IReadOnlySet<CardInstanceId>, bool> Allows, string Printed);

    [GeneratedRegex(@"\A(?<who>.+) can't attack unless (?<cond>.+)\.\z", RegexOptions.CultureInvariant)]
    private static partial Regex Sentence();

    [GeneratedRegex(@"\Aat least (?<n>one|two|three|four|\d+) other creatures? attacks?\z", RegexOptions.CultureInvariant)]
    private static partial Regex OthersAttack();

    [GeneratedRegex(@"\A(?:a )?(?<colors>white|blue|black|red|green)(?: or (?<colors2>white|blue|black|red|green))? creature also attacks\z", RegexOptions.CultureInvariant)]
    private static partial Regex ColorAlsoAttacks();

    private static readonly ConcurrentDictionary<string, Gate?> Cache = new(StringComparer.Ordinal);

    internal static bool IsLine(string name, string line) => Read(name, line) is not null;

    internal static Gate? Of(CardDefinition definition) =>
        definition.HasType(MagicCardTypes.Creature)
            ? definition.OracleText.Split('$').Select(line => Read(definition.Name, line)).FirstOrDefault(gate => gate is not null)
            : null;

    private static Gate? Read(string name, string line)
    {
        var text = line.Trim();
        if (!text.Contains("can't attack unless", StringComparison.Ordinal)) return null;
        return Cache.GetOrAdd(name + "|" + text, _ => Parse(name, text));
    }

    private static Gate? Parse(string name, string text)
    {
        if (Sentence().Match(text) is not { Success: true } match) return null;
        var who = match.Groups["who"].Value;
        if (who != name && who != "this creature" && who != "This creature"
            && !(name.Contains(',') && who == name[..name.IndexOf(',')])) return null;
        var cond = match.Groups["cond"].Value;
        if (cond == "a creature with greater power also attacks")
            return new Gate((state, card, attackers) => attackers.Any(id => id != card.Id
                && state.Cards.TryGet(id) is { Zone.Kind: ZoneKind.Battlefield } other
                && MagicRules.PowerOf(state, other) > MagicRules.PowerOf(state, card)), text);
        if (OthersAttack().Match(cond) is { Success: true } others)
        {
            var n = CountWord(others.Groups["n"].Value);
            return n is null ? null : new Gate((_, card, attackers) => attackers.Count(id => id != card.Id) >= n.Value, text);
        }
        if (ColorAlsoAttacks().Match(cond) is { Success: true } color)
        {
            var colors = new[] { color.Groups["colors"].Value, color.Groups["colors2"].Value }
                .Where(c => c.Length > 0).ToArray();
            return new Gate((state, card, attackers) => attackers.Any(id => id != card.Id
                && state.Cards.TryGet(id) is { Zone.Kind: ZoneKind.Battlefield }
                && colors.Any(c => MagicRules.HasCurrentColor(state, id, c))), text);
        }
        return null;
    }

    private static int? CountWord(string word) => word switch
    {
        "one" => 1, "two" => 2, "three" => 3, "four" => 4,
        _ => int.TryParse(word, NumberStyles.None, CultureInfo.InvariantCulture, out var n) && n > 0 ? n : null,
    };
}
