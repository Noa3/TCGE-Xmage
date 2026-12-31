// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>
/// "All Mountains are Plains." (Conversion, Glaciers): a type-changing continuous effect in the
/// land layer - lands that are Mountains (basic or not) are Plains instead (MagicRules.LandTypesOf
/// swaps the Mountain bit for Plains on the effective mask). The upkeep sacrifice-unless-pay
/// ability is read by the ordinary trigger readers; this statics class only carries the layer
/// effect, like LivingLandsStatics beside its card's other lines.
/// </summary>
internal static class ConversionStatics
{
    internal const string Line = "All Mountains are Plains.";

    internal sealed class ConversionEffect : IEffect
    {
        public string Id => "land_type:conversion";
        public string Describe() => Line;
    }

    internal static bool IsSource(CardDefinition definition) =>
        definition.OracleText.Split('$').Any(field => field.Trim() == Line);

    private static bool Matches(CardDefinition card) =>
        card.OracleText.Split('$').Where(field => field.Trim().Length > 0).ToArray() is var fields && fields.Length == 2
        && fields.Any(field => field.Trim() == Line)
        && card.Keywords.Count == 0 && card.Stats.Extra.Count == 0;

    // The cast itself does nothing on resolution (the enchantment simply enters, upkeep trigger
    // and static line read by their own readers), like BloodMoonStatics.ReadSpell.
    internal static ICardAbility? ReadSpell(CardDefinition card, MagicMana.ManaCost? cost) =>
        Matches(card)
            ? new ActivatedAbility(card.Id + ":spell", "Cast " + card.Name,
                [new MagicManaCost(cost ?? new MagicMana.ManaCost(card.ManaValue, Array.Empty<MagicColors>()))], [], [], card.OracleText)
            : null;

    internal static bool Accept(MagicCardPool pool, CardDefinition definition) =>
        MagicCardPool.StaticEffectsOf(definition) is [ConversionEffect]
        && pool.SpellEntryOf(definition.Id) is not null
        && pool.GetTriggeredAbilities(definition).Count > 0;

    internal static bool Active(MatchState state) => state.Battlefields.Any(source =>
        MagicRules.HasPrintedAbilities(source) && state.TryGetPlayer(source.Controller, out var controller) && !controller.HasLost
        && MagicCardPool.StaticEffectsOf(state.Cards.GetDefinition(source.Id)).Any(effect => effect is ConversionEffect));
}
