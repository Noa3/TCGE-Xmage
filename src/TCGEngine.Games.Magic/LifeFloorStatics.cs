// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using System.Globalization;
using System.Text.RegularExpressions;
using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>
/// "Damage that would reduce your life total to less than N reduces it to N
/// instead." (Ali from Cairo, Fortune Thief, Sustaining Spirit; conditional in
/// Worship: "If you control a creature, ..."): a replacement effect on damage
/// to the player, applied in MagicRules.ApplyPlayerDamage after prevention.
/// </summary>
internal static partial class LifeFloorStatics
{
    [GeneratedRegex(@"\A(?:(?<conditional>If you control a creature), )?[Dd]amage that would reduce your life total to less than (?<floor>\d+) reduces it to \k<floor> instead\.\z", RegexOptions.CultureInvariant)]
    private static partial Regex Line();

    internal static bool IsLine(string line) => Line().Match(line.Trim()).Success;

    private sealed record Floor(int Amount, bool Conditional);

    private static Floor? Of(CardDefinition definition)
    {
        foreach (var field in definition.OracleText.Split('$'))
        {
            if (Line().Match(field.Trim()) is not { Success: true } match) continue;
            return new(int.Parse(match.Groups["floor"].Value, CultureInfo.InvariantCulture),
                match.Groups["conditional"].Success);
        }
        return null;
    }

    /// <summary>The highest life floor a permanent its controller controls currently provides, if any.</summary>
    internal static int? FloorFor(MatchState state, PlayerId player)
    {
        int? floor = null;
        void Consider(CardDefinition definition)
        {
            if (Of(definition) is not { } provided) return;
            if (provided.Conditional && !state.Battlefields.Any(other =>
                    other.Controller == player && MagicRules.HasCurrentType(state, other.Id, MagicCardTypes.Creature))) return;
            floor = Math.Max(floor ?? 0, provided.Amount);
        }
        foreach (var card in state.Battlefields.Where(card => card.Controller == player))
            Consider(state.Cards.GetDefinition(card.Id));
        // Emblems (CR 114) in the player's command zone provide the same floor (Serra).
        foreach (var id in state.Zone(ZoneId.Of(ZoneKind.CommandZone, player)).Order)
        {
            var definition = state.Cards.GetDefinition(id);
            if (Emblems.IsEmblem(definition)) Consider(definition);
        }
        return floor;
    }
}
