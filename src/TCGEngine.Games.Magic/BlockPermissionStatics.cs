// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using System.Collections.Concurrent;
using System.Text.RegularExpressions;
using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>
/// Static blocking exceptions: creatures that can block shadow/Dragons as though they had the keyword,
/// globally negated landwalk, and "Tapped creatures you control can block as though they were untapped."
/// Consulted when block legality is checked.
/// </summary>
internal static partial class BlockPermissionStatics
{
    private enum Kind { Shadow, ReachSubtype, TappedGroup, NegateLandwalk }

    private sealed record Rule(Kind Kind, string? Value);

    [GeneratedRegex(@"\A(?<who>.+) can block creatures with shadow as though (?:they didn't have shadow|(?<what>.+?) had shadow)\.\z", RegexOptions.CultureInvariant)]
    private static partial Regex ShadowLine();

    [GeneratedRegex(@"\A(?<who>.+) can block (?<subtype>[A-Z][A-Za-z]+s?) as though it had reach\.\z", RegexOptions.CultureInvariant)]
    private static partial Regex ReachLine();

    [GeneratedRegex(@"\ATapped creatures you control can block as though they were untapped\.\z", RegexOptions.CultureInvariant)]
    private static partial Regex TappedGroupLine();

    [GeneratedRegex(@"\ACreatures with (?<kw>plainswalk|islandwalk|swampwalk|mountainwalk|forestwalk) can be blocked as though they didn't have \k<kw>\.\z", RegexOptions.CultureInvariant)]
    private static partial Regex NegateLandwalkLine();

    private static readonly ConcurrentDictionary<string, Rule?> Cache = new(StringComparer.Ordinal);

    internal static bool IsLine(string name, string line) => Read(name, line) is not null;

    private static Rule? Read(string name, string line)
    {
        var text = PrintedEntities.Fold(line.Trim());
        if (!text.Contains("can block", StringComparison.Ordinal) && !text.Contains("can be blocked", StringComparison.Ordinal)) return null;
        return Cache.GetOrAdd(name + "|" + text, _ => Parse(PrintedEntities.Fold(name), text));
    }

    private static Rule? Parse(string name, string text)
    {
        if (ShadowLine().Match(text) is { Success: true } shadow)
        {
            var who = shadow.Groups["who"].Value;
            if (!IsSelf(who, name)) return null;
            if (shadow.Groups["what"].Success && !IsSelf(shadow.Groups["what"].Value, name)) return null;
            return new Rule(Kind.Shadow, null);
        }
        if (ReachLine().Match(text) is { Success: true } reach && IsSelf(reach.Groups["who"].Value, name))
        {
            var subtype = reach.Groups["subtype"].Value;
            subtype = subtype.EndsWith("ves", StringComparison.OrdinalIgnoreCase) ? subtype[..^3] + "f"
                : subtype.EndsWith("s", StringComparison.OrdinalIgnoreCase) ? subtype[..^1] : subtype;
            return new Rule(Kind.ReachSubtype, subtype);
        }
        if (TappedGroupLine().IsMatch(text))
            return new Rule(Kind.TappedGroup, null);
        if (NegateLandwalkLine().Match(text) is { Success: true } negate)
            return new Rule(Kind.NegateLandwalk, negate.Groups["kw"].Value);
        return null;
    }

    private static bool IsSelf(string who, string name) => who == name
        || who is "this creature" or "this permanent" or "this artifact" or "this land" or "this Vehicle"
        || name.Contains(',') && who == name[..name.IndexOf(',')];

    internal static bool AllowsShadowBlock(MatchState state, CardInstance blocker, CardInstance attacker)
    {
        if (!MagicRules.HasBlockingKeyword(state, attacker, MagicKeywords.Shadow)
            || MagicRules.HasBlockingKeyword(state, blocker, MagicKeywords.Shadow) || blocker.IsFaceDown)
            return false;
        var definition = state.Cards.GetDefinition(blocker.Id);
        return definition.OracleText.Split('$').Any(line => Read(definition.Name, line) is { Kind: Kind.Shadow });
    }

    internal static bool AllowsReachAgainst(MatchState state, CardInstance blocker, CardInstance attacker)
    {
        if (blocker.IsFaceDown) return false;
        var definition = state.Cards.GetDefinition(blocker.Id);
        var attackerDefinition = state.Cards.GetDefinition(attacker.Id);
        foreach (var line in definition.OracleText.Split('$'))
        {
            if (Read(definition.Name, line) is not { Kind: Kind.ReachSubtype, Value: { } subtype }) continue;
            if (attackerDefinition.Types.Any(type => type.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries)
                .Any(word => word.Equals(subtype, StringComparison.OrdinalIgnoreCase)))) return true;
        }
        return false;
    }

    internal static bool AllowsTappedBlocking(MatchState state, CardInstance blocker) =>
        state.Battlefields.Any(source => !source.IsFaceDown && source.Controller == blocker.Controller
            && state.Cards.GetDefinition(source.Id).OracleText.Split('$')
                .Any(line => Read(state.Cards.GetDefinition(source.Id).Name, line) is { Kind: Kind.TappedGroup }));

    internal static bool NegatesLandwalk(MatchState state, CardInstance attacker)
    {
        if (attacker.IsFaceDown) return false;
        foreach (var source in state.Battlefields)
        {
            if (source.IsFaceDown) continue;
            var definition = state.Cards.GetDefinition(source.Id);
            foreach (var line in definition.OracleText.Split('$'))
                if (Read(definition.Name, line) is { Kind: Kind.NegateLandwalk, Value: { } keyword } && MagicRules.HasBlockingKeyword(state, attacker, keyword))
                    return true;
        }
        return false;
    }
}
