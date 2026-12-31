// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using System.Globalization;
using System.Text.RegularExpressions;
using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>
/// Spectacle {cost} (CR 702.137): "You may cast this spell for its spectacle cost rather than its mana cost if an opponent lost
/// life this turn." Surge {cost} (CR 702.117): "You may cast this spell for its surge cost if you or a teammate has cast another
/// spell this turn." Both are alternative costs from the hand, offered as the choices magic.spectacle / magic.surge while their
/// condition holds.
/// </summary>
internal static partial class ConditionalAlternativeCost
{
    internal const string Spectacle = "magic.spectacle";
    internal const string Surge = "magic.surge";

    [GeneratedRegex(@"\A(?<word>Spectacle|Surge) (?<cost>(?:\{(?:\d{1,2}|[WUBRG])\})+)(?:\s*(?:<i>|<)?\([^()]*\)?(?:</i>|>)?.*)?\z", RegexOptions.CultureInvariant)]
    private static partial Regex Line();

    internal static bool IsLine(string line) => Line().IsMatch(line.Trim());

    internal static string? ChoiceIn(IReadOnlyList<string>? choices) =>
        choices?.FirstOrDefault(choice => choice is Spectacle or Surge);

    internal static MagicMana.ManaCost? CostOf(CardDefinition definition, string choice)
    {
        var word = choice == Spectacle ? "Spectacle" : "Surge";
        if (!definition.OracleText.Contains(word, StringComparison.Ordinal)) return null;
        foreach (var field in definition.OracleText.Split('$'))
            if (Line().Match(field.Trim()) is { Success: true } match && match.Groups["word"].Value == word)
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
    private bool ConditionalCostHolds(MatchState state, PlayerId player, string choice)
    {
        var opponents = state.OpponentsOf(player, Teams).Select(seat => seat.Id).ToHashSet();
        return choice == ConditionalAlternativeCost.Spectacle
            ? opponents.Any(opponent => LifeLostThisTurn(opponent) > 0)
            // "you or a teammate has cast another spell this turn": this spell is not counted until it becomes cast.
            : state.Players.Any(seat => !opponents.Contains(seat.Id) && SpellCastCounts.OfPlayer(state, seat.Id, false, state.TurnNumber) > 0);
    }

    private IEnumerable<LegalAction> GetConditionalCostActions(MatchState state, PlayerId player)
    {
        foreach (var id in state.Zone(ZoneId.Of(ZoneKind.Hand, player)).Order.ToArray())
        {
            var def = state.Cards.GetDefinition(id);
            if (RequiresX(def)) continue;
            foreach (var choice in new[] { ConditionalAlternativeCost.Spectacle, ConditionalAlternativeCost.Surge })
            {
                if (ConditionalAlternativeCost.CostOf(def, choice) is null || !ConditionalCostHolds(state, player, choice)) continue;
                foreach (var target in EnumerateTargetCombinations(state, _pool.GetTargetSpecs(def), Teams, id))
                {
                    var cast = new PlayCardAction { Player = player, Card = id, Targets = target.Cards, StackTargets = target.Stack,
                        PlayerTargets = target.Players, ChosenModes = [choice] };
                    if (Validate(state, cast).Accepted)
                        yield return new LegalAction(cast, $"Play {def.Name} ({(choice == ConditionalAlternativeCost.Spectacle ? "spectacle" : "surge")})", def.Name);
                }
            }
        }
    }
}
