// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using System.Globalization;
using System.Text.RegularExpressions;
using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>
/// "Raid — If you attacked with a creature this turn, you may pay {U} rather than pay Admiral's
/// Order's mana cost.": an alternative casting cost announced with the raid choice while the
/// raid condition holds (MagicRules.SpellCostFor substitutes the alt cost).
/// </summary>
internal static partial class RaidAltCast
{
    internal const string Choice = "magic.admiral-raid";

    [GeneratedRegex(@"\A(?:<i>)?Raid(?:</i>)?\s*(?:&mdash;|—|–|-)\s*If you attacked with a creature this turn, you may pay (?<cost>(?:\{(?:\d{1,2}|[WUBRG])\})+) rather than pay (?:this spell's|.+?'s) mana cost\.\z", RegexOptions.CultureInvariant)]
    private static partial Regex LineRegex();

    internal static MagicMana.ManaCost? Of(CardDefinition definition)
    {
        foreach (var field in definition.OracleText.Split('$'))
        {
            if (LineRegex().Match(field.Trim()) is not { Success: true } match) continue;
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

    internal static bool IsLine(string line) => LineRegex().IsMatch(line.Trim());

    internal static bool IsChosen(IReadOnlyList<string>? choices) =>
        choices is not null && choices.Contains(Choice);

    /// <summary>Whether the player attacked with a creature this turn (the raid condition).</summary>
    internal static bool AttackedThisTurn(MatchState state, PlayerId player) =>
        state.Battlefields.Any(card => card.Controller == player
            && card.TurnBound.Any(mark => mark.Kind == AttackedThisTurnCondition.Kind
                && mark.ExpiresOnTurn == state.TurnNumber));
}
