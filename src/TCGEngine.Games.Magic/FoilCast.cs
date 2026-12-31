// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using System.Text.RegularExpressions;
using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>
/// "You may discard an Island card and another card rather than pay Foil's mana cost.": an
/// alternative casting cost announced with the foil choice - an Island card from hand and one
/// other card discarded instead of mana (the discards are paid by the ordinary casting-discard
/// path in MagicRules.PayCastingCardCosts).
/// </summary>
internal static partial class FoilCast
{
    internal const string Choice = "magic.foil";

    [GeneratedRegex(@"\AYou may discard an Island card and another card rather than pay (?<who>.+?)'s mana cost\.\z", RegexOptions.CultureInvariant)]
    private static partial Regex LineRegex();

    internal static bool Of(CardDefinition definition)
    {
        foreach (var field in definition.OracleText.Split('$'))
            if (LineRegex().Match(field.Trim()) is { Success: true } match && match.Groups["who"].Value == definition.Name)
                return true;
        return false;
    }

    internal static bool IsLine(string line, string name) =>
        LineRegex().Match(line.Trim()) is { Success: true } match && match.Groups["who"].Value == name;

    internal static bool IsChosen(IReadOnlyList<string>? choices) =>
        choices is not null && choices.Contains(Choice);

    /// <summary>Whether this hand card is the Island half of the foil cost.</summary>
    internal static bool IsIslandCard(MatchState state, PlayerId player, CardInstanceId id) =>
        state.Cards.TryGet(id) is { Zone.Kind: ZoneKind.Hand } card && card.Controller == player
        && state.Cards.GetDefinition(id).HasType("Island");

    /// <summary>Whether this hand card can be the other half (any other card from hand).</summary>
    internal static bool IsOtherCard(MatchState state, PlayerId player, CardInstanceId source, CardInstanceId island, CardInstanceId id) =>
        id != source && id != island
        && state.Cards.TryGet(id) is { Zone.Kind: ZoneKind.Hand } card && card.Controller == player;
}

public sealed partial class MagicRules
{
    private string? FoilError(MatchState state, PlayerId player, CardInstanceId source, IReadOnlyList<CardInstanceId> chosen)
    {
        if (!FoilCast.Of(state.Cards.GetDefinition(source))) return "This spell has no foil cost.";
        return chosen.Count == 2 && chosen.Distinct().Count() == chosen.Count
            && ((FoilCast.IsIslandCard(state, player, chosen[0]) && FoilCast.IsOtherCard(state, player, source, chosen[0], chosen[1]))
                || (FoilCast.IsIslandCard(state, player, chosen[1]) && FoilCast.IsOtherCard(state, player, source, chosen[1], chosen[0])))
            ? null : "Discard an Island card and another card from your hand instead of paying mana.";
    }
}
