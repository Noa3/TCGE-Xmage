// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using System.Text.RegularExpressions;
using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>
/// Totem armor / umbra armor (CR 702.89): "If enchanted permanent would be destroyed, instead remove all damage marked on it
/// and destroy this Aura." Applied where destruction is replaced: a spell's or ability's destroy (MagicRules.TryReplaceDestruction)
/// and lethal-damage state-based destruction (the creature round plans it like regeneration).
/// </summary>
internal static partial class TotemArmor
{
    [GeneratedRegex(@"\A(?:Totem|Toten|Umbra) armor(?:\s*\(.*\))?\z", RegexOptions.CultureInvariant)]
    private static partial Regex Line();

    internal static bool IsLine(string line) => Line().IsMatch(line.Trim().Replace("<i>", "", StringComparison.Ordinal).Replace("</i>", "", StringComparison.Ordinal));

    internal static bool Has(CardDefinition definition) =>
        definition.OracleText.Contains(" armor", StringComparison.Ordinal) && definition.OracleText.Split('$').Any(IsLine);
}

public sealed partial class MagicRules
{
    /// <summary>The first live totem-armor Aura attached to this permanent, if any.</summary>
    private static CardInstanceId? TotemArmorOf(MatchState state, CardInstance card) =>
        state.Battlefields.Where(aura => aura.AttachedTo == card.Id && aura.Id != card.Id && !aura.IsFaceDown && HasPrintedAbilities(aura)
                && TotemArmor.Has(state.Cards.GetDefinition(aura.Id)))
            .OrderBy(aura => aura.Id.Value).Select(aura => (CardInstanceId?)aura.Id).FirstOrDefault();

    private bool TryTotemArmor(MatchState state, IEffectRuntime runtime, CardInstance card)
    {
        if (TotemArmorOf(state, card) is not { } aura) return false;
        ApplyTotemArmor(state, runtime, card, aura);
        return true;
    }

    private static void ApplyTotemArmor(MatchState state, IEffectRuntime runtime, CardInstance card, CardInstanceId aura)
    {
        card.Damage = 0;
        card.TurnBound.RemoveAll(effect => effect.Kind == PendingDeathtouchDamageKind);
        runtime.Log($"{state.Cards.GetDefinition(aura).Name} is destroyed instead ({state.Cards.GetDefinition(card.Id).Name} has totem armor).");
        runtime.DestroyPermanent(aura, "totem armor");
    }
}
