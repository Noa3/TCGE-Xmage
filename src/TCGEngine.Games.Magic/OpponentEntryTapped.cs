// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using System.Text.RegularExpressions;
using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>
/// "Creatures your opponents control enter tapped." / "Artifacts, creatures, and lands your opponents control enter the
/// battlefield tapped." (CR 614.1d, 614.12): a permanent of a listed kind entering under the control of an opponent of a
/// face-up permanent printing the line enters tapped (MagicRules.ShouldEnterTapped).
/// </summary>
internal static partial class OpponentEntryTapped
{
    [GeneratedRegex(@"\A(?<kinds>[A-Za-z, ]+?) (?:your opponents control|played by your opponents) enter(?: the battlefield)? tapped\.\z", RegexOptions.CultureInvariant)]
    private static partial Regex Line();

    private static readonly IReadOnlyDictionary<string, string> Kinds = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
    {
        ["creatures"] = MagicCardTypes.Creature, ["artifacts"] = MagicCardTypes.Artifact, ["lands"] = MagicCardTypes.Land,
        ["enchantments"] = MagicCardTypes.Enchantment, ["permanents"] = "",
    };

    /// <summary>The card types the line names (empty string: any permanent), or null.</summary>
    internal static IReadOnlyList<string>? Read(string line)
    {
        if (Line().Match(line.Trim()) is not { Success: true } match) return null;
        var words = match.Groups["kinds"].Value.Replace(", and ", ", ", StringComparison.Ordinal).Replace(" and ", ", ", StringComparison.Ordinal)
            .Split(", ", StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        var kinds = new List<string>();
        foreach (var word in words)
        {
            if (!Kinds.TryGetValue(word, out var kind)) return null;
            kinds.Add(kind);
        }
        return kinds.Count == 0 ? null : kinds;
    }

    internal static bool Applies(MatchState state, CardInstance entering)
    {
        var definition = state.Cards.GetDefinition(entering.Id);
        foreach (var permanent in state.Battlefields)
        {
            if (permanent.IsFaceDown || permanent.Id == entering.Id || permanent.Controller == entering.Controller) continue;
            var text = state.Cards.GetDefinition(permanent.Id).OracleText;
            if (!text.Contains(" tapped", StringComparison.Ordinal) || !text.Contains("opponents", StringComparison.Ordinal)) continue;
            foreach (var line in text.Split('$'))
                if (Read(line) is { } kinds && kinds.Any(kind => kind.Length == 0 || definition.HasType(kind)))
                    return true;
        }
        return false;
    }
}
