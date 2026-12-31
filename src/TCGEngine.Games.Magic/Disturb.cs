// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using System.Globalization;
using System.Text.RegularExpressions;
using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>
/// Disturb {cost} (CR 702.146): "You may cast this card transformed from your graveyard for its disturb cost." The cast is the
/// choice magic.disturb: the spell has its back face's characteristics (BindSplitCast) and enters showing that face; the backs
/// say "If ~ would be put into a graveyard from anywhere, exile it instead." (ExileInsteadOfGraveyard).
/// </summary>
internal static partial class Disturb
{
    internal const string Choice = "magic.disturb";

    [GeneratedRegex(@"\ADisturb (?<cost>(?:\{(?:\d{1,2}|[WUBRG])\})+)(?:\s*(?:<i>)?\([^()]*\)(?:</i>)?)?\z", RegexOptions.CultureInvariant)]
    private static partial Regex Line();

    internal static bool IsLine(string line) => Line().IsMatch(line.Trim());

    internal static bool IsChosen(IReadOnlyList<string>? choices) => choices?.Contains(Choice, StringComparer.Ordinal) == true;

    internal static MagicMana.ManaCost? CostOf(CardDefinition front)
    {
        if (!front.OracleText.Contains("Disturb ", StringComparison.Ordinal)) return null;
        foreach (var field in front.OracleText.Split('$'))
            if (Line().Match(field.Trim()) is { Success: true } match)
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
    private bool IsDisturbCast(CardInstance card, CardDefinition front, PlayerId player, IReadOnlyList<string> choices) =>
        Disturb.IsChosen(choices) && card.Zone == ZoneId.Of(ZoneKind.Graveyard, player) && card.Owner == player
        && Disturb.CostOf(front) is not null && _pool.PlayableTransformBackOf(front) is not null;

    private IEnumerable<LegalAction> GetDisturbActions(MatchState state, PlayerId player)
    {
        foreach (var id in state.Zone(ZoneId.Of(ZoneKind.Graveyard, player)).Order.ToArray())
        {
            var front = state.Cards.GetDefinition(id);
            if (Disturb.CostOf(front) is null || _pool.PlayableTransformBackOf(front) is not { } back) continue;
            foreach (var target in EnumerateTargetCombinations(state, _pool.GetTargetSpecs(back), Teams, id))
            {
                var cast = new PlayCardAction { Player = player, Card = id, Targets = target.Cards, StackTargets = target.Stack,
                    PlayerTargets = target.Players, ChosenModes = [Disturb.Choice] };
                if (Validate(state, cast).Accepted) yield return new LegalAction(cast, $"Disturb {front.Name} ({back.Name})", back.Name);
            }
        }
    }
}
