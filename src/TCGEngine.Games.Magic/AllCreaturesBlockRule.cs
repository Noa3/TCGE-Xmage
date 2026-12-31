// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using System.Text.RegularExpressions;
using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>
/// "Tromokratis can't be blocked unless all creatures defending player controls block it." (CR 509.1b): a block of this creature
/// is legal only when every creature its defending player controls blocks it, tapped ones included, so a defending player with a
/// tapped or otherwise unable creature cannot block it at all. MagicRules.MinimumBlockers turns the rule into the number of
/// creatures that player controls, so the block offers, the declaration's validation and the required-block planner all use it.
/// </summary>
internal static partial class AllCreaturesBlockRule
{
    [GeneratedRegex(@"\A(?<who>.+?) can't be blocked unless all creatures defending player controls block it\.(?: \(If any creature that player controls doesn't block this creature, it can't be blocked\.\))?\z", RegexOptions.CultureInvariant)]
    private static partial Regex Line();

    internal static bool IsLine(string line, string name) => Line().Match(line.Trim()) is { Success: true } match
        && (match.Groups["who"].Value == name || match.Groups["who"].Value is "This creature" or "~"
            || name.Contains(',') && match.Groups["who"].Value == name[..name.IndexOf(',')]);

    internal static bool Has(CardDefinition definition) => definition.OracleText.Contains("can't be blocked unless all creatures", StringComparison.Ordinal)
        && definition.OracleText.Split('$').Any(line => IsLine(line, definition.Name));

    /// <summary>How many creatures must block this attacker, or null when it does not print the rule or no combat names its defender.</summary>
    internal static int? Required(MatchState state, CardInstance attacker)
    {
        if (attacker.IsFaceDown || !MagicRules.HasPrintedAbilities(attacker) || !Has(state.Cards.GetDefinition(attacker.Id))
            || state.PhaseContext is not MagicCombatContext combat) return null;
        var defender = combat.DefenderOf(attacker.Id);
        return Math.Max(1, state.Battlefields.Count(card => card.Controller == defender && MagicRules.HasCurrentType(state, card.Id, MagicCardTypes.Creature)));
    }
}
