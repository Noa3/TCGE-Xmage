// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>
/// Global static: "Creatures named Rock Lobster/Scissors Lizard/Paper Tiger can't attack or block."
/// (Paper Tiger / Rock Lobster / Scissors Lizard).
/// </summary>
internal static class NamedCreatureCombatBanStatics
{
    private static readonly (string SourceName, string ForbiddenName, string Line)[] Entries =
    [
        ("Paper Tiger", "Rock Lobster", "Creatures named Rock Lobster can't attack or block."),
        ("Rock Lobster", "Scissors Lizard", "Creatures named Scissors Lizard can't attack or block."),
        ("Scissors Lizard", "Paper Tiger", "Creatures named Paper Tiger can't attack or block."),
    ];

    internal static bool IsLine(string line)
    {
        var t = line.Trim();
        foreach (var e in Entries)
            if (t.Equals(e.Line, StringComparison.Ordinal)) return true;
        return false;
    }

    internal static bool IsSource(CardDefinition definition)
    {
        var oracle = definition.OracleText;
        foreach (var e in Entries)
            if (oracle.Contains(e.Line, StringComparison.Ordinal)) return true;
        return false;
    }

    internal static bool Forbids(MatchState state, CardInstance creature)
    {
        if (creature.IsFaceDown) return false;
        var name = state.Cards.GetDefinition(creature.Id).Name;
        string? forbidden = null;
        foreach (var e in Entries)
        {
            if (name.Equals(e.ForbiddenName, StringComparison.Ordinal)) { forbidden = e.ForbiddenName; break; }
        }
        if (forbidden is null) return false;
        foreach (var e in Entries)
        {
            if (!e.ForbiddenName.Equals(forbidden, StringComparison.Ordinal)) continue;
            if (state.Battlefields.Any(source => !source.IsFaceDown
                && MagicRules.HasPrintedAbilities(source)
                && state.Cards.GetDefinition(source.Id).Name.Equals(e.SourceName, StringComparison.Ordinal)
                && IsSource(state.Cards.GetDefinition(source.Id))))
                return true;
        }
        return false;
    }
}
