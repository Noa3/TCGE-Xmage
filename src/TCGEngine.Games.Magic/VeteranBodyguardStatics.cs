// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using System.Text.RegularExpressions;
using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>
/// "As long as Veteran Bodyguard is untapped, all damage that would be dealt
/// to you by unblocked creatures is dealt to Veteran Bodyguard instead."
/// (Veteran Bodyguard): a damage redirection replacement, applied in
/// MagicRules.ApplyPlayerDamage after prevention shields. With several
/// Bodyguards the damaged player would choose; the lowest id wins here.
/// </summary>
internal static partial class VeteranBodyguardStatics
{
    [GeneratedRegex(@"\AAs long as (?<who>.+?) is untapped, all damage that would be dealt to you by unblocked creatures is dealt to \k<who> instead\.\z", RegexOptions.CultureInvariant)]
    private static partial Regex Line();

    internal static bool IsLine(string line) => Line().Match(line.Trim()).Success;

    internal static bool IsSource(CardDefinition definition) =>
        definition.OracleText.Split('$').Any(field => IsLine(field));

    /// <summary>
    /// The untapped Bodyguard of the damaged player when this combat damage
    /// comes from an unblocked creature attacking that player, if any.
    /// </summary>
    internal static CardInstance? RedirectTarget(MatchState state, PlayerDamage damage)
    {
        if (state.Cards.TryGet(damage.Source) is not { IsAttacking: true, HasBeenBlocked: false, BlockedBy.Count: 0 }) return null;
        if (state.PhaseContext is MagicCombatContext combat && combat.DefenderOf(damage.Source) != damage.Target) return null;
        return state.Battlefields
            .Where(card => card.Controller == damage.Target && !card.IsTapped && !card.IsFaceDown
                && MagicRules.HasPrintedAbilities(card) && IsSource(state.Cards.GetDefinition(card.Id)))
            .OrderBy(card => card.Id.Value)
            .FirstOrDefault();
    }
}
