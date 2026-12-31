// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using System.Globalization;
using System.Text.RegularExpressions;
using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>
/// Two one-line spell discounts read from the definition where generic spell costs are adjusted
/// (MagicRules.SpellGenericAdjustment / StandingCostReductionOf):
/// "Spells you cast from anywhere other than your hand cost {2} less to cast." (Advanced
/// Reconstruction level 3; the spell's origin zone decides) and "The first artifact spell you cast
/// each turn costs {1} less to cast." (Artificer Class; the per-player artifact cast count decides).
/// Both hold only at their printed Class band.
/// </summary>
internal static partial class OriginSpellDiscounts
{
    // "Spells you cast from your graveyard cost {1} less to cast." (Gravebreaker Lamia) counts only graveyard casts.
    [GeneratedRegex(@"\ASpells you cast from (?:anywhere other than your hand|(?<graveyard>your graveyard)) cost \{(?<n>\d{1,2})\} less to cast\.\z", RegexOptions.CultureInvariant)]
    private static partial Regex NonHandLine();

    [GeneratedRegex(@"\AThe first artifact spell you cast each turn costs \{(?<n>\d{1,2})\} less to cast\.\z", RegexOptions.CultureInvariant)]
    private static partial Regex FirstArtifactLine();

    [GeneratedRegex(@"\AThe second spell you cast each turn costs \{(?<n>\d{1,2})\} less to cast\.\z", RegexOptions.CultureInvariant)]
    private static partial Regex SecondSpellLine();

    internal static bool IsNonHandLine(string line) => NonHandLine().IsMatch(line.Trim());

    internal static bool IsFirstArtifactLine(string line) => FirstArtifactLine().IsMatch(line.Trim());

    internal static bool IsSecondSpellLine(string line) => SecondSpellLine().IsMatch(line.Trim());

    /// <summary>Generic mana off this cast because its origin is not its owner's hand.</summary>
    internal static int NonHandFor(MatchState state, CardInstance card, PlayerId payer)
    {
        if (card.Zone.Kind == ZoneKind.Hand) return 0;
        var total = 0;
        foreach (var permanent in state.Battlefields)
        {
            if (permanent.IsFaceDown || permanent.Controller != payer) continue;
            var definition = state.Cards.GetDefinition(permanent.Id);
            foreach (var line in definition.OracleText.Split('$'))
                if (NonHandLine().Match(line.Trim()) is { Success: true } match
                    && (!match.Groups["graveyard"].Success || card.Zone == ZoneId.Of(ZoneKind.Graveyard, payer))
                    && permanent.CounterTotal(LevelUp.Counter) >= ClassEnchantment.RequiredCounters(definition, line.Trim())
                    && int.TryParse(match.Groups["n"].Value, NumberStyles.None, CultureInfo.InvariantCulture, out var amount))
                    total += amount;
        }
        return total;
    }

    /// <summary>Generic mana off this cast because it is the player's second spell this turn (Monk Class).</summary>
    internal static int SecondSpellFor(MatchState state, PlayerId payer)
    {
        if (SpellCastCounts.OfPlayer(state, payer, noncreature: false, state.TurnNumber) != 1) return 0;
        var total = 0;
        foreach (var permanent in state.Battlefields)
        {
            if (permanent.IsFaceDown || permanent.Controller != payer) continue;
            var definition = state.Cards.GetDefinition(permanent.Id);
            foreach (var line in definition.OracleText.Split('$'))
                if (SecondSpellLine().Match(line.Trim()) is { Success: true } match
                    && permanent.CounterTotal(LevelUp.Counter) >= ClassEnchantment.RequiredCounters(definition, line.Trim())
                    && int.TryParse(match.Groups["n"].Value, NumberStyles.None, CultureInfo.InvariantCulture, out var amount))
                    total += amount;
        }
        return total;
    }

    /// <summary>Generic mana off this cast because it is the player's first artifact spell this turn.</summary>
    internal static int FirstArtifactFor(MatchState state, CardDefinition definition, PlayerId payer)
    {
        if (!definition.HasType(MagicCardTypes.Artifact)) return 0;
        if (SpellCastCounts.ArtifactOfPlayer(state, payer, state.TurnNumber) > 0) return 0;
        var total = 0;
        foreach (var permanent in state.Battlefields)
        {
            if (permanent.IsFaceDown || permanent.Controller != payer) continue;
            var source = state.Cards.GetDefinition(permanent.Id);
            foreach (var line in source.OracleText.Split('$'))
                if (FirstArtifactLine().Match(line.Trim()) is { Success: true } match
                    && permanent.CounterTotal(LevelUp.Counter) >= ClassEnchantment.RequiredCounters(source, line.Trim())
                    && int.TryParse(match.Groups["n"].Value, NumberStyles.None, CultureInfo.InvariantCulture, out var amount))
                    total += amount;
        }
        return total;
    }
}
