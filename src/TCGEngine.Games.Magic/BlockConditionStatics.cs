// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using System.Collections.Concurrent;
using System.Globalization;
using System.Text.RegularExpressions;
using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>
/// "~ can't block unless &lt;condition&gt;." statics checked when blockers are declared (CR 509.1c):
/// creature-subtype control, land/creature counts against the attacking player, and hand size.
/// </summary>
internal static partial class BlockConditionStatics
{
    internal sealed record Gate(Func<MatchState, CardInstance, CardInstance, bool> Allows, string Printed);

    [GeneratedRegex(@"\A(?<who>.+) can't block unless (?<cond>.+)\.\z", RegexOptions.CultureInvariant)]
    private static partial Regex Sentence();

    [GeneratedRegex(@"\Ayou control (?:(?<another>another )|an? )?(?<what>[A-Z][A-Za-z]+(?: or [A-Z][A-Za-z]+)?)\z", RegexOptions.CultureInvariant)]
    private static partial Regex AnotherSubtype();

    internal sealed record SetGate(Func<MatchState, CardInstance, IReadOnlyList<BlockAssignment>, bool> Allows, string Printed);

    [GeneratedRegex(@"\Aat least (?<n>one|two|three|four|\d+) other creatures? blocks?\z", RegexOptions.CultureInvariant)]
    private static partial Regex OthersBlock();

    [GeneratedRegex(@"\A(?:a )?(?<colors>white|blue|black|red|green)(?: or (?<colors2>white|blue|black|red|green))? creature also blocks\z", RegexOptions.CultureInvariant)]
    private static partial Regex ColorAlsoBlocks();

    private static readonly ConcurrentDictionary<string, SetGate?> SetCache = new(StringComparer.Ordinal);

    internal static SetGate? SetOf(CardDefinition definition) =>
        definition.HasType(MagicCardTypes.Creature)
            ? definition.OracleText.Split('$').Select(line => ReadSet(definition.Name, line)).FirstOrDefault(gate => gate is not null)
            : null;

    internal static bool Has(CardDefinition definition) => Of(definition) is not null || SetOf(definition) is not null;

    private static SetGate? ReadSet(string name, string line)
    {
        var text = line.Trim();
        if (!text.Contains("can't block unless", StringComparison.Ordinal)) return null;
        return SetCache.GetOrAdd(name + "|" + text, _ => ParseSet(name, text));
    }

    private static SetGate? ParseSet(string name, string text)
    {
        if (Sentence().Match(text) is not { Success: true } match) return null;
        var who = match.Groups["who"].Value;
        if (who != name && who != "this creature" && who != "This creature"
            && !(name.Contains(',') && who == name[..name.IndexOf(',')])) return null;
        var cond = match.Groups["cond"].Value;
        if (cond == "a creature with greater power also blocks")
            return new SetGate((state, card, assignments) => assignments.Any(pair => pair.Blocker != card.Id
                && state.Cards.TryGet(pair.Blocker) is { Zone.Kind: ZoneKind.Battlefield } other
                && MagicRules.PowerOf(state, other) > MagicRules.PowerOf(state, card)), text);
        if (OthersBlock().Match(cond) is { Success: true } others && CountWord(others.Groups["n"].Value) is { } n)
            return new SetGate((_, card, assignments) => assignments.Select(pair => pair.Blocker).Distinct().Count(id => id != card.Id) >= n, text);
        if (ColorAlsoBlocks().Match(cond) is { Success: true } color)
        {
            var colors = new[] { color.Groups["colors"].Value, color.Groups["colors2"].Value }
                .Where(c => c.Length > 0).ToArray();
            return new SetGate((state, card, assignments) => assignments.Any(pair => pair.Blocker != card.Id
                && state.Cards.TryGet(pair.Blocker) is { Zone.Kind: ZoneKind.Battlefield }
                && colors.Any(c => MagicRules.HasCurrentColor(state, pair.Blocker, c))), text);
        }
        return null;
    }

    [GeneratedRegex(@"\Ayou have (?<n>one|two|three|four|five|six|seven|eight|nine|ten|\d+) or more cards in hand\z", RegexOptions.CultureInvariant)]
    private static partial Regex HandAtLeast();

    private static readonly ConcurrentDictionary<string, Gate?> Cache = new(StringComparer.Ordinal);

    internal static bool IsLine(string name, string line) => Read(name, line) is not null || ReadSet(name, line) is not null;

    internal static Gate? Of(CardDefinition definition) =>
        definition.HasType(MagicCardTypes.Creature)
            ? definition.OracleText.Split('$').Select(line => Read(definition.Name, line)).FirstOrDefault(gate => gate is not null)
            : null;

    private static Gate? Read(string name, string line)
    {
        var text = line.Trim();
        if (CityBlessingRestriction.Is(text)) text = CityBlessingRestriction.Half(text, "block");
        if (!text.Contains("can't block unless", StringComparison.Ordinal)) return null;
        return Cache.GetOrAdd(name + "|" + text, _ => Parse(name, text));
    }

    private static Gate? Parse(string name, string text)
    {
        if (Sentence().Match(text) is not { Success: true } match) return null;
        var who = match.Groups["who"].Value;
        if (who != name && who != "this creature" && who != "This creature"
            && !(name.Contains(',') && who == name[..name.IndexOf(',')])) return null;
        var cond = match.Groups["cond"].Value;
        Func<MatchState, CardInstance, CardInstance, bool>? allows = cond switch
        {
            "you control more lands than attacking player" => (state, card, attacker) =>
                MagicRules.CountCurrentLands(state, card.Controller, null) > MagicRules.CountCurrentLands(state, attacker.Controller, null),
            "you control more creatures than attacking player" => (state, card, attacker) =>
                CountControlled(state, card.Controller, MagicCardTypes.Creature) > CountControlled(state, attacker.Controller, MagicCardTypes.Creature),
            "you have the city's blessing" => (state, card, _) => CityBlessing.Has(state, card.Controller),
            _ => ReadStructured(cond),
        };
        return allows is null ? null : new Gate(allows, text);
    }

    private static Func<MatchState, CardInstance, CardInstance, bool>? ReadStructured(string cond)
    {
        if (AnotherSubtype().Match(cond) is { Success: true } another)
        {
            var subtypes = another.Groups["what"].Value.Split(" or ", StringSplitOptions.TrimEntries);
            var excludeSelf = another.Groups["another"].Success;
            return (state, card, _) => state.Battlefields.Any(permanent => permanent.Controller == card.Controller
                && (!excludeSelf || permanent.Id != card.Id) && !permanent.IsFaceDown
                && subtypes.Any(subtype => MagicRules.HasCurrentSubtype(state, permanent.Id, subtype)));
        }
        if (HandAtLeast().Match(cond) is { Success: true } hand && CountWord(hand.Groups["n"].Value) is { } required)
            return (state, card, _) => state.Zone(ZoneId.Of(ZoneKind.Hand, card.Controller)).Order.Count >= required;
        return null;
    }

    private static int CountControlled(MatchState state, PlayerId player, string type) =>
        state.Battlefields.Count(permanent => permanent.Controller == player && !permanent.IsFaceDown
            && MagicRules.HasCurrentType(state, permanent.Id, type));

    private static int? CountWord(string word) => word switch
    {
        "one" => 1, "two" => 2, "three" => 3, "four" => 4, "five" => 5, "six" => 6, "seven" => 7,
        "eight" => 8, "nine" => 9, "ten" => 10,
        _ => int.TryParse(word, NumberStyles.None, CultureInfo.InvariantCulture, out var n) && n > 0 ? n : null,
    };
}
