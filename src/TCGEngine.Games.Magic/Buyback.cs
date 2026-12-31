// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using System.Globalization;
using System.Text.RegularExpressions;
using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>
/// Buyback {mana} (CR 702.27): an optional additional cost announced while casting (<c>ChosenModes</c> contains
/// <see cref="Choice"/>). A spell whose buyback was paid goes to its owner's hand instead of the graveyard as it resolves;
/// countered or fizzled, it still goes to the graveyard.
/// </summary>
internal static partial class Buyback
{
    internal const string Choice = "magic.buyback";

    [GeneratedRegex(@"\ABuyback (?<cost>(?:\{(?:\d{1,2}|[WUBRG])\})+)(?:\s*(?:<i>)?\([^()]*\)(?:</i>)?)?\z", RegexOptions.CultureInvariant)]
    private static partial Regex Line();

    internal static bool IsLine(string line) => Line().IsMatch(line.Trim());

    internal static bool IsChosen(IReadOnlyList<string>? choices) => choices?.Contains(Choice, StringComparer.Ordinal) == true;

    internal static MagicMana.ManaCost? CostOf(CardDefinition definition)
    {
        if (!definition.HasType(MagicCardTypes.Instant) && !definition.HasType(MagicCardTypes.Sorcery)) return null;
        foreach (var field in definition.OracleText.Split('$'))
        {
            if (Line().Match(field.Trim()) is not { Success: true } match) continue;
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
    // A buyback variant beside every cast offer of a spell with a mana buyback cost.
    private IEnumerable<LegalAction> WithBuybackOffers(MatchState state, IEnumerable<LegalAction> offers)
    {
        foreach (var offer in offers)
        {
            yield return offer;
            if (offer.Action is not PlayCardAction play || Buyback.IsChosen(play.ChosenModes) || state.Cards.TryGet(play.Card) is null) continue;
            if (Buyback.CostOf(state.Cards.GetDefinition(play.Card)) is null) continue;
            var bought = play with { ChosenModes = [.. play.ChosenModes, Buyback.Choice] };
            if (Validate(state, bought).Accepted) yield return offer with { Action = bought, Label = offer.Label + " (buyback)" };
        }
    }

    // CR 702.27a: the resolving spell goes to its owner's hand instead of the graveyard.
    private static bool ReturnBoughtBack(StackEntry entry, CardInstance card, IEffectRuntime runtime)
    {
        if (!Buyback.IsChosen(entry.Resolution.ChosenModes)) return false;
        runtime.MoveCard(card.Id, ZoneId.Of(ZoneKind.Hand, card.Owner));
        runtime.Log("The spell returns to its owner's hand (buyback).");
        return true;
    }
}
