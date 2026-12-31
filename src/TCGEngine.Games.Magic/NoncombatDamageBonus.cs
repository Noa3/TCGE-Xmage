// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using System.Globalization;
using System.Text.RegularExpressions;
using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>
/// "If a source you control would deal noncombat damage to an opponent or a permanent an opponent
/// controls, it deals that much damage plus 2 instead." (Artist's Talent level 3, CR 614.1): a
/// damage replacement read from the definition at the two places damage amounts are decided -
/// MagicRules.ApplyPlayerDamage for players and DealSourceDamageToPermanent for permanents.
/// Combat damage never gets the bonus, and neither do a player's own permanents.
/// </summary>
internal static partial class NoncombatDamageBonus
{
    [GeneratedRegex(@"\AIf a source you control would deal noncombat damage to an opponent or a permanent an opponent controls, it deals that much damage plus (?<n>\d{1,2}) instead\.\z", RegexOptions.CultureInvariant)]
    private static partial Regex Line();

    internal static bool IsLine(string line) => Line().IsMatch(line.Trim());

    /// <summary>The total bonus a player's noncombat sources deal beyond the printed amount.</summary>
    internal static int ForPlayer(MatchState state, PlayerDamage damage)
    {
        if (damage.IsCombat || damage.Amount <= 0) return 0;
        if (!state.OpponentsOf(damage.Controller).Any(opponent => opponent.Id == damage.Target)) return 0;
        return Bonus(state, damage.Controller);
    }

    /// <summary>The bonus for one permanent packet: the target must be an opponent's permanent.</summary>
    internal static int ForPermanent(MatchState state, CardInstanceId source, CardInstanceId target, bool combat)
    {
        if (combat) return 0;
        if (state.Cards.TryGet(source) is not { } sourceCard || state.Cards.TryGet(target) is not { } targetCard) return 0;
        var controller = sourceCard.Controller.IsValid ? sourceCard.Controller : sourceCard.Owner;
        if (!controller.IsValid || targetCard.Controller == controller) return 0;
        if (!state.OpponentsOf(controller).Any(opponent => opponent.Id == targetCard.Controller)) return 0;
        return Bonus(state, controller);
    }

    private static int Bonus(MatchState state, PlayerId controller)
    {
        var total = 0;
        foreach (var permanent in state.Battlefields)
        {
            if (permanent.IsFaceDown || permanent.Controller != controller) continue;
            var definition = state.Cards.GetDefinition(permanent.Id);
            foreach (var line in definition.OracleText.Split('$'))
            {
                if (Line().Match(line.Trim()) is { Success: true } match
                    && permanent.CounterTotal(LevelUp.Counter) >= ClassEnchantment.RequiredCounters(definition, line.Trim())
                    && int.TryParse(match.Groups["n"].Value, NumberStyles.None, CultureInfo.InvariantCulture, out var amount))
                    total += amount;
            }
        }
        return total;
    }
}
