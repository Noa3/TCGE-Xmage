// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using System.Text.RegularExpressions;
using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>
/// "You may cast ~ from your graveyard as long as you control a Zombie." (Gravecrawler) and
/// "You may cast ~ from your graveyard as long as you control a black or green permanent."
/// (Marang River Prowler): the card may be cast from its owner's graveyard for its normal cost
/// while the printed condition holds. MagicRules offers the graveyard cast (choice
/// <see cref="Choice"/>) and validates it like the mayhem/disturb graveyard casts; the card is
/// not exiled afterwards (it is an ordinary cast from the graveyard, CR 601.2).
/// </summary>
internal static partial class GraveyardConditionCast
{
    internal const string Choice = "magic.graveyard-condition-cast";

    [GeneratedRegex(@"\AYou may cast (?<who>.+?) from your graveyard as long as you control (?:a (?<subtype>[A-Z][A-Za-z]*)|a (?<pair>black or green) permanent)\.\z", RegexOptions.CultureInvariant)]
    private static partial Regex Line();

    internal static (string? Subtype, bool BlackOrGreen)? ConditionOf(CardDefinition definition)
    {
        foreach (var field in definition.OracleText.Split('$'))
        {
            if (Line().Match(field.Trim()) is not { Success: true } match) continue;
            var who = match.Groups["who"].Value;
            if (who != definition.Name && who != "this card") continue;
            return match.Groups["subtype"].Success ? (match.Groups["subtype"].Value, false) : (null, true);
        }
        return null;
    }

    internal static bool IsLine(string line, string name) =>
        Line().Match(line.Trim()) is { Success: true } match
        && (match.Groups["who"].Value == name || match.Groups["who"].Value == "this card");

    internal static bool IsChosen(IReadOnlyList<string>? choices) => choices?.Contains(Choice, StringComparer.Ordinal) == true;

    internal static bool CanCast(MatchState state, CardInstance card, CardDefinition definition, PlayerId player)
    {
        if (card.Zone != ZoneId.Of(ZoneKind.Graveyard, player) || card.Owner != player
            || ConditionOf(definition) is not { } condition) return false;
        return condition.BlackOrGreen
            ? state.Battlefields.Any(permanent => permanent.Controller == player
                && (MagicRules.HasCurrentColor(state, permanent.Id, "B") || MagicRules.HasCurrentColor(state, permanent.Id, "G")))
            : state.Battlefields.Any(permanent => permanent.Controller == player
                && MagicRules.HasCurrentSubtype(state, permanent.Id, condition.Subtype!));
    }
}

public sealed partial class MagicRules
{
    private IEnumerable<LegalAction> GetGraveyardConditionCastActions(MatchState state, PlayerId player)
    {
        foreach (var id in state.Zone(ZoneId.Of(ZoneKind.Graveyard, player)).Order.ToArray())
        {
            var def = state.Cards.GetDefinition(id);
            if (!GraveyardConditionCast.CanCast(state, state.Cards.Get(id), def, player) || RequiresX(def)) continue;
            foreach (var target in EnumerateTargetCombinations(state, _pool.GetTargetSpecs(def), Teams, id))
            {
                var cast = new PlayCardAction { Player = player, Card = id, Targets = target.Cards, StackTargets = target.Stack,
                    PlayerTargets = target.Players, ChosenModes = [GraveyardConditionCast.Choice] };
                if (Validate(state, cast).Accepted) yield return new LegalAction(cast, $"Cast {def.Name} from your graveyard", def.Name);
            }
        }
    }
}
