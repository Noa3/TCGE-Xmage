// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using System.Globalization;
using System.Text.RegularExpressions;
using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>
/// Mayhem {cost}: "You may cast this card from your graveyard for {cost} if you discarded it this turn. Timing rules still
/// apply." A card with mayhem that goes from its owner's hand to the graveyard is marked with the turn (Mayhem.DiscardedPrefix);
/// MagicRules offers the graveyard cast that turn (GetMayhemActions, choice magic.mayhem) for the mayhem cost. The card is not
/// exiled afterwards.
/// </summary>
internal static partial class Mayhem
{
    internal const string Choice = "magic.mayhem";
    internal const string DiscardedPrefix = "magic.discarded:";

    [GeneratedRegex(@"\AMayhem (?<cost>(?:\{(?:\d{1,2}|[WUBRG])\})+)(?:\s*(?:<i>)?\([^()]*\)(?:</i>)?)?\z", RegexOptions.CultureInvariant)]
    private static partial Regex Line();

    internal static bool IsLine(string line) => Line().IsMatch(line.Trim());

    internal static bool IsChosen(IReadOnlyList<string>? choices) => choices?.Contains(Choice, StringComparer.Ordinal) == true;

    internal static MagicMana.ManaCost? CostOf(CardDefinition definition)
    {
        if (!definition.OracleText.Contains("Mayhem ", StringComparison.Ordinal) || definition.HasType(MagicCardTypes.Land)) return null;
        foreach (var field in definition.OracleText.Split('$'))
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

    internal static bool DiscardedThisTurn(MatchState state, CardInstance card) =>
        card.Tags.Contains(DiscardedPrefix + state.TurnNumber.ToString(CultureInfo.InvariantCulture));

    internal static bool CanCast(MatchState state, CardInstance card, CardDefinition definition, PlayerId player) =>
        card.Zone == ZoneId.Of(ZoneKind.Graveyard, player) && card.Owner == player && CostOf(definition) is not null && DiscardedThisTurn(state, card);
}

/// <summary>
/// Assist (CR 702.132): "Another player can pay up to {N} of this spell's cost." Only another player may choose to help; with
/// no help offered the spell is cast normally, which is always legal, so the keyword is read and nothing more is offered.
/// </summary>
internal static partial class Assist
{
    [GeneratedRegex(@"\AAssist(?:\s*(?:<i>)?\([^()]*\)(?:</i>)?)?\z", RegexOptions.CultureInvariant)]
    private static partial Regex Line();

    internal static bool IsLine(string line) => Line().IsMatch(line.Trim());
}

public sealed partial class MagicRules
{
    private IEnumerable<LegalAction> GetMayhemActions(MatchState state, PlayerId player)
    {
        foreach (var id in state.Zone(ZoneId.Of(ZoneKind.Graveyard, player)).Order.ToArray())
        {
            var def = state.Cards.GetDefinition(id);
            if (!Mayhem.CanCast(state, state.Cards.Get(id), def, player) || RequiresX(def)) continue;
            foreach (var target in EnumerateTargetCombinations(state, _pool.GetTargetSpecs(def), Teams, id))
            {
                var cast = new PlayCardAction { Player = player, Card = id, Targets = target.Cards, StackTargets = target.Stack,
                    PlayerTargets = target.Players, ChosenModes = [Mayhem.Choice] };
                if (Validate(state, cast).Accepted) yield return new LegalAction(cast, $"Mayhem {def.Name}", def.Name);
            }
        }
    }

    // Discarding (hand to graveyard) a mayhem card marks the turn; the mark ends when the card leaves the graveyard.
    private static void TrackDiscardedMayhem(MatchState state, CardInstanceId id, ZoneId from, ZoneId to)
    {
        if (state.Cards.TryGet(id) is not { } card) return;
        if (to.Kind != ZoneKind.Graveyard) card.Tags.RemoveWhere(tag => tag.StartsWith(Mayhem.DiscardedPrefix, StringComparison.Ordinal));
        else if (from.Kind == ZoneKind.Hand && Mayhem.CostOf(state.Cards.GetDefinition(id)) is not null)
        {
            card.Tags.RemoveWhere(tag => tag.StartsWith(Mayhem.DiscardedPrefix, StringComparison.Ordinal));
            card.Tags.Add(Mayhem.DiscardedPrefix + state.TurnNumber.ToString(CultureInfo.InvariantCulture));
        }
    }
}
