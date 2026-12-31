// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using System.Globalization;
using System.Text.RegularExpressions;
using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>
/// "You may cast ~ as though it had flash if you pay {2} more to cast it." (Rout, Mystical
/// Tether; the Invasion cycle): an additional cast offer from the hand at instant timing
/// for the printed cost plus the additional amount, chosen as <c>magic.flash-pay</c>.
/// The timing window is opened in MagicRules.ValidatePlayCard (the Sneak branch) and the
/// extra amount is added in the casting-cost computation (the Splice pattern).
/// </summary>
internal static partial class FlashPayCast
{
    internal const string Choice = "magic.flash-pay";

    [GeneratedRegex(@"\AYou may cast (?<who>.+?) as though it had flash if you pay (?<cost>(?:\{(?:\d{1,2}|[WUBRG])\})+) more to cast it\.\z", RegexOptions.CultureInvariant)]
    private static partial Regex Line();

    [GeneratedRegex(@"[\s$]+You may cast (?<who>.+?) as though it had flash if you pay (?<cost>(?:\{(?:\d{1,2}|[WUBRG])\})+) more to cast it\.\z", RegexOptions.CultureInvariant)]
    private static partial Regex Trailing();

    internal static bool IsChosen(IReadOnlyList<string>? choices) =>
        choices?.Contains(Choice, StringComparer.Ordinal) == true;

    internal static bool IsLine(string line, string cardName) =>
        Line().Match(line.Trim()) is { Success: true } match
        && (match.Groups["who"].Value is "this spell" || match.Groups["who"].Value == cardName);

    /// <summary>The flash-pay tail of a whole text, used by the sweep clause to own Rout's
    /// program minus its cast-side sentence.</summary>
    internal static bool HasTrailingFlashPay(string text, string cardName) =>
        Trailing().Match(text.Trim()) is { Success: true } match
        && (match.Groups["who"].Value is "this spell" || match.Groups["who"].Value == cardName);

    internal static string WithoutTrailingFlashPay(string text) =>
        Trailing().Match(text.Trim()) is { Success: true } match ? text.Trim()[..match.Index] : text;

    // Rout prints its cast sentence first: "You may cast Rout as though it had flash if you
    // pay {2} more to cast it.$Destroy all creatures. They can't be regenerated."
    [GeneratedRegex(@"\AYou may cast (?<who>.+?) as though it had flash if you pay (?:\{[^}]+\})+ more to cast it\.(?:\s*\$)?\s*", RegexOptions.CultureInvariant)]
    private static partial Regex Leading();

    internal static bool HasLeadingFlashPay(string text, string cardName) =>
        Leading().Match(text.Trim()) is { Success: true } match
        && (match.Groups["who"].Value is "this spell" || match.Groups["who"].Value == cardName);

    internal static string WithoutLeadingFlashPay(string text)
    {
        var trimmed = text.Trim();
        return Leading().Match(trimmed) is { Success: true } match ? trimmed[match.Length..] : text;
    }

    /// <summary>The additional amount ("{2} more"), or null when this card prints no
    /// flash-pay line or is not in hand.</summary>
    internal static MagicMana.ManaCost? ExtraCostOf(CardDefinition definition, CardInstance card)
    {
        if (card.Zone.Kind != ZoneKind.Hand) return null;
        foreach (var field in definition.OracleText.Split('$'))
            if (IsLine(field, definition.Name)
                && Line().Match(field.Trim()) is { Success: true } match)
            {
                var generic = 0;
                var colors = new List<MagicColors>();
                foreach (Match symbol in Regex.Matches(match.Groups["cost"].Value, @"\{(\d{1,2}|[WUBRG])\}"))
                {
                    var text = symbol.Groups[1].Value;
                    if (char.IsDigit(text[0])) generic += int.Parse(text, CultureInfo.InvariantCulture);
                    else colors.Add(text[0] switch
                    {
                        'W' => MagicColors.White, 'U' => MagicColors.Blue, 'B' => MagicColors.Black, 'R' => MagicColors.Red, _ => MagicColors.Green,
                    });
                }
                return new MagicMana.ManaCost(generic, colors);
            }
        return null;
    }
}

public sealed partial class MagicRules
{
    private IEnumerable<LegalAction> GetFlashPayActions(MatchState state, PlayerId player)
    {
        foreach (var id in state.Zone(ZoneId.Of(ZoneKind.Hand, player)).Order.ToArray())
        {
            var card = state.Cards.Get(id);
            var def = state.Cards.GetDefinition(id);
            if (FlashPayCast.ExtraCostOf(def, card) is null) continue;
            foreach (var target in EnumerateTargetCombinations(state, _pool.GetTargetSpecs(def), Teams, id))
            {
                var cast = new PlayCardAction { Player = player, Card = id, Targets = target.Cards, StackTargets = target.Stack,
                    PlayerTargets = target.Players, ChosenModes = [FlashPayCast.Choice] };
                if (Validate(state, cast).Accepted)
                    yield return new LegalAction(cast, $"Cast {def.Name} as though it had flash", def.Name);
            }
        }
    }
}
