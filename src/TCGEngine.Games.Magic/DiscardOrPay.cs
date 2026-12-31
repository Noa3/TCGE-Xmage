// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using System.Globalization;
using System.Text.RegularExpressions;
using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>
/// "As an additional cost to cast this spell, discard a card or pay 3 life." / "... or pay {5}."
/// (Bitter Triumph, Lightning Axe, Pumpkin Bombardment): a mandatory additional cost with two
/// announced shapes - discard the chosen hand card, or pay (3 life, or {N} generic mana added in
/// SpellCostFor). The plain cast is never legal: ValidatePlayCard refuses it without a choice.
/// </summary>
internal static partial class DiscardOrPay
{
    internal const string DiscardMode = "magic.discard-or-pay:discard";
    internal const string PayMode = "magic.discard-or-pay:pay";
    internal const string ModePrefix = "magic.discard-or-pay:";

    internal sealed record Cost(bool IsLife, int Amount);

    [GeneratedRegex(@"\AAs an additional cost to cast (?<who>this spell|.+?), discard a card or pay (?:\{(?<mana>\d+)\}|(?<life>\d+) life)\.\z", RegexOptions.CultureInvariant)]
    private static partial Regex Line();

    internal static Cost? Of(CardDefinition definition)
    {
        foreach (var field in definition.OracleText.Split('$'))
        {
            if (Line().Match(field.Trim()) is not { Success: true } match) continue;
            var who = match.Groups["who"].Value;
            if (who != "this spell" && who != definition.Name) continue;
            if (match.Groups["life"].Success
                && int.TryParse(match.Groups["life"].Value, NumberStyles.None, CultureInfo.InvariantCulture, out var life))
                return new Cost(true, life);
            if (match.Groups["mana"].Success
                && int.TryParse(match.Groups["mana"].Value, NumberStyles.None, CultureInfo.InvariantCulture, out var mana))
                return new Cost(false, mana);
            return null;
        }
        return null;
    }

    internal static bool IsLine(string line, string name)
    {
        if (Line().Match(line.Trim()) is not { Success: true } match) return false;
        var who = match.Groups["who"].Value;
        return who == "this spell" || who == name;
    }

    internal static bool IsDiscardChosen(IReadOnlyList<string>? choices) =>
        choices?.Contains(DiscardMode, StringComparer.Ordinal) == true;

    internal static bool IsPayChosen(IReadOnlyList<string>? choices) =>
        choices?.Contains(PayMode, StringComparer.Ordinal) == true;

    internal static bool IsChosen(IReadOnlyList<string>? choices) =>
        IsDiscardChosen(choices) || IsPayChosen(choices);
}

public sealed partial class MagicRules
{
    private string? DiscardOrPayError(MatchState state, PlayerId player, CardInstanceId source, IReadOnlyList<CardInstanceId> chosen)
    {
        var definition = state.Cards.GetDefinition(source);
        if (DiscardOrPay.Of(definition) is null) return "This spell has no discard-or-pay additional cost.";
        return chosen.Count == 1 && chosen[0] != source
            && state.Cards.TryGet(chosen[0]) is { Zone.Kind: ZoneKind.Hand } card && card.Controller == player
            ? null : "Discard a card from your hand as the additional cost.";
    }
}
