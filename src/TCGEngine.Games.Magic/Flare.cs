// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using System.Text.RegularExpressions;
using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>
/// "You may sacrifice a nontoken blue creature rather than pay this spell's mana cost." (the Flare
/// cycle): an alternative casting cost announced with the flare choice - the sacrificed creature
/// as a chosen cost card instead of mana (MagicRules.PayCastingCardCosts sacrifices it when the
/// cost is paid).
/// </summary>
internal static partial class Flare
{
    internal const string Choice = "magic.flare";

    internal sealed record FlareCost(string ColorWord);

    [GeneratedRegex(@"\AYou may sacrifice a nontoken (?<color>white|blue|black|red|green) creature rather than pay this spell's mana cost\.\z", RegexOptions.CultureInvariant)]
    private static partial Regex LineRegex();

    internal static FlareCost? Of(CardDefinition definition)
    {
        foreach (var field in definition.OracleText.Split('$'))
            if (LineRegex().Match(field.Trim()) is { Success: true } match)
                return new FlareCost(match.Groups["color"].Value);
        return null;
    }

    internal static bool IsLine(string line) => LineRegex().IsMatch(line.Trim());

    internal static bool IsChosen(IReadOnlyList<string>? choices) =>
        choices is not null && choices.Contains(Choice);

    /// <summary>Whether this permanent can be sacrificed for the flare cost (a nontoken creature of the printed color you control).</summary>
    internal static bool IsEligible(MatchState state, PlayerId player, CardInstanceId id, FlareCost cost) =>
        state.Cards.TryGet(id) is { Zone.Kind: ZoneKind.Battlefield, IsToken: false } card && card.Controller == player
        && MagicRules.HasCurrentType(state, id, MagicCardTypes.Creature)
        && MagicRules.HasCurrentColor(state, id, cost.ColorWord);
}

public sealed partial class MagicRules
{
    private string? FlareError(MatchState state, PlayerId player, CardInstanceId source, IReadOnlyList<CardInstanceId> chosen)
    {
        var definition = state.Cards.GetDefinition(source);
        if (Flare.Of(definition) is not { } flare) return "This spell has no flare cost.";
        return chosen.Count == 1 && chosen[0] != source && Flare.IsEligible(state, player, chosen[0], flare)
            ? null : $"Sacrifice a nontoken {flare.ColorWord} creature you control instead of paying mana.";
    }
}
